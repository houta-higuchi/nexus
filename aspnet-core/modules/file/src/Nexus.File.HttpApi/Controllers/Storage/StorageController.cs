using Microsoft.AspNetCore.Mvc;
using Nexus.Application.Contracts.Pagination;
using Nexus.File.Storage;
using Volo.Abp;
using Volo.Abp.Auditing;

namespace Nexus.File.HttpApi.Storage;

[Route("api/file/storages")]
[TypeFilter<FileSessionFilter>]
[DisableAuditing]
[RemoteService]
[ApiController]
public class StorageController : ControllerBase, IStorageAppService
{
    private readonly IStorageAppService _storage;

    public StorageController(IStorageAppService storage)
    {
        _storage = storage;
    }

    [HttpGet]
    public Task<PageResultDto<StorageDto>> GetListAsync([FromQuery] PageInput input, CancellationToken ct) =>
        _storage.GetListAsync(input, ct);

    [HttpPost]
    public Task<StorageDto> CreateAsync([FromBody] CreateStorageInput input, CancellationToken ct) =>
        _storage.CreateAsync(input, ct);

    [HttpPost("{id:guid}/default")]
    public async Task SetDefaultAsync(Guid id, CancellationToken ct)
    {
        await _storage.SetDefaultAsync(id, ct);
        Response.StatusCode = 204;
    }

    [HttpPut("{id:guid}/status")]
    public async Task ChangeStatusAsync(Guid id, [FromBody] StorageStatusInput input, CancellationToken ct)
    {
        await _storage.ChangeStatusAsync(id, input, ct);
        Response.StatusCode = 204;
    }

    [HttpPut("{id:guid}")]
    public async Task UpdateAsync(Guid id, [FromBody] UpdateStorageInput input, CancellationToken ct)
    {
        await _storage.UpdateAsync(id, input, ct);
        Response.StatusCode = 204;
    }

    [HttpDelete("{id:guid}")]
    public async Task DeleteAsync(Guid id, CancellationToken ct)
    {
        await _storage.DeleteAsync(id, ct);
        Response.StatusCode = 204;
    }

    [HttpPost("{id:guid}/test")]
    [Volo.Abp.Uow.UnitOfWork(isTransactional: false)]
    public async Task TestConnectionAsync(Guid id, CancellationToken ct)
    {
        await _storage.TestConnectionAsync(id, ct);
        Response.StatusCode = 204;
    }
}
