using Microsoft.Extensions.Configuration;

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
        catch (FileNotFoundException)
        {
            return false;
        }
    }
}
