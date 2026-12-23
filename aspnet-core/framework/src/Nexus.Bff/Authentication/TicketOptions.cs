using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;

namespace Nexus.Bff.Authentication;

internal sealed class BffClient
{
    private readonly string _id;

    public BffClient(string id)
    {
        _id = id;
    }

    public string Id
    {
        get { return _id; }
    }
}

internal sealed class TicketOptions : IConfigureNamedOptions<CookieAuthenticationOptions>
{
    private readonly TicketCache cache;

    public TicketOptions(TicketCache cache)
    {
        this.cache = cache;
    }

    public void Configure(CookieAuthenticationOptions options) => Configure(Options.DefaultName, options);

    public void Configure(string? name, CookieAuthenticationOptions options)
    {
        if (name == "session") options.SessionStore = cache;
    }
}
