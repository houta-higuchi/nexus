namespace Nexus.File.Uploads;

public sealed class UploadOptions
{
    private bool _allowAnonymous;

    public UploadOptions()
    {
    }

    public bool AllowAnonymous
    {
        get { return _allowAnonymous; }
        set { _allowAnonymous = value; }
    }
}
