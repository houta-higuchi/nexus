using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Nexus.EntityFrameworkCore.PostgreSql.Diagnostics;
using Nexus.Iam.Errors;
using Volo.Abp;

namespace Nexus.Iam.EntityFrameworkCore;

// Identity and IAM use separate contexts within the same unit of work.
internal sealed class UniqueConstraintInterceptor : SaveChangesInterceptor
{
    public UniqueConstraintInterceptor()
    {
    }

    public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData,
        CancellationToken cancellationToken = default)
    {
        if (eventData.Exception is DbUpdateException error &&
            PostgreSqlErrors.Classify(error) == DatabaseError.UniqueViolation)
            throw new BusinessException(IamErrorCodes.DuplicateRecord, innerException: error);

        return Task.CompletedTask;
    }
}
