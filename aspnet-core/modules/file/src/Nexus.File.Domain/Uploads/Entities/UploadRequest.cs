using Volo.Abp.Domain.Entities;

namespace Nexus.File.Uploads;

// 主键即 uploadId，成功映射可独立于上传会话保留。
public class UploadRequest : Entity<Guid>
{
    private string _key = null!;
    private string _snapshot = null!;
    private string? _result;
    private DateTime? _expiresAt;

    private UploadRequest()
    {
    }

    public UploadRequest(Guid uploadId, string key, string snapshot) : base(uploadId)
    {
        _key = key;
        _snapshot = snapshot;
    }

    public string Key
    {
        get { return _key; }
        private set { _key = value; }
    }

    public string Snapshot
    {
        get { return _snapshot; }
        private set { _snapshot = value; }
    }

    public string? Result
    {
        get { return _result; }
        private set { _result = value; }
    }

    public DateTime? ExpiresAt
    {
        get { return _expiresAt; }
        private set { _expiresAt = value; }
    }

    public void RecordResult(UploadSession session, DateTime now, UploadRetention policy)
    {
        if (session.Id != Id || session.Result == null || _result != null)
            throw new InvalidOperationException();
        _result = session.Result;
        _expiresAt = now.AddDays(policy.ResultDays);
    }

    public string? ResultAt(DateTime now) => now < _expiresAt ? _result : null;
}
