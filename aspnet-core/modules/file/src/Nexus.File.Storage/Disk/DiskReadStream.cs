using Microsoft.Win32.SafeHandles;

namespace Nexus.File.Storage.Disk;

// 直接从请求偏移量读取。即使调用方一直读到 EOF，也不会读取区间以外的字节。
internal sealed class DiskReadStream : Stream
{
    private readonly SafeFileHandle _handle;
    private readonly long _offset;
    private readonly long _length;
    private long _position;

    public DiskReadStream(string path, long offset, long count)
    {
        _offset = offset;
        _length = count;
        _handle = System.IO.File.OpenHandle(path, FileMode.Open, FileAccess.Read, FileShare.Read, FileOptions.Asynchronous);
        try
        {
            if (offset < 0 || count < 0 || RandomAccess.GetLength(_handle) - offset < count)
                throw new EndOfStreamException();
        }
        catch
        {
            _handle.Dispose();
            throw;
        }
    }

    public override bool CanRead
    {
        get { return !_handle.IsClosed; }
    }

    public override bool CanSeek
    {
        get { return false; }
    }

    public override bool CanWrite
    {
        get { return false; }
    }

    public override long Length
    {
        get { return _length; }
    }

    public override long Position
    {
        get { return _position; }
        set { throw new NotSupportedException(); }
    }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
        var size = (int)Math.Min(buffer.Length, _length - _position);
        if (size == 0) return 0;
        var read = await RandomAccess.ReadAsync(_handle, buffer[..size], _offset + _position, cancellationToken);
        if (read == 0) throw new EndOfStreamException();
        _position += read;
        return read;
    }

    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override int Read(byte[] buffer, int offset, int count)
    {
        var size = (int)Math.Min(count, _length - _position);
        if (size == 0) return 0;
        var read = RandomAccess.Read(_handle, buffer.AsSpan(offset, size), _offset + _position);
        if (read == 0) throw new EndOfStreamException();
        _position += read;
        return read;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _handle.Dispose();
        base.Dispose(disposing);
    }

    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
