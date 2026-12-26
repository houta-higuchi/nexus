using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Xunit;

namespace Nexus.Iam.IntegrationTests.Fixtures;

internal static class VersionGrantBrowser
{
    public static async Task RunAsync(HttpClient gateway, Guid file, Guid version, Guid role, Guid organization, Guid? inspectorTarget = null)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Configuration.Sources.Clear();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, 0));
        await using var app = builder.Build();
        var prefix = "/" + Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var routes = app.MapGroup(prefix);
        var grants = $"/api/file/files/{file}/versions/{version}/grants";
        routes.MapGet("/bff/user", ForwardAsync);
        routes.MapGet("/bff/user/apps", ForwardAsync);
        routes.MapPost("/bff/activity", ForwardAsync);
        routes.MapGet(grants, ForwardAsync);
        routes.MapPost(grants, ForwardAsync);
        routes.MapDelete(grants + "/{grantId:guid}", ForwardAsync);
        if (inspectorTarget.HasValue)
        {
            var versionPath = $"/api/file/files/{file}/versions/{version}";
            routes.MapGet(versionPath + "/grant-sources", ForwardAsync);
            routes.MapPost(versionPath + "/remaining-access", ForwardAsync);
            routes.MapPost($"/api/file/files/{file}/grants", ForwardAsync);
            routes.MapDelete($"/api/file/files/{file}/grants/{{grantId:guid}}", ForwardAsync);
        }
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(5));
        await app.StartAsync(timeout.Token);

        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !System.IO.File.Exists(Path.Combine(root.FullName, "Nexus.slnx"))) root = root.Parent;
        var start = new ProcessStartInfo("node", "tests/version-grants.live.mjs")
        {
            WorkingDirectory = Path.Combine(root!.Parent!.FullName, "apps", "file-admin"),
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        start.Environment["FILE_VERSION_GATEWAY"] = app.Urls.Single() + prefix;
        start.Environment["FILE_ID"] = file.ToString();
        start.Environment["VERSION_ID"] = version.ToString();
        start.Environment["ROLE_ID"] = role.ToString();
        start.Environment["ORGANIZATION_ID"] = organization.ToString();
        if (inspectorTarget.HasValue) start.Environment["INSPECTED_USER"] = inspectorTarget.Value.ToString();
        using var child = Process.Start(start)!;
        try
        {
            var output = child.StandardOutput.ReadToEndAsync(timeout.Token);
            var errors = child.StandardError.ReadToEndAsync(timeout.Token);
            await child.WaitForExitAsync(timeout.Token);
            var diagnostic = await output + await errors;
            Assert.True(child.ExitCode == 0, diagnostic.Replace(prefix, "/[redacted]"));
        }
        finally
        {
            if (!child.HasExited) child.Kill(entireProcessTree: true);
            await app.StopAsync();
        }

        async Task ForwardAsync(HttpContext context)
        {
            var source = context.Request;
            var path = source.Path.Value![prefix.Length..] + source.QueryString;
            using var request = new HttpRequestMessage(new HttpMethod(source.Method), path);
            // Use the fixture's site cookie and origin, but never let its default CSRF header mask a missing one.
            if (!HttpMethods.IsGet(source.Method))
                request.Headers.Add("X-Nexus-CSRF", source.Headers["X-Nexus-CSRF"].ToString());
            if (source.ContentLength > 0 || source.Headers.TransferEncoding.Count > 0)
            {
                request.Content = new StreamContent(source.Body);
                if (source.ContentType != null) request.Content.Headers.Add("Content-Type", source.ContentType);
            }
            using var response = await gateway.SendAsync(request, context.RequestAborted);
            context.Response.StatusCode = (int)response.StatusCode;
            context.Response.ContentType = response.Content.Headers.ContentType?.ToString();
            context.Response.Headers.CacheControl = "no-store";
            await response.Content.CopyToAsync(context.Response.Body, context.RequestAborted);
        }
    }
}
