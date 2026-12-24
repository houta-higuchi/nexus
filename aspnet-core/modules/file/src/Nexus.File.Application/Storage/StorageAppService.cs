using Microsoft.Extensions.Options;
using Nexus.File.Uploads;
using Volo.Abp.Timing;
using Nexus.File.Errors;
using Volo.Abp;
using Volo.Abp.Guids;
using Volo.Abp.Uow;
using Nexus.Application.Contracts.Pagination;
using Nexus.File.Files;
using Volo.Abp.Application.Services;
using Volo.Abp.Auditing;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Users;

namespace Nexus.File.Storage;

[DisableAuditing]
public class StorageAppService : ApplicationService, IStorageAppService
{
    private readonly IStorageConfiguration _configuration;
    private readonly IStorageRepository _instances;
    private readonly IGuidGenerator _ids;
    private readonly IRepository<UploadSession, Guid> _sessions;
    private readonly IClock _clock;
    private readonly UploadRetention _retention;
    private readonly ICurrentUser _user;
    private readonly IRepository<StorageInstance, Guid> _storage;
    private readonly IRepository<Blob, Guid> _blobs;

    public StorageAppService(ICurrentUser user, IRepository<StorageInstance, Guid> storage, IRepository<Blob, Guid> blobs,
        IStorageConfiguration configuration, IStorageRepository instances, IGuidGenerator ids,
        IRepository<UploadSession, Guid> sessions, IClock clock, IOptions<UploadRetention> retention)
    {
        _configuration = configuration;
        _instances = instances;
        _ids = ids;
        _sessions = sessions;
        _clock = clock;
        _retention = retention.Value;
        _user = user;
        _storage = storage;
        _blobs = blobs;
    }

    public virtual async Task<PageResultDto<StorageDto>> GetListAsync(PageInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var query = await _storage.GetQueryableAsync();
        var blobs = await _blobs.GetQueryableAsync();
        var total = await AsyncExecuter.LongCountAsync(query, ct);
        var page = query.OrderBy(s => s.Id).Skip(input.GetOffset()).Take(input.PageSize)
            .Select(s => new StorageDto(s.Id, s.Name ?? s.Provider, Alias(s.RootSetting), s.Provider, s.Status, s.IsDefault,
                blobs.Where(b => b.StorageId == s.Id).Sum(b => b.FileSize),
                blobs.LongCount(b => b.StorageId == s.Id)));
        return new PageResultDto<StorageDto>(total, await AsyncExecuter.ToListAsync(page, ct));
    }

    private static string Alias(string setting) => setting.Split(':').ElementAtOrDefault(2) ?? setting.Split(':').Last();

    [UnitOfWork(isTransactional: true)]
    public virtual async Task<StorageDto> CreateAsync(StorageInput input, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var storage = _configuration.Create(_ids.Create(), input.Name, input.Provider, input.Location);
        if (storage.Provider == "S3" || input.AccessKey != null || input.SecretKey != null)
            _configuration.SetCredentials(storage, input.AccessKey, input.SecretKey);
        await _instances.LockConfigurationAsync(ct);
        if (await _storage.AnyAsync(s => s.BoundLocation == storage.BoundLocation || s.RootSetting == storage.RootSetting, ct))
            throw new BusinessException(StorageErrorCodes.Conflict);
        await _storage.InsertAsync(storage, cancellationToken: ct);
        return new StorageDto(storage.Id, storage.Name!, input.Location!, storage.Provider, storage.Status, false, 0, 0);
    }

    private async Task<StorageInstance> RequireAsync(Guid id, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        await _instances.LockConfigurationAsync(ct);
        return await _storage.FindAsync(id, cancellationToken: ct) ?? throw new BusinessException(StorageErrorCodes.Missing);
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task SetDefaultAsync(Guid id, CancellationToken ct)
    {
        var target = await RequireAsync(id, ct);
        var previous = await _storage.FindAsync(s => s.IsDefault, cancellationToken: ct);
        if (previous != null && previous.Id != id)
        {
            previous.SetDefault(false);
            await _storage.UpdateAsync(previous, autoSave: true, cancellationToken: ct);
        }
        target.SetDefault(true);
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task ChangeStatusAsync(Guid id, StorageStatusInput input, CancellationToken ct)
    {
        var storage = await RequireAsync(id, ct);
        var now = _clock.Now;
        var cutoff = now.AddHours(-_retention.IdleHours);
        var busy = input.Status == "ReadOnly" && await _sessions.AnyAsync(s =>
            s.StorageId == id && s.Status != "Completed" && s.Status != "Cancelled" && s.Status != "Expired" &&
            (s.ExpiresAt != null ? s.ExpiresAt > now : s.CreationTime > cutoff), ct);
        if (input.Status == "ReadOnly" && !busy) await _instances.EnsureIdleAsync(id, ct);
        storage.ChangeStatus(input.Status, busy);
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task UpdateAsync(Guid id, StorageInput input, CancellationToken ct)
    {
        var storage = await RequireAsync(id, ct);
        if (input.Location != null && input.Location != Alias(storage.RootSetting) ||
            input.Provider != null && input.Provider != storage.Provider)
            throw new BusinessException(StorageErrorCodes.Conflict);
        if (input.Name != null || input.AccessKey == null && input.SecretKey == null)
            storage.Rename(input.Name);
        if (input.AccessKey != null || input.SecretKey != null)
            _configuration.SetCredentials(storage, input.AccessKey, input.SecretKey);
    }

    [UnitOfWork(isTransactional: true)]
    public virtual async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        var storage = await RequireAsync(id, ct);
        await _instances.EnsureIdleAsync(id, ct);
        if (storage.IsDefault || await _blobs.AnyAsync(b => b.StorageId == id, ct) ||
            await _sessions.AnyAsync(s => s.StorageId == id, ct))
            throw new BusinessException(StorageErrorCodes.Conflict);
        await _storage.DeleteAsync(storage, cancellationToken: ct);
    }

    [UnitOfWork(isTransactional: false)]
    public virtual async Task TestConnectionAsync(Guid id, CancellationToken ct)
    {
        if (!_user.IsAuthenticated) throw new AbpAuthorizationException();
        var storage = await _storage.FindAsync(id, cancellationToken: ct)
            ?? throw new BusinessException(StorageErrorCodes.Missing);
        if (storage.Status != "Enabled") throw new BusinessException(StorageErrorCodes.Conflict);
        await _configuration.TestConnectionAsync(storage, _ids.Create(), ct);
    }
}
