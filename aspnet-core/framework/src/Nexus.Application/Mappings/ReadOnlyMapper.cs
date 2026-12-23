using Volo.Abp.Mapperly;

namespace Nexus.Application.Mappings;

public abstract class ReadOnlyMapper<TSource, TDto> : MapperBase<TSource, TDto>
{
    protected ReadOnlyMapper()
    {
    }

    public sealed override void Map(TSource source, TDto destination)
    {
        throw new NotSupportedException($"{typeof(TDto).Name} is read-only.");
    }
}
