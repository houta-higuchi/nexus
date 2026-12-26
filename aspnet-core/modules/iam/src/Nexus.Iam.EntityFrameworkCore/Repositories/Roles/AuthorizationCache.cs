using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Distributed;
using Microsoft.Extensions.Caching.StackExchangeRedis;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Options;
using StackExchange.Redis;
using Volo.Abp.DependencyInjection;

namespace Nexus.Iam.EntityFrameworkCore.Roles;

public sealed class AuthorizationCache : ISingletonDependency, IDisposable
{
    private readonly RedisCache? cache;

    public AuthorizationCache(IConfiguration configuration)
    {
        var endpoint = configuration.GetConnectionString("AuthorizationRedis");
        if (string.IsNullOrWhiteSpace(endpoint)) return;
        var options = ConfigurationOptions.Parse(endpoint);
        options.BacklogPolicy = BacklogPolicy.FailFast;
        options.IncludeDetailInExceptions = false;
        cache = new RedisCache(Options.Create(new RedisCacheOptions
        {
            ConfigurationOptions = options,
            InstanceName = "nexus:authorization:v1:default:"
        }));
    }

    internal async Task<List<string>> GetAsync(IamDbContext db, Guid userId, string code,
        Func<Task<List<string>>> load, CancellationToken ct)
    {
        if (cache == null) return await load();

        var key = await KeyAsync(db, userId, code, ct);
        if (key == null) return await load();
        try
        {
            var data = await cache.GetAsync(key, ct);
            if (data != null && JsonSerializer.Deserialize<List<string>>(data) is { } names
                && names.All(name => !string.IsNullOrWhiteSpace(name)))
                return names;
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException or JsonException)
        {
            return await load();
        }

        var grants = await load();
        // A concurrent change between the version and grant queries must never poison the old key.
        if (key != await KeyAsync(db, userId, code, ct)) return grants;
        try
        {
            await cache.SetAsync(key, JsonSerializer.SerializeToUtf8Bytes(grants),
                new DistributedCacheEntryOptions { AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(5) }, ct);
        }
        catch (Exception ex) when (ex is RedisException or TimeoutException)
        {
            // The result was read directly from the authority.
        }
        return grants;
    }

    private static async Task<string?> KeyAsync(IamDbContext db, Guid userId, string code, CancellationToken ct)
    {
        // One PostgreSQL snapshot covers all direct roles, including those with no current grants.
        // Random generation IDs are never reused, even after a transaction rolls back.
        var generation = await db.Database.SqlQuery<string>($"""
            SELECT subject.event_id::text || app.event_id::text ||
                   string_agg(role.event_id::text, '' ORDER BY r."Id") AS "Value"
              FROM "AbpUsers" u
              JOIN "AbpUserRoles" m ON m."UserId" = u."Id"
              JOIN "AbpRoles" r ON r."Id" = m."RoleId"
              JOIN "Applications" a ON a."Code" = {code} AND a."Enabled"
              JOIN iam_authorization_versions subject
                ON subject.kind = 'UserAuthorizationChanged' AND subject.object_id = u."Id"::text
              JOIN iam_authorization_versions app
                ON app.kind = 'ApiPermissionChanged' AND app.object_id = a."Code"
              LEFT JOIN iam_authorization_versions role
                ON role.kind = 'RoleChanged' AND role.object_id = r."Name"
             WHERE u."Id" = {userId} AND u."IsActive" AND NOT u."IsDeleted"
               AND u."TenantId" IS NULL AND r."TenantId" IS NULL AND m."TenantId" IS NULL
             GROUP BY subject.event_id, app.event_id
            HAVING count(*) = count(role.event_id)
            """).SingleOrDefaultAsync(ct);
        if (generation == null) return null;
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{userId:N}:{code}:{generation}")));
    }

    public void Dispose() => cache?.Dispose();
}
