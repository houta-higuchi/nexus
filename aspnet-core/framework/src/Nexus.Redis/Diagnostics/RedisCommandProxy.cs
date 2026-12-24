using System.Diagnostics;
using System.Reflection;
using StackExchange.Redis;

namespace Nexus.Redis.Diagnostics;

// StackExchange.Redis 的 ProfilingSession 不提供命令结果。在数据库接口边界观察原始任务，
// 保留原有结果和异常、不录制参数，也不改变事务命令入队和执行顺序。
internal class RedisCommandProxy : DispatchProxy
{
    private object target = null!;

    public RedisCommandProxy()
    {
    }

    internal static IConnectionMultiplexer Observe(IConnectionMultiplexer connection) =>
        RedisTelemetry.IsEnabled() ? Wrap(connection) : connection;

    private static T Wrap<T>(T target) where T : class
    {
        var proxy = Create<T, RedisCommandProxy>();
        ((RedisCommandProxy)(object)proxy).target = target;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        var method = targetMethod!;
        object? Call() => method.Invoke(target, BindingFlags.DoNotWrapExceptions, null, args, null);
        if (method.ReturnType == typeof(IDatabase)) return Wrap((IDatabase)Call()!);
        if (target is IConnectionMultiplexer) return Call();
        if (method.ReturnType == typeof(ITransaction)) return Wrap((ITransaction)Call()!);
        if (method.ReturnType == typeof(ITransactionAsync)) return Wrap((ITransactionAsync)Call()!);
        if (method.ReturnType == typeof(IBatch)) return Wrap((IBatch)Call()!);

        var command = method.Name switch
        {
            "StringGet" or "StringGetAsync" => "GET",
            "StringSet" or "StringSetAsync" => "SET",
            "KeyExpire" or "KeyExpireAsync" => "EXPIRE",
            "KeyDelete" or "KeyDeleteAsync" => "DEL",
            "KeyTimeToLive" or "KeyTimeToLiveAsync" => "TTL",
            "SetAdd" or "SetAddAsync" => "SADD",
            "SetMembers" or "SetMembersAsync" => "SMEMBERS",
            "KeyExists" or "KeyExistsAsync" => "EXISTS",
            "Ping" or "PingAsync" => "PING",
            "LockTake" or "LockTakeAsync" => "SET",
            "LockRelease" or "LockReleaseAsync" => "LOCK_RELEASE",
            _ => null
        };
        if (command == null) return Call();

        var start = Stopwatch.GetTimestamp();
        object? response;
        try
        {
            response = Call();
        }
        catch (Exception error)
        {
            RedisTelemetry.Record(command, start, error);
            throw;
        }
        // 命令完成后先记录再交还调用方，避免请求或宿主已经结束时才触发回调。
        // 所有异步命令均已入队，事务和批操作无需等待提交即可继续入队。
        switch (response)
        {
            case Task<bool> task: return CompleteAsync(task, command, start);
            case Task<long> task: return CompleteAsync(task, command, start);
            case Task<RedisValue> task: return CompleteAsync(task, command, start);
            case Task<RedisValue[]> task: return CompleteAsync(task, command, start);
            case Task<TimeSpan> task: return CompleteAsync(task, command, start);
            case Task<TimeSpan?> task: return CompleteAsync(task, command, start);
            default:
                RedisTelemetry.Record(command, start);
                return response;
        }
    }

    private static async Task<T> CompleteAsync<T>(Task<T> task, string command, long start)
    {
        T result;
        try
        {
            result = await task.ConfigureAwait(false);
        }
        catch (Exception error)
        {
            RedisTelemetry.Record(command, start, error);
            throw;
        }
        RedisTelemetry.Record(command, start);
        return result;
    }
}
