using System.ComponentModel.DataAnnotations;

namespace Nexus.HttpApi.Tests.Catalog;

public sealed class UpdateNoteInput
{
    private int _adjustment;

    public UpdateNoteInput()
    {
    }

    [Range(1, 100)]
    public int Adjustment
    {
        get { return _adjustment; }
        set { _adjustment = value; }
    }
}
