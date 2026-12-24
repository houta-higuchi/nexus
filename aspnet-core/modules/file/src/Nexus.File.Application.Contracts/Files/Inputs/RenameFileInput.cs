namespace Nexus.File.Files;

public sealed class RenameFileInput
{
    private readonly string _name;

    public RenameFileInput(string name)
    {
        _name = name;
    }

    public string Name
    {
        get { return _name; }
    }
}
