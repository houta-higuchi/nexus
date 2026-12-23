using System.Globalization;
using System.Resources;

namespace Nexus.Domain.Shared.Localization;

public sealed class ErrorMessages<TModule>
{
    private readonly ResourceManager resources;

    public ErrorMessages(string resource)
    {
        var assembly = typeof(TModule).Assembly;
        resources = new ResourceManager($"{assembly.GetName().Name}.{resource}", assembly);
    }

    public string Get(string code, params object?[] arguments)
    {
        var template = resources.GetString(code);
        if (string.IsNullOrWhiteSpace(template)) return code;
        try
        {
            return string.Format(CultureInfo.CurrentCulture, template, arguments);
        }
        catch (FormatException)
        {
            return code;
        }
    }
}
