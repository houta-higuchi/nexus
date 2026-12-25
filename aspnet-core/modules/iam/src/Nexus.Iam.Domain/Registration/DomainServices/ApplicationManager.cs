using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Nexus.Iam.Applications;
using Nexus.Iam.Users;
using OpenIddict.Abstractions;
using Volo.Abp.Domain.Services;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace Nexus.Iam.Registration;

public class ApplicationManager : DomainService
{
    private readonly IApplicationRepository applications;
    private readonly IOpenIddictApplicationManager clients;

    public ApplicationManager(IApplicationRepository applications, IOpenIddictApplicationManager clients)
    {
        this.applications = applications;
        this.clients = clients;
    }

    private static bool ValidName(string? value) => value is { Length: > 0 and <= 100 }
        && value.Trim() == value && !value.Any(char.IsControl);

    private static bool Https(string? value) => value is { Length: > 0 and <= 1024 }
        && !value.Contains('*') && !value.Contains('\\') && !value.Any(char.IsWhiteSpace)
        && Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == "https"
        && uri.UserInfo + uri.Query + uri.Fragment == "" && uri.IsWellFormedOriginalString();

    public async Task<UserResult> SaveAsync(string? code, BusinessApplication input, CancellationToken ct)
    {
        if (input.Code == null || !Regex.IsMatch(input.Code, @"\A[A-Za-z][A-Za-z0-9_-]{0,63}\z")
            || code != null && code != input.Code || !ValidName(input.Name) || !Https(input.Home)
            || input.Icon is { Length: > 0 } icon && !Https(icon) &&
            !Regex.IsMatch(icon, @"\A/icons/[a-zA-Z0-9_-]{1,100}\.(svg|png|webp)\z"))
            return UserResult.Invalid;
        var current = await applications.FindAsync(input.Code, ct);
        var updated = new BusinessApplication(input.Code, input.Name, input.Home, input.Enabled,
            string.IsNullOrEmpty(input.Icon) ? null : input.Icon);
        if (code == null && current != null) return UserResult.Duplicate;
        if (code != null && current == null) return UserResult.Missing;
        await applications.SaveAsync(current, updated);
        return UserResult.Saved;
    }

    public const string Scope = "openid offline_access";

    public async Task<(UserResult Result, string? Secret)> SaveClientAsync(string? id, ClientRegistration input, CancellationToken ct)
    {
        if (input.ClientId == null || !Regex.IsMatch(input.ClientId, @"\A[A-Za-z0-9_-]{1,100}\z")
            || id != null && id != input.ClientId || !ValidName(input.Name) || input.Scope != Scope
            || !Https(input.Callback) || !Https(input.Logout)
            || new Uri(input.Logout).AbsolutePath != "/" || input.Callback != new Uri(new Uri(input.Logout), "/bff/callback").AbsoluteUri
            || string.IsNullOrEmpty(input.Application)
            || await applications.FindAsync(input.Application, ct) == null)
            return (UserResult.Invalid, null);
        var client = await clients.FindByClientIdAsync(input.ClientId, ct);
        if (id == null && client != null) return (UserResult.Duplicate, null);
        if (id != null && client == null) return (UserResult.Missing, null);
        var descriptor = new OpenIddictApplicationDescriptor();
        if (client != null)
        {
            await clients.PopulateAsync(descriptor, client, ct);
            if (descriptor.Properties.ContainsKey("machineId") || descriptor.Properties["application"].GetString() != input.Application)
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
        return (UserResult.Saved, secret);
    }

    public async Task<SecretRotation?> RotateAsync(string id, CancellationToken ct)
    {
        var client = await clients.FindByClientIdAsync(id, ct);
        if (client == null) return null;
        var properties = await clients.GetPropertiesAsync(client, ct);
        if (properties.ContainsKey("machineId")) return null;
        var secret = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        await clients.UpdateAsync(client, secret, ct);
        var enabledState = !properties.TryGetValue("enabled", out var enabled) || enabled.GetBoolean();
        return new SecretRotation(secret, properties["application"].GetString()!, enabledState);
    }
}
