using System.Linq.Expressions;
using Nexus.Iam.Organizations;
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

    // Null means missing. A visible account without a primary organization uses the same sentinel as the directory.
    public async Task<Guid?> PrimaryOrganizationAsync(Guid id, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Set<IdentityUser>().Where(u => !u.IsDeleted && u.Id == id)
            .Select(u => (Guid?)(db.Set<UserMembership>().Where(m => m.UserId == u.Id)
                .Select(m => m.PrimaryId).FirstOrDefault() ?? Guid.Empty)).SingleOrDefaultAsync(ct);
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

    public async Task<List<string[]>> AdministratorFeaturesAsync(DateTimeOffset now, int offset, int size, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var candidates = from u in db.Set<IdentityUser>()
                         join m in db.Set<IdentityUserRole>() on u.Id equals m.UserId
                         join r in db.Set<IdentityRole>() on m.RoleId equals r.Id
                         where !u.IsDeleted && r.Name == AdministratorGuard.Role && u.IsActive &&
                             !string.IsNullOrEmpty(u.PasswordHash) &&
                             (!u.LockoutEnabled || u.LockoutEnd == null || u.LockoutEnd <= now)
                         orderby u.Id
                         select u.Id;
        var ids = await candidates.Skip(offset).Take(size).ToArrayAsync(ct);
        if (ids.Length == 0) return [];
        var grants = await (from m in db.Set<IdentityUserRole>()
                            join r in db.Set<IdentityRole>() on m.RoleId equals r.Id
                            join f in db.RoleFeatures on r.Id equals f.RoleId
                            where ids.Contains(m.UserId) && f.Application == "IAM"
                            select new { m.UserId, f.Features }).ToListAsync(ct);
        var byUser = grants.ToLookup(g => g.UserId);
        return ids.Select(id => byUser[id].SelectMany(g => g.Features).ToArray()).ToList();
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

    public async Task<(int Total, List<UserDirectoryEntry> Rows)> ListAsync(string? userName, int page, int pageSize, CancellationToken ct, Guid[]? allowed = null,
        Guid? id = null, Expression<Func<Guid, Guid, bool>>? range = null)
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
        if (id.HasValue) query = query.Where(u => u.Id == id);
        var memberships = db.Set<UserMembership>();
        if (range != null)
        {
            Expression<Func<IdentityUser, Guid>> primary = u =>
                memberships.Where(m => m.UserId == u.Id).Select(m => m.PrimaryId).FirstOrDefault() ?? Guid.Empty;
            var user = primary.Parameters[0];
            var allowedRow = Expression.Invoke(range, primary.Body, Expression.Property(user, nameof(IdentityUser.Id)));
            query = query.Where(Expression.Lambda<Func<IdentityUser, bool>>(allowedRow, user));
        }
        var total = await query.CountAsync(ct);
        var rows = await query.OrderBy(u => u.NormalizedUserName).ThenBy(u => u.Id)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(u => new UserDirectoryEntry(
                memberships.Where(m => m.UserId == u.Id).Select(m => m.PrimaryId).FirstOrDefault() ?? Guid.Empty,
                u.Id, u.UserName, u.Name, u.Email, u.PhoneNumber, u.IsActive, u.CreationTime,
                u.LastModificationTime, u.ExtraProperties, u.LockoutEnd, u.LockoutEnabled,
                (from m in db.Set<IdentityUserRole>()
                         join r in db.Set<IdentityRole>() on m.RoleId equals r.Id
                         where m.UserId == u.Id orderby r.Name select r.Name).ToArray()
            )).ToListAsync(ct);
        return (total, rows);
    }
}
