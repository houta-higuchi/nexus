using System.Security.Claims;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Nexus.File.IntegrationTests.Fixtures;
using Nexus.File.Permissions;
using Nexus.File.Recognition;
using Nexus.File.Tags;
using Volo.Abp.Authorization;
using Volo.Abp.Security.Claims;
using Xunit;

namespace Nexus.File.IntegrationTests.Recognition;

public sealed class ClosedTagProfileTests : FileApiTestBase
{
    public ClosedTagProfileTests()
    {
    }

    [Fact]
    public async Task File_session_alone_cannot_manage_profiles_and_no_profile_controller_is_published()
    {
        var actions = _services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>().Select(action => action.ControllerTypeInfo.AsType()).ToArray();
        Assert.Contains(actions, typeof(ITagAppService).IsAssignableFrom);
        Assert.DoesNotContain(actions, typeof(ITagProfileAppService).IsAssignableFrom);

        using var scope = _services.CreateScope();
        var principal = scope.ServiceProvider.GetRequiredService<ICurrentPrincipalAccessor>();
        var actor = Guid.NewGuid();
        var id = Guid.NewGuid();
        var identity = new ClaimsIdentity([
            new Claim(AbpClaimTypes.UserId, actor.ToString()), FileAccessGrant.Verified(actor)
        ], "InProcess");
        using var current = principal.Change(new ClaimsPrincipal(identity));
        var service = scope.ServiceProvider.GetRequiredService<ITagProfileAppService>();
        var input = new SaveTagProfileInput(0, new SaveTagDefinitionInput("报告", [], [], [], [],
            null, "Single", false, "Review", null, false));
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => service.GetAsync(id, default));
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => service.SaveAsync(id, input, default));
    }
}
