namespace Nexus.File.VersionGrants;

public interface IFileLauncher
{
    Task<LaunchReceiptDto> IssueAsync(FileSelectionInput input, CancellationToken ct);
}
