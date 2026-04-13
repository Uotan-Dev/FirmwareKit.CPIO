namespace FirmwareKit.CPIO.Internal;

internal sealed class ConcatenatedReadStream : Stream
{
    private readonly IEnumerator<Stream> _enumerator;
    private readonly Action<int>? _onVolumeChanged;
    private Stream? _current;
    private int _volumeIndex;

    public ConcatenatedReadStream(IEnumerable<Stream> streams, Action<int>? onVolumeChanged = null)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(streams);
        _enumerator = streams.GetEnumerator();
        _onVolumeChanged = onVolumeChanged;
        MoveNextVolume();
    }

    public override bool CanRead => _current?.CanRead ?? false;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(buffer);
        if (_current is null)
        {
            return 0;
        }

        var totalRead = 0;
        while (count > 0)
        {
            var read = _current.Read(buffer, offset, count);
            if (read > 0)
            {
                totalRead += read;
                offset += read;
                count -= read;
                continue;
            }

            if (!MoveNextVolume())
            {
                return totalRead;
            }
        }

        return totalRead;
    }

#if !NETSTANDARD2_0
    public override int Read(Span<byte> buffer)
    {
        if (_current is null)
        {
            return 0;
        }

        var totalRead = 0;
        while (!buffer.IsEmpty)
        {
            var read = _current.Read(buffer);
            if (read > 0)
            {
                totalRead += read;
                buffer = buffer[read..];
                continue;
            }

            if (!MoveNextVolume())
            {
                return totalRead;
            }
        }

        return totalRead;
    }
#endif

    public override void Flush() => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _current?.Dispose();
            _enumerator.Dispose();
        }

        base.Dispose(disposing);
    }

    private bool MoveNextVolume()
    {
        _current?.Dispose();
        _current = null;

        if (!_enumerator.MoveNext())
        {
            return false;
        }

        _current = _enumerator.Current;
        _volumeIndex++;
        _onVolumeChanged?.Invoke(_volumeIndex);
        return true;
    }
}
