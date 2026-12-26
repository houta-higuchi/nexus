using Microsoft.EntityFrameworkCore;
using Nexus.Iam.Errors;
using Nexus.Iam.Organizations;
using Volo.Abp.DependencyInjection;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Identity;
using Volo.Abp;

namespace Nexus.Iam.EntityFrameworkCore.Organizations;

public sealed class EfCoreOrganizationRepository : IOrganizationRepository, ITransientDependency
{
    private readonly IDbContextProvider<IamDbContext> databases;

    public EfCoreOrganizationRepository(IDbContextProvider<IamDbContext> databases)
    {
        this.databases = databases;
    }

    public async Task<(long Total, List<Organization> Items)> ListAsync(int offset, int size, CancellationToken ct, Guid[]? allowed = null)
    {
        var db = await databases.GetDbContextAsync();
        var query = db.Organizations.AsNoTracking().Where(x => allowed == null || allowed.Contains(x.Id))
            .OrderBy(node => node.Id);
        return (await query.LongCountAsync(ct), await query.Skip(offset).Take(size).ToListAsync(ct));
    }

    public async Task<OrganizationTree> LockBranchAsync(Guid? id, Guid? parentId, CancellationToken ct)
    {
        var db = await LockAsync(ct);
        // The target and proposed ancestors are sufficient for a move. UNION also terminates on corrupt cycles.
        var roots = new[] { id, parentId }.OfType<Guid>().ToArray();
        var nodes = await db.Organizations.FromSqlInterpolated($"""
            WITH RECURSIVE branch AS (
                SELECT * FROM "Organizations" WHERE "Id" = ANY({roots})
                UNION
                SELECT p.* FROM "Organizations" p JOIN branch c ON p."Id" = c."ParentId"
            )
            SELECT * FROM branch
            """).ToListAsync(ct);
        // Include an active child when disabling a node so the domain can enforce leaf-only deactivation.
        if (id.HasValue && parentId == null)
        {
            var child = await db.Organizations.FirstOrDefaultAsync(n => n.Enabled && n.ParentId == id, ct);
            if (child != null) nodes.Add(child);
        }
        return new OrganizationTree(nodes);
    }

    private async Task<IamDbContext> LockAsync(CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        // Serialize validation and writes across instances until the management transaction commits.
        await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(hashtext('Nexus.Iam.Organizations'))", ct);
        return db;
    }

    public async Task AddAsync(Organization node)
    {
        var db = await databases.GetDbContextAsync();
        db.Organizations.Add(node);
    }

    public async Task<UserMembership> GetMembershipAsync(Guid userId, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        if (!await db.Set<IdentityUser>().AnyAsync(u => u.Id == userId && !u.IsDeleted, ct))
            throw new BusinessException(IamErrorCodes.Missing);
        return await db.UserMemberships.SingleOrDefaultAsync(m => m.UserId == userId, ct) ?? new UserMembership(userId);
    }

    public async Task<OrganizationTree> LockAssignmentsAsync(Guid[] organizationIds, CancellationToken ct)
    {
        var db = await LockAsync(ct);
        return new OrganizationTree(await db.Organizations.Where(n => organizationIds.Contains(n.Id)).ToListAsync(ct));
    }

    public async Task<bool> HasMembersAsync(Guid id, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await (from m in db.UserMemberships
                      join u in db.Set<IdentityUser>() on m.UserId equals u.Id
                      where !u.IsDeleted && m.OrganizationIds.Contains(id)
                      select m.UserId).AnyAsync(ct);
    }

    public async Task AddMembershipAsync(UserMembership member)
    {
        var db = await databases.GetDbContextAsync();
        db.UserMemberships.Add(member);
    }

    public async Task<(long Total, List<Position> Items)> ListPositionsAsync(int offset, int size, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        var query = db.Positions.AsNoTracking().OrderBy(p => p.OrganizationId).ThenBy(p => p.Id);
        return (await query.LongCountAsync(ct), await query.Skip(offset).Take(size).ToListAsync(ct));
    }

    public async Task<Position[]> PositionsAsync(Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return [];
        var db = await databases.GetDbContextAsync();
        var positions = await db.Positions.Where(p => ids.Contains(p.Id)).ToArrayAsync(ct);
        if (positions.Length != ids.Distinct().Count())
            throw new BusinessException(IamErrorCodes.Missing);
        return positions;
    }

    public async Task AddPositionAsync(Position position, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        if (await db.Positions.AnyAsync(p => p.OrganizationId == position.OrganizationId && p.Name == position.Name, ct))
            throw new BusinessException(IamErrorCodes.DuplicateRecord);
        db.Positions.Add(position);
    }

    public async Task<Dictionary<Guid, string>> RoleNamesAsync(Guid[] ids, CancellationToken ct)
    {
        var db = await databases.GetDbContextAsync();
        return await db.Set<IdentityRole>().Where(r => ids.Contains(r.Id)).ToDictionaryAsync(r => r.Id, r => r.Name, ct);
    }
}
