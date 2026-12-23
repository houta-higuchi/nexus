using System.ComponentModel.DataAnnotations;

namespace Nexus.HttpApi.Tests.Catalog;

public sealed class NoteInput
{
    private int _quantity;

    public NoteInput()
    {
    }

    [Range(1, 100)]
    public int Quantity
    {
        get { return _quantity; }
        set { _quantity = value; }
    }
}
