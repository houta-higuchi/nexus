using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Nexus.Iam.Configuration;
using Nexus.Iam.Entities;
using Nexus.Iam.Repositories;
using Nexus.Iam.Security;
using Volo.Abp.Uow;

namespace Nexus.Iam.Seed;

/// <summary>
/// Idempotent IAM seed initialization. Existing users and applications are never
/// overwritten, and secrets (passwords, hashes) are never written to logs.
/// </summary>
public class IamDataSeeder : IIamDataSeeder
{
    private readonly IIamUserRepository _userRepository;
    private readonly IIamAppRepository _appRepository;
    private readonly IUnitOfWorkManager _unitOfWorkManager;
    private readonly IOptions<IamOptions> _options;
    private readonly ILogger<IamDataSeeder> _logger;
    private readonly PasswordHasher _passwordHasher = new();

    public IamDataSeeder(
        IIamUserRepository userRepository,
        IIamAppRepository appRepository,
        IUnitOfWorkManager unitOfWorkManager,
        IOptions<IamOptions> options,
        ILogger<IamDataSeeder> logger)
    {
        _userRepository = userRepository;
        _appRepository = appRepository;
        _unitOfWorkManager = unitOfWorkManager;
        _options = options;
        _logger = logger;
    }

    public async Task SeedAsync(CancellationToken cancellationToken = default)
    {
        var seedOptions = _options.Value.Seed ?? new SeedOptions();

        using var uow = _unitOfWorkManager.Begin(requiresNew: true, isTransactional: true);
        await SeedInitialUserAsync(seedOptions.InitialUser, cancellationToken);
        await SeedDefaultAppsAsync(seedOptions.DefaultApps, cancellationToken);
        await uow.CompleteAsync(cancellationToken);
    }

    private async Task SeedInitialUserAsync(
        InitialUserOptions? initialUser,
        CancellationToken cancellationToken)
    {
        if (initialUser is null)
        {
            _logger.LogWarning(
                "Initial user seeding skipped: Iam:Seed:InitialUser is not configured.");
            return;
        }

        if (string.IsNullOrWhiteSpace(initialUser.Username)
            || string.IsNullOrWhiteSpace(initialUser.Password))
        {
            _logger.LogWarning(
                "Initial user seeding skipped: Iam:Seed:InitialUser requires both Username and Password.");
            return;
        }

        var username = initialUser.Username.Trim();
        if (await _userRepository.UsernameExistsAsync(username, cancellationToken))
        {
            _logger.LogInformation(
                "Initial user seeding skipped: user '{Username}' already exists.",
                username);
            return;
        }

        var displayName = string.IsNullOrWhiteSpace(initialUser.DisplayName)
            ? username
            : initialUser.DisplayName;
        var passwordHash = _passwordHasher.Hash(initialUser.Password);
        var user = new IamUser(
            Guid.NewGuid(),
            username,
            displayName,
            passwordHash,
            initialUser.Enabled);

        await _userRepository.InsertAsync(user, autoSave: true, cancellationToken);
        _logger.LogInformation("Initial user '{Username}' created by seed.", username);
    }

    private async Task SeedDefaultAppsAsync(
        List<DefaultAppOptions>? defaultApps,
        CancellationToken cancellationToken)
    {
        if (defaultApps is null || defaultApps.Count == 0)
        {
            return;
        }

        var seenCodes = new HashSet<string>(StringComparer.Ordinal);
        foreach (var appOptions in defaultApps)
        {
            if (appOptions is null
                || string.IsNullOrWhiteSpace(appOptions.Code)
                || string.IsNullOrWhiteSpace(appOptions.Name)
                || string.IsNullOrWhiteSpace(appOptions.Url))
            {
                _logger.LogWarning(
                    "Default app seeding skipped: entry requires Code, Name and Url.");
                continue;
            }

            var code = appOptions.Code.Trim();
            if (!seenCodes.Add(code))
            {
                continue;
            }

            if (await _appRepository.CodeExistsAsync(code, cancellationToken))
            {
                _logger.LogInformation(
                    "Default app seeding skipped: app with code '{Code}' already exists.",
                    code);
                continue;
            }

            var app = new IamApp(
                Guid.NewGuid(),
                appOptions.Name,
                code,
                appOptions.Url,
                appOptions.Description);
            await _appRepository.InsertAsync(app, autoSave: true, cancellationToken);
            _logger.LogInformation("Default app with code '{Code}' created by seed.", code);
        }
    }
}
