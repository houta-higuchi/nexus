namespace Nexus.File.Errors;

public static class FileTaskErrorCodes
{
    public const string Missing = "Nexus.File:TaskMissing";
    public const string Conflict = "Nexus.File:TaskStateConflict";
    public const string Invalid = "Nexus.File:InvalidTask";
    public const string Denied = "Nexus.File:BatchDenied";
    public const string Partial = "Nexus.File:BatchFailures";
}
