using Microsoft.AspNetCore.Mvc;

namespace Nexus.Iam.HttpApi;

[AttributeUsage(AttributeTargets.Class)]
public sealed class IamEndpointAttribute : ServiceFilterAttribute
{
    public IamEndpointAttribute() : base(typeof(AdminFilter))
    {
        Order = int.MinValue;
    }
}
