using Nexus.File.Errors;
using Volo.Abp;

namespace Nexus.File.Tags;

internal static class TagSelection
{
    public static (string Name, string? Value)[] Map(TagInput[]? tags) =>
        tags?.Select(t => t == null ? throw new BusinessException(TagErrorCodes.Invalid) : (t.Name, t.Value))
            .ToArray() ?? [];
}
