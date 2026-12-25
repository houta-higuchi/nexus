using Nexus.File.Errors;
using Volo.Abp;
using Nexus.Application.Contracts.Pagination;

namespace Nexus.File.Files;

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public sealed class FileListInput : PageInput
{
    public void ValidateFilters()
    {
        if (MinSize < 0 || MaxSize < 0 || MinSize > MaxSize ||
            CreatedFrom >= CreatedTo || ModifiedFrom >= ModifiedTo ||
            Archive is not (null or "filed" or "unfiled") || TagMode is not (null or "AND" or "OR") ||
            Extensions?.Any(string.IsNullOrWhiteSpace) == true || Tag?.Any(string.IsNullOrWhiteSpace) == true)
            throw new BusinessException(FileSearchErrorCodes.Invalid);
    }

    public bool IsEmpty() =>
        DirectoryId == null && !IncludeDescendants && !Unfiled && Archive == null &&
        Q == null && Tag == null && TagMode == null && FileName == null && !ExactName &&
        Source == null && CreatorId == null && CreatedFrom == null && CreatedTo == null &&
        ModifiedFrom == null && ModifiedTo == null && ContentType == null &&
        Extensions == null && MinSize == null && MaxSize == null;

    private Guid? _directoryId;
    private bool _unfiled;
    private string? _sort;

    [System.ComponentModel.DataAnnotations.RegularExpression("^(name|modified|created|size)$")]
    public string? Sort
    {
        get { return _sort; }
        set { _sort = value; }
    }

    public FileListInput()
    {
    }

    public Guid? DirectoryId
    {
        get { return _directoryId; }
        set { _directoryId = value; }
    }

    public bool Unfiled
    {
        get { return _unfiled; }
        set { _unfiled = value; }
    }

    private string? _q;
    public string? Q
    {
        get { return _q; }
        set { _q = value; }
    }

    private bool _includeDescendants;
    public bool IncludeDescendants
    {
        get { return _includeDescendants; }
        set { _includeDescendants = value; }
    }

    private string[]? _tag;
    public string[]? Tag
    {
        get { return _tag; }
        set { _tag = value; }
    }

    private string? _tagMode;
    public string? TagMode
    {
        get { return _tagMode; }
        set { _tagMode = value; }
    }

    private string? _fileName;
    public string? FileName
    {
        get { return _fileName; }
        set { _fileName = value; }
    }

    private bool _exactName;
    public bool ExactName
    {
        get { return _exactName; }
        set { _exactName = value; }
    }

    private string[]? _extensions;
    public string[]? Extensions
    {
        get { return _extensions; }
        set { _extensions = value; }
    }

    private string? _contentType;
    public string? ContentType
    {
        get { return _contentType; }
        set { _contentType = value; }
    }

    private string? _source;
    public string? Source
    {
        get { return _source; }
        set { _source = value; }
    }

    private Guid? _creatorId;
    public Guid? CreatorId
    {
        get { return _creatorId; }
        set { _creatorId = value; }
    }

    private DateTimeOffset? _createdFrom;
    public DateTimeOffset? CreatedFrom
    {
        get { return _createdFrom; }
        set { _createdFrom = value; }
    }

    private DateTimeOffset? _createdTo;
    public DateTimeOffset? CreatedTo
    {
        get { return _createdTo; }
        set { _createdTo = value; }
    }

    private DateTimeOffset? _modifiedFrom;
    public DateTimeOffset? ModifiedFrom
    {
        get { return _modifiedFrom; }
        set { _modifiedFrom = value; }
    }

    private DateTimeOffset? _modifiedTo;
    public DateTimeOffset? ModifiedTo
    {
        get { return _modifiedTo; }
        set { _modifiedTo = value; }
    }

    private long? _minSize;
    public long? MinSize
    {
        get { return _minSize; }
        set { _minSize = value; }
    }

    private long? _maxSize;
    public long? MaxSize
    {
        get { return _maxSize; }
        set { _maxSize = value; }
    }

    private string? _archive;
    public string? Archive
    {
        get { return _archive; }
        set { _archive = value; }
    }
}
