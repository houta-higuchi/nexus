using Microsoft.Extensions.Configuration;
using Nexus.File.Errors;
using Volo.Abp;

namespace Nexus.File.Permissions;

// The isolated deployment retains this directory with its shared File storage across restarts.
public static class FileCutover
{
    public static bool IsRetired(IConfiguration settings)
    {
        if (settings["File:DiskRoot"] is not { Length: > 0 } root) return false;
        try
        {
            System.IO.File.GetAttributes(Path.Combine(root, ".nexus-file-cutover"));
            return true;
        }
        catch (FileNotFoundException) when (Directory.Exists(root))
        {
            return false;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            // A missing or unreadable mount cannot establish that legacy access is still allowed.
            throw new BusinessException(UploadErrorCodes.DefaultStorageUnavailable, innerException: error);
        }
    }
}
