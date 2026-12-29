using System.Diagnostics;

namespace AgFieldHub.Storage.Maintenance;

/// <summary>
/// Keeps a backup from occupying the disk while the server answers requests (architecture, section 6.4). Without it, the
/// system collects what a backup writes and then writes all of it at once. On the SD card of a Raspberry Pi, a small write of
/// a request then waits up to half a minute.
/// </summary>
/// <param name="considerate">False if there are no requests to answer, as before an update: then the backup is as fast as it can be.</param>
internal class DiskPace(bool considerate)
{
    /// <summary>How much is written before it is brought to the disk.</summary>
    internal const int Portion = 1024 * 1024;

    private static readonly TimeSpan LongestPause = TimeSpan.FromSeconds(2);

    private long _started = Stopwatch.GetTimestamp();
    private long _written;

    /// <summary>
    /// To be called after each write. Brings a full portion to the disk, then leaves the disk to others for as long as the
    /// portion took.
    /// </summary>
    public virtual void AfterWriting(FileStream stream, long bytes)
    {
        _written += bytes;
        if (!considerate || _written < Portion)
        {
            return;
        }

        stream.Flush(flushToDisk: true);
        var taken = Stopwatch.GetElapsedTime(_started);
        Thread.Sleep(taken < LongestPause ? taken : LongestPause);
        _written = 0;
        _started = Stopwatch.GetTimestamp();
    }
}

/// <summary>Writes to a file at the given pace.</summary>
internal sealed class PacedStream(FileStream file, DiskPace pace) : Stream
{
    public override bool CanRead => false;

    public override bool CanSeek => file.CanSeek;

    public override bool CanWrite => true;

    public override long Length => file.Length;

    public override long Position
    {
        get => file.Position;
        set => file.Position = value;
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        file.Write(buffer);
        pace.AfterWriting(file, buffer.Length);
    }

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken) =>
        WriteAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
    {
        await file.WriteAsync(buffer, cancellationToken);
        pace.AfterWriting(file, buffer.Length);
    }

    public override void Flush() => file.Flush();

    public override Task FlushAsync(CancellationToken cancellationToken) => file.FlushAsync(cancellationToken);

    public override long Seek(long offset, SeekOrigin origin) => file.Seek(offset, origin);

    public override void SetLength(long value) => file.SetLength(value);

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
}
