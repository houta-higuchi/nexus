using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Users;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;

namespace Nexus.Iam.EntityFrameworkCore.Users;

public sealed class EfCoreUserDirectoryRepository : IUserDirectoryRepository, ITransientDependency
{
    private readonly IDbContextProvider<IamDbContext> databases;

    public EfCoreUserDirectoryRepository(IDbContextProvider<IamDbContext> databases)
    {
        this.databases = databases;
    }

    public async Task LockAdministratorsAsync(CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtext('Nexus.Iam.Administrators'))", ct);
    }

    public async Task<(bool IsAdministrator, bool HasOtherActiveAdministrator)> AdministratorsAsync(Guid userId, DateTimeOffset now, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var administrators = from u in db.Set<IdentityUser>()
                             join m in db.Set<IdentityUserRole>() on u.Id equals m.UserId
                             join r in db.Set<IdentityRole>() on m.RoleId equals r.Id
                             where !u.IsDeleted && r.Name == AdministratorGuard.Role && u.IsActive select u;
        var member = await administrators.AnyAsync(u => u.Id == userId, ct);
        // Only direct global, permanent membership counts. Password login is the sole sign-in method.
        var other = await administrators.AnyAsync(u => u.Id != userId && !string.IsNullOrEmpty(u.PasswordHash) &&
            (!u.LockoutEnabled || u.LockoutEnd == null || u.LockoutEnd <= now), ct);
        return (member, other);
    }

    public async Task LockLoginAsync(string? normalizedName, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT pg_advisory_xact_lock(9, hashtext({normalizedName}))", ct);
    }

    public async Task<bool> HasDuplicateAsync(Guid? id, string? normalizedName, string? normalizedEmail, string? phone, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Set<IdentityUser>().AnyAsync(u => !u.IsDeleted && u.Id != id &&
            (u.NormalizedUserName == normalizedName || (normalizedEmail != null && u.NormalizedEmail == normalizedEmail)
                || (phone != null && u.PhoneNumber == phone)), ct);
    }

    public async Task<(int Total, List<UserDirectoryEntry> Rows)> ListAsync(string? userName, int page, int pageSize, CancellationToken ct, Guid[]? allowed = null)
    {
        var db = await databases.GetDbContextAsync();
        var query = db.Set<IdentityUser>().AsNoTracking().Where(u => !u.IsDeleted);
        if (allowed != null)
        {
            var protectedUsers = from m in db.Set<IdentityUserRole>()
                                 join r in db.Set<IdentityRole>() on m.RoleId equals r.Id
                                 where r.Name == AdministratorGuard.Role select m.UserId;
            query = query.Where(u => allowed.Contains(u.Id) && !protectedUsers.Contains(u.Id));
        }
        if (!string.IsNullOrWhiteSpace(userName))
        {
            var filter = userName.Trim().ToUpperInvariant();
            query = query.Where(u => u.NormalizedUserName.Contains(filter));
        }
        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(u => u.NormalizedUserName).ThenBy(u => u.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new UserDirectoryEntry(
                u.Id, u.UserName, u.Name, u.Email, u.PhoneNumber, u.IsActive, u.CreationTime,
                u.LastModificationTime, u.ExtraProperties, u.LockoutEnd, u.LockoutEnabled,
                (from m in db.Set<IdentityUserRole>()
                         join r in db.Set<IdentityRole>() on m.RoleId equals r.Id
                         where m.UserId == u.Id orderby r.Name select r.Name).ToArray()
            )).ToListAsync(ct);
        return (total, rows);
    }
}
