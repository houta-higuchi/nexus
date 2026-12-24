using Microsoft.Extensions.Options;
using Nexus.File.Tasks;
using Volo.Abp.Uow;

namespace Nexus.File.Archives;

public sealed class RecalculateHandler : ArchiveHandler
{
    public RecalculateHandler(IArchiveRepository archive, FileTaskQueue queue, IUnitOfWorkManager units,
        IOptions<ArchiveOptions> options) : base(archive, queue, units, options)
    {
    }

    public override FileTaskGroup GetGroup() => FileTaskGroup.Recalculate;
}
