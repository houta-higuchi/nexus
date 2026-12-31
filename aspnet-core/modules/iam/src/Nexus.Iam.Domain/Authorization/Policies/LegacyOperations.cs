namespace Nexus.Iam.Authorization;

// Frozen at 5448426. New contracts must not silently become legacy grants.
internal static class LegacyOperations
{
    internal static Dictionary<string, string[]> For(string application)
    {
        var operations = new Dictionary<string, string[]>(StringComparer.Ordinal);
        void Add(string group, string feature, params string[] actions)
        {
            foreach (var action in actions)
                operations.Add($"{application}.{group}.{action}", [feature]);
        }

        if (application == "File")
        {
            const string access = "File" + ApplicationGrants.AccessSuffix;
            operations.Add(ApplicationGrants.FileWorkbench, [ApplicationGrants.FileWorkbench]);
            Add("ArchiveRule", access, "GetExceptions", "List", "Delete", "Create", "Update");
            Add("Directory", access, "Create", "Update", "List", "GetPath", "Delete");
            Add("File", access, "List", "GetVersions", "GetSources", "Add", "Remove", "Move", "Copy",
                "GetOperations", "GetHistory", "Rename", "Get", "ReplaceTags");
            Add("Preview", access, "Display", "Image");
            Add("Recycle", access, "List", "Delete", "Restore", "Purge");
            Add("Version", access, "Restore", "Download", "DownloadVersion");
            Add("Storage", access, "List", "Create", "SetDefault", "ChangeStatus", "Update", "Delete", "TestConnection");
            Add("Tag", access, "List", "Create", "Update", "Delete", "GetValues", "CreateValue", "UpdateValue", "DeleteValue", "Merge");
            Add("FileTask", access, "List", "Get", "Control", "Batch", "GetFailures");
            Add("Upload", access, "Create", "Correct", "Find", "Get", "UploadPart", "Cancel", "Complete", "Upload");
            return operations;
        }

        if (application != "IAM") throw new ArgumentOutOfRangeException(nameof(application));
        Add("User", ApplicationGrants.Users, "List", "Create", "Update", "SetActive", "Unlock", "ResetPassword", "Delete", "ForceLogout");
        operations.Add("IAM.User.AssignRoles", [ApplicationGrants.Users, ApplicationGrants.Roles]);
        Add("Role", ApplicationGrants.Roles, "List", "GetPermissions", "Create", "Update", "Delete");
        Add("Application", ApplicationGrants.Applications, "List", "Create", "Update");
        Add("Client", ApplicationGrants.Clients, "List", "Create", "Rotate", "Update");
        Add("Session", ApplicationGrants.Sessions, "List");
        Add("Audit", ApplicationGrants.Audit, "List");
        return operations;
    }
}
