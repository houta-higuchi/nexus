using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Npgsql;
using Volo.Abp;

namespace Nexus.Iam;

// Identity and IAM use separate contexts within the same unit of work.
internal sealed class UniqueConstraintInterceptor : SaveChangesInterceptor
{
    public UniqueConstraintInterceptor()
    {
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Exception is DbUpdateException
            { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } error)
            throw new BusinessException(IamErrorCodes.DuplicateRecord, innerException: error);

        return Task.CompletedTask;
    }
}
