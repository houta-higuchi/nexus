using System.Net;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal static class GatewayLogin
{
    public static async Task<string> SignInAsync(HttpClient gateway, HttpClient auth, string clientId)
    {
        using var challenge = await gateway.GetAsync("/bff/login?returnUrl=/workspace");
        Assert.Equal(HttpStatusCode.Redirect, challenge.StatusCode);
        var authorize = challenge.Headers.Location!;
        Assert.Equal(auth.BaseAddress, new Uri(authorize, "/"));
        Assert.Equal("/connect/authorize", authorize.AbsolutePath);

        using var authorization = await auth.GetAsync(authorize);
        Assert.Equal(HttpStatusCode.Redirect, authorization.StatusCode);
        var callback = authorization.Headers.Location!;
        Assert.Equal(new Uri(gateway.BaseAddress!, "/bff/callback"), new Uri(callback.GetLeftPart(UriPartial.Path)));
        using var request = new HttpRequestMessage(HttpMethod.Get, callback);
        var cookies = challenge.Headers.GetValues("Set-Cookie").Select(value => value.Split(';')[0]);
        request.Headers.Add("Cookie", string.Join("; ", cookies));
        using var signIn = await gateway.SendAsync(request);
        Assert.Equal(HttpStatusCode.Redirect, signIn.StatusCode);
        Assert.Equal("/workspace", signIn.Headers.Location!.OriginalString);
        var ticket = Assert.Single(signIn.Headers.GetValues("Set-Cookie"),
            value => value.StartsWith("__Host-Nexus." + clientId + "=", StringComparison.Ordinal));
        return ticket.Split(';')[0];
    }
}
