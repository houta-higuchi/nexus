namespace Nexus.Application.Authorization;

/// <summary>Server-side description of projected export cells, never a reusable authorization decision.</summary>
public sealed class ExportScope<TKey> where TKey : notnull
{
    private readonly (Guid Actor, Guid? Tenant, string Operation, string Resource, string Purpose) source;
    private readonly Dictionary<(TKey Row, string Field), string?> cells;

    public ExportScope(Guid actor, Guid? tenant, string operation, string resource, string purpose,
        IEnumerable<(TKey Row, string Field, string? Mask)> projected)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(actor, Guid.Empty);
        ArgumentException.ThrowIfNullOrWhiteSpace(operation);
        ArgumentException.ThrowIfNullOrWhiteSpace(resource);
        ArgumentException.ThrowIfNullOrWhiteSpace(purpose);
        source = (actor, tenant, operation, resource, purpose);
        cells = projected.ToDictionary(cell => (cell.Row, cell.Field), cell => cell.Mask);
    }

    public bool Covers(ExportScope<TKey> original) =>
        source == original.source && original.cells.Count > 0 && original.cells.All(cell =>
            cells.TryGetValue(cell.Key, out var mask) && (mask == null || mask == cell.Value));
}
