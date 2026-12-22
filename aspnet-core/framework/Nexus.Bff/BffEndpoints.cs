using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace Nexus.Bff;

public static class BffEndpoints
{
    public static void MapBff(this WebApplication app, string code)
    {
        app.MapGet("/bff/login", (string? returnUrl) =>
        {
            var path = returnUrl ?? "/";
            var decoded = Uri.UnescapeDataString(path);
            if (!path.StartsWith('/') || decoded.StartsWith("//", StringComparison.Ordinal)
                || decoded.Contains('\\') || decoded.Any(char.IsControl))
                return Results.BadRequest();
            return Results.Challenge(new AuthenticationProperties { RedirectUri = path }, ["oidc"]);
        });
        app.MapPost(BackchannelEndpoint.Path, BackchannelEndpoint.ReceiveAsync);
        app.MapPost("/bff/logout", async (HttpContext ctx, IOptionsMonitor<OpenIdConnectOptions> options) =>
        {
            if (await ctx.GetTokenAsync("access_token") is not { } token) return Results.Unauthorized();
            var oidc = options.Get("oidc");
            using var request = new HttpRequestMessage(HttpMethod.Post,
                new Uri(new Uri(oidc.Authority!), "auth/session?application=" + Uri.EscapeDataString(code)))
            {
                Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["action"] = "logout" })
            };
            request.Headers.Authorization = new("Bearer", token);
            using var response = await oidc.Backchannel.SendAsync(request, ctx.RequestAborted);
            if (response.StatusCode != System.Net.HttpStatusCode.NoContent)
                return Results.StatusCode(response.StatusCode == System.Net.HttpStatusCode.Unauthorized ? 401 : 503);
            return Results.SignOut(authenticationSchemes: ["session"]);
        });
        app.Use(async (ctx, next) =>
        {
            var isApi = ctx.Request.Path.StartsWithSegments("/api", out var rest);
            var activity = ctx.Request.Path == "/bff/activity" && HttpMethods.IsPost(ctx.Request.Method);
            if (!activity && !isApi && !ctx.Request.Path.StartsWithSegments("/bff/user"))
            {
                await next();
                return;
            }
            ctx.Response.Headers.CacheControl = "no-store";
            var path = Uri.UnescapeDataString(rest.Value ?? "");
            if (isApi && (path.StartsWith("//", StringComparison.Ordinal) || path.IndexOfAny([':', '\\']) >= 0))
            {
                ctx.Response.StatusCode = 400;
                return;
            }

            var token = await ctx.GetTokenAsync("access_token");
            if (token == null)
            {
                ctx.Response.StatusCode = 401;
                return;
            }
            var oidc = ctx.RequestServices.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get("oidc");
            var listApps = ctx.Request.Path == "/bff/user/apps";
            var page = 1;
            if (listApps && ctx.Request.Query.TryGetValue("page", out var raw) &&
                (!int.TryParse(raw, out page) || page is < 1 or > int.MaxValue / 50))
            {
                ctx.Response.StatusCode = 400;
                return;
            }
            var endpoint = new Uri(new Uri(oidc.Authority!), "auth/session?application=" + Uri.EscapeDataString(code)
                + (listApps ? $"&listApps=true&page={page}" : ""));
            using var request = new HttpRequestMessage(HttpMethod.Get, endpoint);
            if (activity) request.Headers.Add("X-Nexus-Activity", "1");
            request.Headers.Authorization = new("Bearer", token);
            using var response = await oidc.Backchannel.SendAsync(request, ctx.RequestAborted);
            if (!response.IsSuccessStatusCode)
            {
                ctx.Response.StatusCode = (int)response.StatusCode is 401 or 403 ? (int)response.StatusCode : 503;
                return;
            }
            var user = await response.Content.ReadFromJsonAsync<JsonElement>(ctx.RequestAborted);
            if (user.GetProperty("sub").GetString() != ctx.User.FindFirst("sub")?.Value)
            {
                ctx.Response.StatusCode = 401;
                return;
            }
            if (isApi)
            {
                ctx.Request.Headers.Remove("Cookie");
                ctx.Request.Headers.Remove("X-Nexus-Activity");
                ctx.Request.Headers.Authorization = "Bearer " + token;
                ctx.Response.OnStarting(() =>
                {
                    ctx.Response.Headers.Remove("Set-Cookie");
                    return Task.CompletedTask;
                });
            }
            else ctx.Items["user"] = user;
            await next();
        });
        app.MapGet("/bff/user/apps", (HttpContext ctx) =>
            Results.Ok(((JsonElement)ctx.Items["user"]!).GetProperty("applications")));
        app.MapPost("/bff/activity", () => Results.NoContent());
        app.MapGet("/bff/user", (HttpContext ctx) =>
        {
            var user = (JsonElement)ctx.Items["user"]!;
            return Results.Ok(new
            {
                userId = user.GetProperty("sub"), username = user.GetProperty("userName"),
                realName = user.GetProperty("realName"), permissions = user.GetProperty("permissions"),
                roles = Array.Empty<string>(), homePath = "/workspace"
            });
        });
        if (app.Configuration[code + ":Api"] is { } target)
        {
            var api = new Uri(target);
            if (api.Scheme != "https" || api.AbsolutePath != "/" || api.UserInfo + api.Query + api.Fragment != "")
                throw new InvalidOperationException("API destination must be a trusted HTTPS origin");
            app.MapForwarder("/api/{**path}", api.AbsoluteUri);
        }
    }
}
