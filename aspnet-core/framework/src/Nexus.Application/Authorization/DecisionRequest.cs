using System.Net;
using System.Net.Http.Headers;

namespace Nexus.Application.Authorization;

internal static class DecisionRequest
{
    internal static HttpRequestMessage Create(HttpClient authority, string credential, string proof)
    {
        if (authority.BaseAddress is not { Scheme: "https", UserInfo: "" } || credential.Length < 32)
            throw new HttpRequestException("Authorization unavailable.", null, HttpStatusCode.ServiceUnavailable);
        var request = new HttpRequestMessage(HttpMethod.Post, "/authorization/v1/decisions");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", credential);
        request.Headers.Add("X-Nexus-Subject-Proof", proof);
        return request;
    }

    internal static void RequireSuccess(HttpStatusCode status)
    {
        if (status == HttpStatusCode.OK) return;
        if (status is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.Conflict)
            throw new HttpRequestException("Authorization denied.", null, status);
        throw new HttpRequestException("Authorization unavailable.", null, HttpStatusCode.ServiceUnavailable);
    }
}
