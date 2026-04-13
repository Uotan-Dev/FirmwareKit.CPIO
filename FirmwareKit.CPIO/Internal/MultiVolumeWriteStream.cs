namespace FirmwareKit.CPIO.Internal;

internal sealed class MultiVolumeWriteStream : Stream
{
    private readonly Func<int, Stream> _openVolume;
    private readonly long _maxVolumeBytes;
    private readonly Action<int>? _onVolumeCompleted;
    private Stream? _current;
    private int _volumeIndex;
    private long _writtenInCurrent;

    public MultiVolumeWriteStream(Func<int, Stream> openVolume, long maxVolumeBytes, Action<int>? onVolumeCompleted = null)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(openVolume);
        if (maxVolumeBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxVolumeBytes));
        }

        _openVolume = openVolume;
        _maxVolumeBytes = maxVolumeBytes;
        _onVolumeCompleted = onVolumeCompleted;
    }

    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Flush()
    {
        _current?.Flush();
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count)
    {
        FirmwareKit.CPIO.Internal.Guard.ThrowIfNull(buffer);
        if (offset < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(offset));
        }

        if (count < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(count));
        }

        if (offset + count > buffer.Length)
        {
            throw new ArgumentException("Offset and count exceed buffer length.");
        }

        var remaining = count;
        var cursor = offset;
        while (remaining > 0)
        {
            EnsureCurrentVolume();
            var available = _maxVolumeBytes - _writtenInCurrent;
            if (available <= 0)
            {
                RotateVolume();
                available = _maxVolumeBytes;
            }

            var toWrite = (int)Math.Min(available, remaining);
            _current!.Write(buffer, cursor, toWrite);
            _writtenInCurrent += toWrite;
            cursor += toWrite;
            remaining -= toWrite;
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            if (_current is not null)
            {
                _current.Dispose();
                _onVolumeCompleted?.Invoke(_volumeIndex);
            }
        }

        base.Dispose(disposing);
    }

    private void RotateVolume()
    {
        EnsureCurrentVolume();
        _current!.Flush();
        _current.Dispose();
        _onVolumeCompleted?.Invoke(_volumeIndex);
        _current = OpenNextVolume();
        _writtenInCurrent = 0;
    }

    private void EnsureCurrentVolume()
    {
        _current ??= OpenNextVolume();
    }

    private Stream OpenNextVolume()
    {
        _volumeIndex++;
        return _openVolume(_volumeIndex);
    }
}
