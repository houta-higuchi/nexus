using StackExchange.Redis;

namespace Nexus.Redis.Options;

public sealed class RedisOptions
{
    private string? _connectionString;

    public RedisOptions()
    {
    }

    public string? ConnectionString
    {
        get { return _connectionString; }
        set { _connectionString = value; }
    }

    internal bool IsValid()
    {
        if (string.IsNullOrWhiteSpace(ConnectionString)) return false;
        try
        {
            var settings = ConfigurationOptions.Parse(ConnectionString);
            return settings.EndPoints.Count > 0 && settings.ConnectTimeout > 0 && settings.ConnectRetry >= 0 &&
                settings.SyncTimeout > 0 && settings.AsyncTimeout > 0 && settings.DefaultDatabase is not < 0;
        }
        catch (Exception error) when (error is ArgumentException or FormatException or OverflowException)
        {
            return false;
        }
    }
}
