using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Configuration.EnvironmentVariables;
using Microsoft.Extensions.Configuration.Memory;

namespace Nexus.Configuration.Nacos.Extensions;

public static class NacosConfigurationExtensions
{
    public static async Task AddNacosAsync(this ConfigurationManager configuration)
    {
        var settings = configuration.GetSection("Nacos");
        if (!settings.GetValue<bool>("Enabled")) return;

        using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false })
        {
            BaseAddress = new Uri(settings["ServerUrl"]!.TrimEnd('/') + "/")
        };
        using var credentials = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["username"] = settings["Username"]!,
            ["password"] = settings["Password"]!
        });
        using var login = await client.PostAsync("v3/auth/user/login", credentials);
        var identity = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer",
            identity.GetProperty("accessToken").GetString());

        var path = QueryHelpers.AddQueryString("v3/client/cs/config", new Dictionary<string, string?>
        {
            ["namespaceId"] = settings["NamespaceId"],
            ["groupName"] = settings["Group"],
            ["dataId"] = settings["DataId"]
        });
        var response = await client.GetFromJsonAsync<JsonElement>(path);
        var document = response.GetProperty("data").GetProperty("content").GetString()!;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(document));
        var values = new ConfigurationBuilder().AddJsonStream(stream).Build();

        // ASP.NET Core 先加载宿主的带前缀变量，应用级环境变量才是远程配置的上界。
        var sources = configuration.Sources;
        var environment = sources.OfType<EnvironmentVariablesConfigurationSource>()
            .First(source => string.IsNullOrEmpty(source.Prefix));
        sources.Insert(sources.IndexOf(environment), new MemoryConfigurationSource { InitialData = values.AsEnumerable() });
    }
}
