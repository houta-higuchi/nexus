namespace Nexus.File.Errors;

public static class DirectoryErrorCodes
{
    public const string DuplicateName = "Nexus.File:DuplicateDirectoryName";
    public const string InvalidName = "Nexus.File:InvalidDirectoryName";
    public const string Cycle = "Nexus.File:DirectoryCycle";
    public const string Missing = "Nexus.File:DirectoryMissing";
    public const string NotEmpty = "Nexus.File:DirectoryNotEmpty";
    public const string ManualSourceRequired = "Nexus.File:ManualSourceRequired";
    public const string Deleting = "Nexus.File:DirectoryDeleting";
}
