using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Options;
using Nexus.File.Uploads;
using Volo.Abp.Users;

namespace Nexus.File.HttpApi;

public sealed class UploadAuthorizationFilter : IAuthorizationFilter
{
    private readonly ICurrentUser _user;
    private readonly UploadOptions _options;

    public UploadAuthorizationFilter(ICurrentUser user, IOptions<UploadOptions> options)
    {
        _user = user;
        _options = options.Value;
    }

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (!_user.IsAuthenticated && !_options.AllowAnonymous)
            context.Result = new UnauthorizedResult();
    }
}
