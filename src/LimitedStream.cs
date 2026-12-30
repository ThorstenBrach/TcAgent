// Streams with an upper limit, for content that comes from another device or from an archive: a file that never ends or that
// unpacks to gigabytes stops with a clear error instead of filling the disk or the memory. Pure logic, linked by the unit tests.
//
// SPDX-License-Identifier: MIT
namespace TcAgent;

/// <summary>Write-only: passes everything on to another stream until max bytes were written.</summary>
public sealed class LimitedWriteStream(Stream to, long max, string what) : Stream
{
    long written;
    public override void Write(byte[] buffer, int offset, int count)
    {
        if ((written += count) > max) throw new IOException($"{what} is larger than expected (more than {max / 1024 / 1024} MB) - stopped");
        to.Write(buffer, offset, count);
    }
    public override void Flush() => to.Flush();
    public override bool CanRead => false;
    public override bool CanSeek => false;
    public override bool CanWrite => true;
    public override long Length => written;
    public override long Position { get => written; set => throw new NotSupportedException(); }
    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}

public static class ZipLimits
{
    /// <summary>The entry as text, at most max bytes - counted while unpacking, the size in the archive can be wrong.</summary>
    public static string ReadText(System.IO.Compression.ZipArchiveEntry entry, long max)
    {
        using var ms = new MemoryStream();
        using (var s = entry.Open()) s.CopyTo(new LimitedWriteStream(ms, max, entry.FullName));
        ms.Position = 0;
        using var r = new StreamReader(ms);
        return r.ReadToEnd();
    }
}
