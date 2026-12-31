using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Nexus.Bff.Middleware;

namespace Nexus.Bff.Endpoints;

public static class BffEndpoints
{
    public static void MapMachineGateway(this WebApplication app, string site)
    {
        Uri Origin(string key)
        {
            var uri = new Uri(app.Configuration[site + ":" + key]!);
            if (uri.Scheme != "https" || uri.AbsolutePath != "/" || uri.UserInfo + uri.Query + uri.Fragment != "")
                throw new InvalidOperationException("Machine gateway requires trusted HTTPS origins");
            return uri;
        }
        app.UseMiddleware<GatewayAuthorizationMiddleware>(Origin("MachineAuthority"), site, true);
        app.MapForwarder("/api/{**path}", Origin("Api").AbsoluteUri);
    }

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
        app.MapPost(BackchannelEndpoint.Path, (BackchannelEndpoint handler, HttpContext ctx) => handler.ReceiveAsync(ctx));
        app.MapPost("/bff/logout", (GatewayLogout handler, HttpContext ctx) => handler.LogoutAsync(ctx, code));
        app.UseMiddleware<SessionMiddleware>(code);
        app.MapGet("/bff/user/apps", (HttpContext ctx) =>
            Results.Ok(((JsonElement)ctx.Items["user"]!).GetProperty("applications")));
        app.MapPost("/bff/activity", () => Results.NoContent());
        app.MapGet("/bff/user", (HttpContext ctx) =>
        {
            var user = (JsonElement)ctx.Items["user"]!;
            var permissions = user.GetProperty("permissions").EnumerateArray().Select(p => p.GetString());
            if (code == "Assistant")
            {
                const string upload = GatewayAuthorizationMiddleware.Upload;
                permissions = permissions.Where(p => p != upload);
                if (ctx.Items[upload] is true) permissions = permissions.Append(upload);
            }
            if (ctx.Items["File.Workbench"] is bool allowed)
            {
                const string current = GatewayAuthorizationMiddleware.Current;
                const string versions = GatewayAuthorizationMiddleware.Versions;
                const string sources = GatewayAuthorizationMiddleware.GrantSources;
                const string list = GatewayAuthorizationMiddleware.VersionGrantList;
                permissions = permissions.Where(p => p != "File.Workbench" && p != list && p != sources && p != current && p != versions &&
                    p?.StartsWith("File.Cutover.", StringComparison.Ordinal) != true);
                if (allowed) permissions = permissions.Append("File.Workbench");
                if (ctx.Items[current] is true) permissions = permissions.Append(current);
                if (ctx.Items[versions] is true) permissions = permissions.Append(versions);
                if (ctx.Items[list] is true) permissions = permissions.Append(list);
                if (ctx.Items[sources] is true) permissions = permissions.Append(sources);
            }
            return Results.Ok(new
            {
                userId = user.GetProperty("sub"), username = user.GetProperty("userName"),
                realName = user.GetProperty("realName"), permissions,
                roles = Array.Empty<string>(), homePath = "/workspace"
            });
        });
        if (code == "File" && app.Configuration["File:Authorization:Migration"] != null)
            throw new InvalidOperationException("File migration settings were retired. Publish FileCutover first.");
        if (app.Configuration[code + ":Api"] is { } target)
        {
            var api = new Uri(target);
            if (api.Scheme != "https" || api.AbsolutePath != "/" || api.UserInfo + api.Query + api.Fragment != "")
                throw new InvalidOperationException("API destination must be a trusted HTTPS origin");
            if (code == "IAM") app.UseMiddleware<GatewayAuthorizationMiddleware>(api, code, false);
            if (code is "Assistant" or "AiAdmin")
            {
                var settings = app.Configuration.GetSection(code + ":Authorization");
                if (!Uri.TryCreate(settings["Authority"], UriKind.Absolute, out var authority) ||
                    authority.Scheme != "https" || authority.AbsolutePath != "/" ||
                    authority.UserInfo + authority.Query + authority.Fragment != "" ||
                    string.IsNullOrWhiteSpace(settings["Revision"]))
                    throw new InvalidOperationException("AI authorization requires a trusted HTTPS origin and revision");
                app.UseMiddleware<GatewayAuthorizationMiddleware>(authority, code, false, settings.GetSection("Revision").Path);
            }
            if (code == "File" && app.Configuration.GetSection("File:Authorization").Exists())
            {
                var authority = new Uri(app.Configuration["File:Authorization:Authority"]!);
                if (authority.Scheme != "https" || authority.AbsolutePath != "/" ||
                    authority.UserInfo + authority.Query + authority.Fragment != "")
                    throw new InvalidOperationException("File authorization requires a trusted HTTPS origin");
                app.UseWhen(ctx => ctx.Request.Path.StartsWithSegments("/api/file/tasks/batch") ||
                    ctx.Items.ContainsKey("File.Cutover") && (ctx.Request.Path.StartsWithSegments("/bff/user") ||
                        ctx.Request.Path.StartsWithSegments("/api")),
                    branch => branch.UseMiddleware<GatewayAuthorizationMiddleware>(authority, code, false));
            }
            app.MapForwarder("/api/{**path}", api.AbsoluteUri);
        }
    }
}
