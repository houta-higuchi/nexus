using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Nexus.HttpClients.Requests;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Nexus.Bff.Authentication;
using Nexus.Bff.Endpoints;
using Nexus.DataProtection.Configuration;
using Nexus.WebGateway.Middleware;
using Nexus.WebGateway.Routing;
using Yarp.ReverseProxy.Forwarder;

namespace Nexus.WebGateway;

public static class WebGateway
{
    public static async Task Main(string[] args)
    {
        await using var app = await CreateAsync(args);
        await app.RunAsync();
    }

    public static async Task<WebApplication> CreateAsync(string[] args, IConfiguration? settings = null,
        Action<IWebHostBuilder>? configure = null)
    {
        var builder = WebApplication.CreateBuilder(args);
        configure?.Invoke(builder.WebHost);
        if (settings != null) builder.Configuration.AddConfiguration(settings);
        var site = builder.Configuration["Site"] ?? "IAM";
        if (!System.Text.RegularExpressions.Regex.IsMatch(site, @"\A[A-Za-z][A-Za-z0-9_-]{0,63}\z"))
            throw new InvalidOperationException("Invalid gateway site");
        var home = new Uri(builder.Configuration[site + ":Home"]!);
        if (home.Scheme != "https" || home.AbsolutePath != "/" || home.Query + home.Fragment + home.UserInfo != "")
            throw new InvalidOperationException("Gateway home must be an HTTPS origin");
        var config = builder.Configuration;
        builder.AddNexusDataProtection("Nexus.WebGateway." + site);
        if (config[site + ":Api"] != null)
            builder.Services.TryAddSingleton<IForwarderHttpClientFactory, ApiForwarderFactory>();
        builder.Host.UseAutofac();
        await builder.AddApplicationAsync<NexusWebGatewayModule>();
        var machine = config[site + ":MachineAuthority"] != null;
        if (!machine) builder.AddBff(site);
        builder.Services.Configure<OpenIdConnectOptions>("oidc", options =>
        {
            var issuer = new Uri(options.Authority!);
            var settings = config.GetSection("Nexus:HttpClients:Issuer");
            var timeout = options.BackchannelTimeout;
            options.BackchannelTimeout = Timeout.InfiniteTimeSpan;
            options.BackchannelHttpHandler = new HttpTraceHandler("http.oidc", () => issuer,
                () => timeout, 10 * 1024 * 1024)
            {
                InnerHandler = options.BackchannelHttpHandler ?? ClientCertificateTransport.Create(
                    issuer, target => target.AbsolutePath == "/auth/session",
                    settings["ClientCertificate"], settings["ClientCertificatePassword"])
            };
        });
        var app = builder.Build();
        await app.InitializeApplicationAsync();
        app.UseMiddleware<GatewayRequestMiddleware>(home, machine);
        if (machine)
        {
            app.MapMachineGateway(site);
            return app;
        }
        app.UseDefaultFiles();
        app.UseStaticFiles();
        app.UseAuthentication();
        app.MapBff(site);
        app.MapGet("/bff/profile", () => Results.Redirect(new Uri(new Uri(config["Issuer"]!), "/profile").AbsoluteUri));
        app.MapGet("/bff/portal", () => Results.Redirect(config["Issuer"]!));
        if (site == "File")
        {
            app.MapGet("/bff/user/workbench", (HttpContext ctx) =>
            {
                var user = (JsonElement)ctx.Items["user"]!;
                var grants = user.GetProperty("permissions").EnumerateArray();
                var allowed = ctx.Items["File.Workbench"] is bool current
                    ? current : grants.Any(g => g.GetString() == "File.Workbench");
                if (!allowed) return Results.StatusCode(403);
                return Results.Ok(new { username = user.GetProperty("userName") });
            });
        }
        return app;
    }
}
