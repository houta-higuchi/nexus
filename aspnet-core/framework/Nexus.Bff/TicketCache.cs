using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using StackExchange.Redis;

namespace Nexus.Bff;

internal sealed class TicketCache(IConnectionMultiplexer cache, IDataProtectionProvider keys, string client)
    : ITicketStore
{
    private readonly IDataProtector protector = keys.CreateProtector("Nexus.Bff.Ticket", client);
    private IDatabase Database => cache.GetDatabase();

    public async Task<string> StoreAsync(AuthenticationTicket ticket)
    {
        var key = $"{client}:ticket:{Guid.NewGuid():N}";
        await RenewAsync(key, ticket);
        return key;
    }

    public Task RenewAsync(string key, AuthenticationTicket ticket) =>
        Database.StringSetAsync(key, protector.Protect(TicketSerializer.Default.Serialize(ticket)),
            ticket.Properties.ExpiresUtc!.Value - DateTimeOffset.UtcNow);

    public async Task<AuthenticationTicket?> RetrieveAsync(string key)
    {
        var bytes = (byte[]?)await Database.StringGetAsync(key);
        return bytes == null ? null : TicketSerializer.Default.Deserialize(protector.Unprotect(bytes));
    }

    public Task RemoveAsync(string key) => Database.KeyDeleteAsync(key);
}
