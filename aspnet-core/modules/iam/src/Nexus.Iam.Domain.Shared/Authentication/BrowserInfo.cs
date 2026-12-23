namespace Nexus.Iam.Authentication;

public static class BrowserInfo
{
    public static string? BrowserName(string? browser) =>
        new[] { "Edg", "Firefox", "Chrome", "Safari" }.FirstOrDefault(
            name => browser?.Contains(name + "/", StringComparison.OrdinalIgnoreCase) == true) switch
        {
            "Edg" => "Edge",
            var name => name
        };
}
