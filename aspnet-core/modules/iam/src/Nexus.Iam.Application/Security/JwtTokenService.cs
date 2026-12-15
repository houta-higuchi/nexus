using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Nexus.Iam.Configuration;
using Nexus.Iam.Constants;

namespace Nexus.Iam.Security;

public sealed class JwtTokenIssueRequest
{
    public Guid UserId { get; set; }

    public string Username { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string ClientId { get; set; } = string.Empty;

    public Guid SessionId { get; set; }

    public string Scope { get; set; } = IamDomainConstants.ScopeOpenId;

    public int TokenVersion { get; set; }

    public string? Nonce { get; set; }

    public DateTimeOffset AuthTime { get; set; }
}

public sealed class JwtTokenResponse
{
    public string AccessToken { get; init; } = string.Empty;

    public string IdToken { get; init; } = string.Empty;

    public int ExpiresIn { get; init; }

    public DateTimeOffset IssuedAt { get; init; }

    public string Scope { get; init; } = string.Empty;
}

public sealed class JwtTokenService
{
    private readonly IamOptions _options;
    private readonly TimeProvider _timeProvider;

    public JwtTokenService(IamOptions options, TimeProvider? timeProvider = null)
    {
        _options = options ?? throw new ArgumentNullException(nameof(options));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public JwtTokenResponse IssueTokens(JwtTokenIssueRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var now = _timeProvider.GetUtcNow();
        var nowSeconds = now.ToUnixTimeSeconds();
        var lifetimeSeconds = _options.Auth.AccessTokenLifetimeMinutes * 60;
        var expSeconds = nowSeconds + lifetimeSeconds;

        var signingKey = _options.Jwt.SigningKey
            ?? throw new InvalidOperationException("JWT signing key is not configured.");

        var accessToken = CreateAccessToken(
            request,
            nowSeconds,
            expSeconds,
            signingKey);
        var idToken = CreateIdToken(
            request,
            nowSeconds,
            expSeconds,
            signingKey,
            accessToken);

        return new JwtTokenResponse
        {
            AccessToken = accessToken,
            IdToken = idToken,
            ExpiresIn = lifetimeSeconds,
            IssuedAt = now,
            Scope = request.Scope
        };
    }

    private string CreateAccessToken(
        JwtTokenIssueRequest request,
        long nowSeconds,
        long expSeconds,
        string signingKey)
    {
        var header = new Dictionary<string, object?>
        {
            ["alg"] = "HS256",
            ["typ"] = IamDomainConstants.AccessTokenType
        };

        var payload = new Dictionary<string, object?>
        {
            ["iss"] = _options.OAuth.Issuer,
            ["sub"] = request.UserId.ToString(),
            ["aud"] = request.ClientId,
            ["client_id"] = request.ClientId,
            ["sid"] = request.SessionId.ToString(),
            ["jti"] = RandomTokenGenerator.GenerateToken(16),
            ["iat"] = nowSeconds,
            ["nbf"] = nowSeconds,
            ["exp"] = expSeconds,
            ["scope"] = request.Scope,
            ["ver"] = request.TokenVersion,
            ["token_use"] = IamDomainConstants.AccessTokenUse
        };

        return Sign(header, payload, signingKey);
    }

    private string CreateIdToken(
        JwtTokenIssueRequest request,
        long nowSeconds,
        long expSeconds,
        string signingKey,
        string accessToken)
    {
        var header = new Dictionary<string, object?>
        {
            ["alg"] = "HS256",
            ["typ"] = IamDomainConstants.IdTokenType
        };

        var payload = new Dictionary<string, object?>
        {
            ["iss"] = _options.OAuth.Issuer,
            ["sub"] = request.UserId.ToString(),
            ["aud"] = request.ClientId,
            ["azp"] = request.ClientId,
            ["iat"] = nowSeconds,
            ["exp"] = expSeconds,
            ["auth_time"] = request.AuthTime.ToUnixTimeSeconds(),
            ["at_hash"] = CryptoHelpers.ComputeAtHash(accessToken),
            ["sid"] = request.SessionId.ToString(),
            ["preferred_username"] = request.Username,
            ["name"] = request.DisplayName,
            ["token_use"] = IamDomainConstants.IdTokenUse
        };

        if (request.Nonce is not null)
        {
            payload["nonce"] = request.Nonce;
        }

        return Sign(header, payload, signingKey);
    }

    private static string Sign(
        Dictionary<string, object?> header,
        Dictionary<string, object?> payload,
        string signingKey)
    {
        var headerSegment = CryptoHelpers.Base64UrlEncode(
            JsonSerializer.SerializeToUtf8Bytes(header));
        var payloadSegment = CryptoHelpers.Base64UrlEncode(
            JsonSerializer.SerializeToUtf8Bytes(payload));
        var signingInput = Encoding.ASCII.GetBytes(headerSegment + "." + payloadSegment);
        var signature = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(signingKey),
            signingInput);

        return headerSegment + "." + payloadSegment + "." + CryptoHelpers.Base64UrlEncode(signature);
    }
}
