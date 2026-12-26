using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace Nexus.Application.Contracts.Authorization;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class PermissionOptionInput
{
    private readonly string scope;
    private readonly string field;
    private readonly string? search;
    private readonly string? cursor;
    private readonly int limit;

    public PermissionOptionInput(string scope, string field, int limit, string? search = null, string? cursor = null)
    {
        this.scope = scope;
        this.field = field;
        this.limit = limit;
        this.search = search;
        this.cursor = cursor;
    }

    [Required, MaxLength(1024)]
    public string Scope { get { return scope; } }
    [Required, MaxLength(64)]
    public string Field { get { return this.field; } }
    [Range(1, 100)]
    public int Limit { get { return limit; } }
    [MaxLength(128)]
    public string? Search { get { return search; } }
    [MaxLength(256)]
    public string? Cursor { get { return cursor; } }
}
