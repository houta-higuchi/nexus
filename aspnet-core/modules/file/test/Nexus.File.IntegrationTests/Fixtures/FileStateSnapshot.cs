using System.Security.Cryptography;
using System.Text;
using Npgsql;

namespace Nexus.File.IntegrationTests.Fixtures;

// 仅用于隔离授权测试，调用方只比较摘要，不依赖 File 表结构、路径或业务字段。
internal static class FileStateSnapshot
{
    public static async Task<string[]> CaptureAsync(string connection, DirectoryInfo root)
    {
        await using var database = new NpgsqlConnection(connection);
        await database.OpenAsync();
        var state = new List<string>();
        foreach (var table in new[] { "StorageInstances", "UploadSessions", "UploadRequests", "UploadParts",
                     "Files", "FileVersions", "FileTasks", "Blobs", "FileOperationLogs" })
        {
            await using var query = new NpgsqlCommand($"SELECT row_to_json(t)::text FROM \"{table}\" t ORDER BY 1", database);
            await using var rows = await query.ExecuteReaderAsync();
            while (await rows.ReadAsync())
                state.Add(Digest(table, rows.GetString(0)));
        }
        foreach (var path in Directory.EnumerateFiles(root.FullName, "*", SearchOption.AllDirectories).Order())
            state.Add(Digest(Path.GetRelativePath(root.FullName, path),
                Convert.ToHexString(SHA256.HashData(await System.IO.File.ReadAllBytesAsync(path)))));
        return state.ToArray();
    }

    private static string Digest(string source, string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source + "\0" + value)));
}
