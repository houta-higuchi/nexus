namespace Nexus.AspNetCore.Options;

public sealed class NexusWebOptions
{
    private bool ordinaryApi = true;
    private string? corsPolicy;
    private Action<IApplicationBuilder>? configureTenant;

    public bool OrdinaryApi
    {
        get { return ordinaryApi; }
        set { ordinaryApi = value; }
    }

    public string? CorsPolicy
    {
        get { return corsPolicy; }
        set { corsPolicy = value; }
    }

    public Action<IApplicationBuilder>? ConfigureTenant
    {
        get { return configureTenant; }
        set { configureTenant = value; }
    }
}
