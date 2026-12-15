using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Nexus.Iam.EntityFrameworkCore;

namespace Nexus.Iam.IntegrationTests.Support;

internal sealed class IamTestHost : IDisposable, IAsyncDisposable
{
    private static readonly object EnvironmentGate = new();
    private static readonly string[] RequiredTables =
    {
        "iam_users",
        "iam_apps",
        "iam_sessions",
        "iam_authorization_codes",
        "iam_revoked_tokens"
    };

    private readonly ConfigurableFactory _factory;
    private readonly string? _ownedRootDirectory;
    private bool _disposed;

    private IamTestHost(ConfigurableFactory factory, string databasePath, string? ownedRootDirectory)
    {
        _factory = factory;
        DatabasePath = databasePath;
        _ownedRootDirectory = ownedRootDirectory;
    }

    public string DatabasePath { get; }

    public WebApplicationFactory<Program> Factory => _factory;

    public IServiceProvider Services => _factory.Services;

    public static IamTestHost Start(
        IReadOnlyDictionary<string, string?>? settings = null,
        string environmentName = "Development",
        string? databasePath = null)
    {
        string? ownedRootDirectory = null;
        if (databasePath is null)
        {
            databasePath = CreateTemporaryDatabasePath(out ownedRootDirectory);
        }

        var effectiveSettings = new Dictionary<string, string?>(StringComparer.Ordinal);
        if (settings is not null)
        {
            foreach (var pair in settings)
            {
                effectiveSettings[pair.Key] = pair.Value;
            }
        }
        effectiveSettings["Iam:Database:Path"] = databasePath;

        var environmentVariables = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["ASPNETCORE_ENVIRONMENT"] = environmentName
        };
        foreach (var pair in effectiveSettings)
        {
            if (pair.Value is null)
            {
                continue;
            }
            environmentVariables[pair.Key.Replace(":", "__", StringComparison.Ordinal)] = pair.Value;
        }

        var factory = new ConfigurableFactory(environmentName, effectiveSettings);
        lock (EnvironmentGate)
        {
            var previousValues = new Dictionary<string, string?>(StringComparer.Ordinal);
            try
            {
                foreach (var pair in environmentVariables)
                {
                    previousValues[pair.Key] = Environment.GetEnvironmentVariable(pair.Key);
                    Environment.SetEnvironmentVariable(pair.Key, pair.Value);
                }

                // Accessing Server forces the Host to build, validate configuration and run migrations.
                _ = factory.Server;
                return new IamTestHost(factory, databasePath, ownedRootDirectory);
            }
            catch
            {
                try
                {
                    factory.Dispose();
                }
                catch
                {
                    // Best-effort cleanup; the startup exception is the relevant failure.
                }

                if (ownedRootDirectory is not null)
                {
                    TryDeleteDirectory(ownedRootDirectory);
                }

                throw;
            }
            finally
            {
                foreach (var pair in previousValues)
                {
                    Environment.SetEnvironmentVariable(pair.Key, pair.Value);
                }
            }
        }
    }

    public static string CreateTemporaryDatabasePath(out string rootDirectory)
    {
        rootDirectory = Path.Combine(
            Path.GetTempPath(),
            "nexus-iam-integration-tests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(rootDirectory);
        return Path.Combine(rootDirectory, "nexus-iam.db");
    }

    public static async Task WaitForDatabaseAsync(IamTestHost host, TimeSpan? timeout = null)
    {
        var effectiveTimeout = timeout ?? TimeSpan.FromSeconds(20);
        var deadline = DateTime.UtcNow + effectiveTimeout;
        string? lastError = null;

        while (DateTime.UtcNow < deadline)
        {
            try
            {
                var tables = await host.QueryAsync(async db =>
                {
                    var connection = db.Database.GetDbConnection();
                    var shouldClose = connection.State != System.Data.ConnectionState.Open;
                    await db.Database.OpenConnectionAsync();
                    try
                    {
                        using var command = connection.CreateCommand();
                        command.CommandText = "SELECT name FROM sqlite_master WHERE type = 'table'";
                        var names = new List<string>();
                        using var reader = await command.ExecuteReaderAsync();
                        while (await reader.ReadAsync())
                        {
                            names.Add(reader.GetString(0));
                        }
                        return names;
                    }
                    finally
                    {
                        if (shouldClose)
                        {
                            await db.Database.CloseConnectionAsync();
                        }
                    }
                });

                if (RequiredTables.All(tables.Contains))
                {
                    return;
                }

                lastError = "missing tables: " + string.Join(
                    ", ",
                    RequiredTables.Where(table => !tables.Contains(table)));
            }
            catch (Exception ex)
            {
                lastError = ex.Message;
            }

            await Task.Delay(200);
        }

        throw new TimeoutException(
            $"Database was not ready within {effectiveTimeout}: {lastError}");
    }

    public HttpClient CreateClient()
    {
        return _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false
        });
    }

    public async Task<T> QueryAsync<T>(Func<IamDbContext, Task<T>> action)
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<IamDbContext>();
        return await action(dbContext);
    }

    public async Task ExecuteAsync(Func<IamDbContext, Task> action)
    {
        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<IamDbContext>();
        await action(dbContext);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        try
        {
            _factory.Dispose();
        }
        finally
        {
            if (_ownedRootDirectory is not null)
            {
                TryDeleteDirectory(_ownedRootDirectory);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }
        _disposed = true;

        try
        {
            await _factory.DisposeAsync();
        }
        finally
        {
            if (_ownedRootDirectory is not null)
            {
                TryDeleteDirectory(_ownedRootDirectory);
            }
        }
    }

    public static void TryDeleteDirectory(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch
        {
            // Best-effort cleanup of temporary test directories.
        }
    }

    private sealed class ConfigurableFactory : WebApplicationFactory<Program>
    {
        private readonly string _environmentName;
        private readonly IReadOnlyDictionary<string, string?> _settings;

        public ConfigurableFactory(string environmentName, IReadOnlyDictionary<string, string?> settings)
        {
            _environmentName = environmentName;
            _settings = settings;
        }

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(_environmentName);
            builder.ConfigureAppConfiguration((_, configuration) =>
            {
                configuration.AddInMemoryCollection(_settings);
            });
        }
    }
}
