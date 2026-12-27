namespace Nexus.File.Recognition.Authorization;

// 独立核验来源种类与保护状态的可见性。文件详情或预览许可均不适用。
public interface ILegacyTagSourceGrant
{
    Task<bool> CanReadAsync(Guid actor, Guid fileId, Guid versionId, Guid tagId, Guid? tagValueId,
        CancellationToken ct);
}
