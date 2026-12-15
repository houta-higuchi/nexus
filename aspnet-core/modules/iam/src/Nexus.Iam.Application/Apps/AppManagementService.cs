using Nexus.Iam.Entities;
using Nexus.Iam.Repositories;
using Nexus.Iam.Security;
using Volo.Abp.Uow;

namespace Nexus.Iam.Apps;

/// <summary>
/// Implements application registry management with field-level validation,
/// transactional writes and unique code enforcement. Only the iam_apps table
/// is read or written; login and authorization configuration are never touched.
/// </summary>
public class AppManagementService : IAppManagementService
{
    private readonly IIamAppRepository _appRepository;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public AppManagementService(
        IIamAppRepository appRepository,
        IUnitOfWorkManager unitOfWorkManager)
    {
        _appRepository = appRepository;
        _unitOfWorkManager = unitOfWorkManager;
    }

    public async Task<AppListOutcome> GetListAsync(
        int? page,
        int? pageSize,
        string? keyword,
        CancellationToken cancellationToken = default)
    {
        var errors = ValidateList(page, pageSize, keyword);
        if (errors.Count > 0)
        {
            return AppListOutcome.ValidationFailed(errors);
        }

        var effectivePage = page ?? InputValidators.DefaultPage;
        var effectivePageSize = pageSize ?? InputValidators.DefaultPageSize;

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var queryable = await _appRepository.GetQueryableAsync();
        if (!string.IsNullOrEmpty(keyword))
        {
            var loweredKeyword = keyword.ToLowerInvariant();
            queryable = queryable.Where(
                app => app.Name.ToLower().Contains(loweredKeyword)
                    || app.Code.ToLower().Contains(loweredKeyword));
        }

        var total = await _appRepository.AsyncExecuter.CountAsync(
            queryable,
            cancellationToken);
        var orderedQueryable = queryable
            .OrderByDescending(app => app.CreatedAt)
            .ThenBy(app => app.Id)
            .Skip((effectivePage - 1) * effectivePageSize)
            .Take(effectivePageSize);
        var apps = await _appRepository.AsyncExecuter.ToListAsync(
            orderedQueryable,
            cancellationToken);

        await uow.CompleteAsync(cancellationToken);

        return AppListOutcome.Success(new AppListResult
        {
            Items = apps.Select(MapToDto).ToList(),
            Total = total,
            Page = effectivePage,
            PageSize = effectivePageSize
        });
    }

    public async Task<AppOutcome> GetAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: false);

        var app = await _appRepository.FindAsync(
            id,
            includeDetails: false,
            cancellationToken);
        await uow.CompleteAsync(cancellationToken);

        return app is null
            ? AppOutcome.NotFound()
            : AppOutcome.Success(MapToDto(app));
    }

    public async Task<AppOutcome> CreateAsync(
        CreateAppRequest? request,
        CancellationToken cancellationToken = default)
    {
        var errors = ValidateRequest(request);
        if (errors.Count > 0)
        {
            return AppOutcome.ValidationFailed(errors);
        }

        var name = request!.Name!;
        var code = request.Code!;
        var url = request.Url!;
        var description = request.Description;

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);

        if (await _appRepository.CodeExistsAsync(code, cancellationToken))
        {
            await uow.CompleteAsync(cancellationToken);
            return AppOutcome.Conflict("应用编码已存在。");
        }

        var now = DateTime.UtcNow;
        var app = new IamApp(
            Guid.NewGuid(),
            name,
            code,
            url,
            description,
            createdAt: now,
            updatedAt: now);

        await _appRepository.InsertAsync(app, autoSave: false, cancellationToken);

        try
        {
            await uow.CompleteAsync(cancellationToken);
        }
        catch (Exception exception) when (IsUniqueConstraintViolation(exception))
        {
            return AppOutcome.Conflict("应用编码已存在。");
        }

        return AppOutcome.Success(MapToDto(app));
    }

    public async Task<AppOutcome> UpdateAsync(
        Guid id,
        UpdateAppRequest? request,
        CancellationToken cancellationToken = default)
    {
        var errors = ValidateRequest(request);
        if (errors.Count > 0)
        {
            return AppOutcome.ValidationFailed(errors);
        }

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);

        var app = await _appRepository.FindAsync(
            id,
            includeDetails: false,
            cancellationToken);
        if (app is null)
        {
            await uow.CompleteAsync(cancellationToken);
            return AppOutcome.NotFound();
        }

        var code = request!.Code!;
        var codeChanged = !string.Equals(app.Code, code, StringComparison.Ordinal);
        if (codeChanged && await _appRepository.CodeExistsAsync(code, cancellationToken))
        {
            await uow.CompleteAsync(cancellationToken);
            return AppOutcome.Conflict("应用编码已存在。");
        }

        app.Update(request.Name!, request.Url!, request.Description);
        if (codeChanged)
        {
            app.Code = code;
        }

        await _appRepository.UpdateAsync(app, autoSave: false, cancellationToken);

        try
        {
            await uow.CompleteAsync(cancellationToken);
        }
        catch (Exception exception) when (IsUniqueConstraintViolation(exception))
        {
            return AppOutcome.Conflict("应用编码已存在。");
        }

        return AppOutcome.Success(MapToDto(app));
    }

    public async Task<AppOutcome> DeleteAsync(
        Guid id,
        CancellationToken cancellationToken = default)
    {
        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);

        var app = await _appRepository.FindAsync(
            id,
            includeDetails: false,
            cancellationToken);
        if (app is null)
        {
            await uow.CompleteAsync(cancellationToken);
            return AppOutcome.NotFound();
        }

        await _appRepository.DeleteAsync(app, autoSave: false, cancellationToken);
        await uow.CompleteAsync(cancellationToken);

        return AppOutcome.Success();
    }

    private static Dictionary<string, string[]> ValidateRequest(
        CreateAppRequest? request)
    {
        return ValidateFields(
            request?.Name,
            request?.Code,
            request?.Url,
            request?.Description);
    }

    private static Dictionary<string, string[]> ValidateRequest(
        UpdateAppRequest? request)
    {
        return ValidateFields(
            request?.Name,
            request?.Code,
            request?.Url,
            request?.Description);
    }

    private static Dictionary<string, string[]> ValidateFields(
        string? name,
        string? code,
        string? url,
        string? description)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        AddFieldErrors(errors, "name", InputValidators.ValidateAppName(name));
        AddFieldErrors(errors, "code", InputValidators.ValidateAppCode(code));
        AddFieldErrors(errors, "url", InputValidators.ValidateAppUrl(url));
        AddFieldErrors(
            errors,
            "description",
            InputValidators.ValidateAppDescription(description));
        return errors;
    }

    private static Dictionary<string, string[]> ValidateList(
        int? page,
        int? pageSize,
        string? keyword)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);

        if (page is not null && page < 1)
        {
            errors["page"] = new[] { "page 须大于等于 1。" };
        }

        if (pageSize is not null
            && (pageSize < 1 || pageSize > InputValidators.MaxPageSize))
        {
            errors["pageSize"] = new[] { "pageSize 须在 1～100 之间。" };
        }

        AddFieldErrors(errors, "keyword", InputValidators.ValidateKeyword(keyword));
        return errors;
    }

    private static void AddFieldErrors(
        Dictionary<string, string[]> errors,
        string field,
        ValidationResult validation)
    {
        if (validation.IsValid)
        {
            return;
        }

        errors[field] = validation.Errors
            .Select(error => string.IsNullOrWhiteSpace(error.Message)
                ? "参数非法。"
                : error.Message)
            .ToArray();
    }

    private static AppDto MapToDto(IamApp app)
    {
        return new AppDto
        {
            Id = app.Id,
            Name = app.Name,
            Code = app.Code,
            Url = app.Url,
            Description = app.Description,
            CreatedAt = app.CreatedAt,
            UpdatedAt = app.UpdatedAt
        };
    }

    private static bool IsUniqueConstraintViolation(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            var typeName = current.GetType().Name;
            if ((string.Equals(typeName, "DbUpdateException", StringComparison.Ordinal)
                    || string.Equals(typeName, "SqliteException", StringComparison.Ordinal))
                && current.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
