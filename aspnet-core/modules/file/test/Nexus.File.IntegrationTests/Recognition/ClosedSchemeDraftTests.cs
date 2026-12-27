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

public sealed class ClosedSchemeDraftTests : FileApiTestBase
{
    public ClosedSchemeDraftTests()
    {
    }

    [Fact]
    public async Task File_session_alone_cannot_manage_drafts_and_no_draft_controller_is_published()
    {
        var actions = _services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>().Select(action => action.ControllerTypeInfo.AsType()).ToArray();
        Assert.Contains(actions, typeof(ITagAppService).IsAssignableFrom);
        Assert.DoesNotContain(actions, typeof(ISchemeDraftAppService).IsAssignableFrom);
        Assert.DoesNotContain(actions, typeof(ISchemeVersionAppService).IsAssignableFrom);

        using var scope = _services.CreateScope();
        var principal = scope.ServiceProvider.GetRequiredService<ICurrentPrincipalAccessor>();
        var actor = Guid.NewGuid();
        var id = Guid.NewGuid();
        var identity = new ClaimsIdentity([
            new Claim(AbpClaimTypes.UserId, actor.ToString()), FileAccessGrant.Verified(actor)
        ], "InProcess");
        using var current = principal.Change(new ClaimsPrincipal(identity));
        var service = scope.ServiceProvider.GetRequiredService<ISchemeDraftAppService>();
        var input = new SaveSchemeDraftInput(0, "检测", [new FilenameRuleInput(Guid.NewGuid(), "SN[0-9]+")], null);
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => service.GetAsync(id, default));
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => service.SaveAsync(id, input, default));
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => service.PreviewAsync(id,
            new PreviewSchemeInput(1, "SN001_检测报告.pdf"), default));

        var versions = scope.ServiceProvider.GetRequiredService<ISchemeVersionAppService>();
        var trial = Guid.NewGuid();
        await Assert.ThrowsAsync<AbpAuthorizationException>(() =>
            versions.RunTrialAsync(id, new RunSchemeTrialInput(1, "A123_合成样本.pdf"), default));
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => versions.GetTrialAsync(id, trial, default));
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => versions.GetSelectionAsync(id, default));
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => versions.GetVersionAsync(id, 1, default));
        await Assert.ThrowsAsync<AbpAuthorizationException>(() =>
            versions.PublishAsync(id, new PublishSchemeInput(1, 0, trial), default));
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => versions.RollbackAsync(id, 2, 1, default));
        await Assert.ThrowsAsync<AbpAuthorizationException>(() => versions.DisableAsync(id, 1, default));
    }
}
