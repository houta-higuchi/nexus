using System.Diagnostics.Metrics;
using System.Globalization;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Options;
using Nexus.Redis.Connections;
using StackExchange.Redis;

namespace Nexus.Bff.Authentication;

internal sealed class TicketCache : ITicketStore
{
    private static readonly Meter Meter = new Meter("Nexus.Bff");
    private static readonly Counter<long> Lookups = Meter.CreateCounter<long>("nexus.redis.cache.lookups", "{lookup}");
    private readonly RedisConnection cache;
    private readonly IOptionsMonitor<OpenIdConnectOptions> options;
    private readonly TimeProvider time;

    public TicketCache(
        RedisConnection cache,
        IDataProtectionProvider keys,
        BffClient application,
        IOptionsMonitor<OpenIdConnectOptions> options,
        TimeProvider time)
    {
        this.cache = cache;
        this.options = options;
        this.time = time;
        client = application.Id;
        protector = keys.CreateProtector("Nexus.Bff.Ticket", application.Id);
    }

    private readonly string client;
    private readonly IDataProtector protector;

    private async Task<IDatabase> GetDatabaseAsync(CancellationToken ct)
    {
        var connection = await cache.GetAsync(ct);
        return connection.GetDatabase();
    }

    public Task<string> StoreAsync(AuthenticationTicket ticket) => StoreAsync(ticket, CancellationToken.None);

    public async Task<string> StoreAsync(AuthenticationTicket ticket, CancellationToken ct)
    {
        var key = $"{client}:ticket:{Guid.NewGuid():N}";
        var sid = Guid.Parse(ticket.Principal.FindFirst("sid")!.Value);
        var index = $"{client}:session:{sid:N}";
        var db = await GetDatabaseAsync(ct);
        var ttl = ticket.Properties.ExpiresUtc!.Value - time.GetUtcNow();
        var transaction = db.CreateTransaction();
        var save = transaction.StringSetAsync(key, protector.Protect(TicketSerializer.Default.Serialize(ticket)), ttl);
        var add = transaction.SetAddAsync(index, key);
        var expire = transaction.KeyExpireAsync(index, ttl);
        await transaction.ExecuteAsync();
        await Task.WhenAll(save, add, expire);
        return key;
    }

    public static async Task RemoveSessionAsync(IDatabase database, string client, Guid sid)
    {
        var index = $"{client}:session:{sid:N}";
        var keys = (await database.SetMembersAsync(index))
            .Select(v => (string)v!)
            .Where(k => k.StartsWith(client + ":ticket:", StringComparison.Ordinal))
            .Select(k => (RedisKey)k).Append(index).ToArray();
        await database.KeyDeleteAsync(keys);
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket) => RenewAsync(key, ticket, CancellationToken.None);

    public async Task RenewAsync(string key, AuthenticationTicket ticket, CancellationToken ct)
    {
        var db = await GetDatabaseAsync(ct);
        await db.StringSetAsync(key, protector.Protect(TicketSerializer.Default.Serialize(ticket)),
            ticket.Properties.ExpiresUtc!.Value - time.GetUtcNow());
    }

    public Task<AuthenticationTicket?> RetrieveAsync(string key) => RetrieveAsync(key, CancellationToken.None);

    public async Task<AuthenticationTicket?> RetrieveAsync(string key, CancellationToken ct)
    {
        if (!key.StartsWith(client + ":ticket:", StringComparison.Ordinal)) return null;
        // 一次请求可能多次读取、竞争租约或续期。仅在最终能判断票据是否可用时计数。
        var ticket = await ReadTicketAsync(key, ct);
        Lookups.Add(1, new KeyValuePair<string, object?>("nexus.redis.cache.result", ticket == null ? "miss" : "hit"));
        return ticket;
    }

    private async Task<AuthenticationTicket?> ReadTicketAsync(string key, CancellationToken ct)
    {
        var db = await GetDatabaseAsync(ct);
        var lease = key + ":refresh";
        var owner = Guid.NewGuid().ToString("N");
        for (var attempt = 0; attempt < 200; attempt++)
        {
            var bytes = (byte[]?)await db.StringGetAsync(key);
            if (bytes == null) return null;
            var ticket = TicketSerializer.Default.Deserialize(protector.Unprotect(bytes));
            var props = ticket?.Properties;
            if (props?.ExpiresUtc is not { } deadline || deadline <= time.GetUtcNow() ||
                !DateTimeOffset.TryParse(props.GetTokenValue("expires_at"), CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out var accessExpiry)) return null;
            if (accessExpiry > time.GetUtcNow().AddSeconds(30)) return ticket;

            // Only the owner exchanges the rotating refresh token. Readers retry with the new ticket.
            if (!await db.LockTakeAsync(lease, owner, TimeSpan.FromSeconds(20)))
            {
                await Task.Delay(50, ct);
                continue;
            }
            try
            {
                if (await db.StringGetAsync(key) != (RedisValue)bytes) continue;
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                if (!await RefreshAsync(props, timeout.Token)) return null;
                var ttl = deadline - time.GetUtcNow();
                if (ttl <= TimeSpan.Zero) return null;
                var transaction = db.CreateTransaction();
                transaction.AddCondition(Condition.StringEqual(key, bytes));
                transaction.AddCondition(Condition.StringEqual(lease, owner));
                var save = transaction.StringSetAsync(key, protector.Protect(TicketSerializer.Default.Serialize(ticket!)), ttl);
                return await transaction.ExecuteAsync() && await save ? ticket : null;
            }
            finally
            {
                await db.LockReleaseAsync(lease, owner);
            }
        }
        throw new TimeoutException("Session renewal timed out");
    }

    private async Task<bool> RefreshAsync(AuthenticationProperties props, CancellationToken ct)
    {
        var oidc = options.Get("oidc");
        if (props.GetTokenValue("refresh_token") is not { } token) return false;
        using var form = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["client_id"] = client, ["client_secret"] = oidc.ClientSecret!,
            ["grant_type"] = "refresh_token", ["refresh_token"] = token
        });
        var now = time.GetUtcNow();
        using var response = await oidc.Backchannel.PostAsync(new Uri(new Uri(oidc.Authority!), "connect/token"), form, ct);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>(ct);
        if (body.TryGetProperty("error", out var error) && error.GetString() == "invalid_grant") return false;
        response.EnsureSuccessStatusCode();
        props.UpdateTokenValue("access_token", body.GetProperty("access_token").GetString()!);
        if (body.TryGetProperty("refresh_token", out var refresh))
            props.UpdateTokenValue("refresh_token", refresh.GetString()!);
        props.UpdateTokenValue("expires_at", now.AddSeconds(body.GetProperty("expires_in").GetInt32()).ToString("O"));
        return true;
    }

    public Task RemoveAsync(string key) => RemoveAsync(key, CancellationToken.None);

    public async Task RemoveAsync(string key, CancellationToken ct)
    {
        var db = await GetDatabaseAsync(ct);
        await db.KeyDeleteAsync(key);
    }
}
