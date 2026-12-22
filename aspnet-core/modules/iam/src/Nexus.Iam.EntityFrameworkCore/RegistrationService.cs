using System.Security.Cryptography;
using System.Text.Json;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;
using Microsoft.EntityFrameworkCore;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;

namespace Nexus.Iam;

public record ApplicationInput(string Code, string Name, string Home, string? Icon, [property: JsonRequired] bool Enabled);

public record ClientInput(string ClientId, string Application, string Name, string Callback, string Logout,
    string Scope, [property: JsonRequired] bool Enabled);

public sealed class RegistrationService(AdminAccess authorization, IDbContextProvider<IamDbContext> databases,
    IOpenIddictApplicationManager clients, IdentitySecurityLogManager audit) : ITransientDependency
{
    public async Task<List<ApplicationInput>> ApplicationsAsync(int page, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Applications");
        return await (await databases.GetDbContextAsync()).Applications.AsNoTracking()
            .OrderBy(a => a.Code).Skip((page - 1) * 50).Take(50)
            .Select(a => new ApplicationInput(a.Code, a.Name, a.Home, a.Icon, a.Enabled)).ToListAsync(ct);
    }

    private static bool ValidName(string? value) => value is { Length: > 0 and <= 100 }
        && value.Trim() == value && !value.Any(char.IsControl);

    private static bool Https(string? value) => value is { Length: > 0 and <= 1024 }
        && !value.Contains('*') && !value.Contains('\\') && !value.Any(char.IsWhiteSpace)
        && Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == "https"
        && uri.UserInfo + uri.Query + uri.Fragment == "" && uri.IsWellFormedOriginalString();

    public async Task<UserResult> SaveAsync(string? code, ApplicationInput input, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Applications");
        if (input.Code == null || !Regex.IsMatch(input.Code, @"\A[A-Za-z][A-Za-z0-9_-]{0,63}\z")
            || code != null && code != input.Code || !ValidName(input.Name) || !Https(input.Home)
            || input.Icon is { Length: > 0 } icon && !Https(icon) &&
            !Regex.IsMatch(icon, @"\A/icons/[a-zA-Z0-9_-]{1,100}\.(svg|png|webp)\z"))
            return UserResult.Invalid;
        var db = await databases.GetDbContextAsync();
        var current = await db.Applications.FindAsync([input.Code], ct);
        var updated = new BusinessApplication(input.Code, input.Name, input.Home, input.Enabled,
            string.IsNullOrEmpty(input.Icon) ? null : input.Icon);
        if (code == null)
        {
            if (current != null) return UserResult.Duplicate;
            db.Applications.Add(updated);
        }
        else
        {
            if (current == null) return UserResult.Missing;
            db.Entry(current).CurrentValues.SetValues(updated);
        }
        await RecordAsync(code == null ? "ApplicationCreated" : "ApplicationUpdated", input.Code, null, input.Enabled);
        return UserResult.Saved;
    }

    private Task RecordAsync(string action, string application, string? id, bool enabled) =>
        audit.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = "Nexus", Action = action, ClientId = application,
            ExtraProperties = { ["TargetClient"] = id ?? "", ["Enabled"] = enabled }
        });
    private const string Scope = "openid offline_access";

    public async Task<List<ClientInput>> ClientsAsync(int page, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Clients");
        var items = new List<ClientInput>();
        await foreach (var client in clients.ListAsync(50, (page - 1) * 50, ct))
        {
            var descriptor = new OpenIddictApplicationDescriptor();
            await clients.PopulateAsync(descriptor, client, ct);
            items.Add(new ClientInput(descriptor.ClientId!, descriptor.Properties["application"].GetString()!,
                descriptor.DisplayName!, descriptor.RedirectUris.Single().AbsoluteUri,
                descriptor.PostLogoutRedirectUris.Single().AbsoluteUri, Scope,
                !descriptor.Properties.TryGetValue("enabled", out var enabled) || enabled.GetBoolean()));
        }
        return items;
    }

    public async Task<(UserResult Result, string? Secret)> SaveClientAsync(string? id, ClientInput input, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Clients");
        if (input.ClientId == null || !Regex.IsMatch(input.ClientId, @"\A[A-Za-z0-9_-]{1,100}\z")
            || id != null && id != input.ClientId || !ValidName(input.Name) || input.Scope != Scope
            || !Https(input.Callback) || !Https(input.Logout)
            || new Uri(input.Logout).AbsolutePath != "/" || input.Callback != new Uri(new Uri(input.Logout), "/bff/callback").AbsoluteUri
            || string.IsNullOrEmpty(input.Application)
            || await (await databases.GetDbContextAsync()).Applications.FindAsync([input.Application], ct) == null)
            return (UserResult.Invalid, null);
        var client = await clients.FindByClientIdAsync(input.ClientId, ct);
        if (id == null && client != null) return (UserResult.Duplicate, null);
        if (id != null && client == null) return (UserResult.Missing, null);
        var descriptor = new OpenIddictApplicationDescriptor();
        if (client != null)
        {
            await clients.PopulateAsync(descriptor, client, ct);
            if (descriptor.Properties["application"].GetString() != input.Application)
                return (UserResult.Invalid, null);
            descriptor.RedirectUris.Clear();
            descriptor.PostLogoutRedirectUris.Clear();
        }
        else
        {
            descriptor.ClientId = input.ClientId;
            descriptor.ClientType = ClientTypes.Confidential;
            descriptor.ConsentType = ConsentTypes.Implicit;
            descriptor.Permissions.UnionWith([Permissions.Endpoints.Authorization, Permissions.Endpoints.Token,
                Permissions.Endpoints.EndSession, Permissions.GrantTypes.AuthorizationCode,
                Permissions.GrantTypes.RefreshToken, Permissions.ResponseTypes.Code]);
            descriptor.Requirements.Add(Requirements.Features.ProofKeyForCodeExchange);
            descriptor.Properties["application"] = JsonSerializer.SerializeToElement(input.Application);
        }
        descriptor.DisplayName = input.Name;
        descriptor.RedirectUris.Add(new Uri(input.Callback));
        descriptor.PostLogoutRedirectUris.Add(new Uri(input.Logout));
        descriptor.Properties["enabled"] = JsonSerializer.SerializeToElement(input.Enabled);
        string? secret = null;
        if (client == null)
        {
            descriptor.ClientSecret = secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            await clients.CreateAsync(descriptor, ct);
        }
        else await clients.UpdateAsync(client, descriptor, ct);
        await RecordAsync(client == null ? "ClientCreated" : "ClientUpdated", input.Application, input.ClientId, input.Enabled);
        return (UserResult.Saved, secret);
    }

    public async Task<string?> RotateAsync(string id, CancellationToken ct)
    {
        await authorization.RequireAsync(ct, "IAM.Clients");
        var client = await clients.FindByClientIdAsync(id, ct);
        if (client == null) return null;
        var properties = await clients.GetPropertiesAsync(client, ct);
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await clients.UpdateAsync(client, secret, ct);
        await RecordAsync("ClientSecretRotated", properties["application"].GetString()!, id,
            !properties.TryGetValue("enabled", out var enabled) || enabled.GetBoolean());
        return secret;
    }
}
