using Nexus.Domain.Shared.Authorization;

namespace Nexus.Iam.IntegrationTests.Products;

[PermissionResource("ProjectMembership", "项目参与关系", "internal")]
internal sealed class ProjectMembership
{
    private readonly Guid userId;
    private readonly Guid projectId;

    public ProjectMembership(Guid userId, Guid projectId)
    {
        this.userId = userId;
        this.projectId = projectId;
    }

    public Guid UserId { get { return userId; } }
    public Guid ProjectId { get { return projectId; } }
}
