namespace Nexus.File.Uploads;

public sealed class UploadOptions
{
    private bool _newFilesOnly;

    public bool NewFilesOnly
    {
        get { return _newFilesOnly; }
        set { _newFilesOnly = value; }
    }

    private bool _allowAnonymous;

    private bool _asyncCompletion;

    public bool AsyncCompletion
    {
        get { return _asyncCompletion; }
        set { _asyncCompletion = value; }
    }

    public UploadOptions()
    {
    }

    public bool AllowAnonymous
    {
        get { return _allowAnonymous; }
        set { _allowAnonymous = value; }
    }
}
