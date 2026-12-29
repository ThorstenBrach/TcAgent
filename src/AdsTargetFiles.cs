// Reads files of a TwinCAT target over ADS (see TargetDumps.cs). Apart from it, because the tests build without the ADS library.
//
// SPDX-License-Identifier: MIT
using System.Buffers.Binary;
using TwinCAT.Ads;

namespace TcAgent;

/// <summary>File services of the TwinCAT system service of a target.</summary>
public sealed class AdsTargetFiles : ITargetFiles, IDisposable
{
    const uint FileOpen = 120, FileClose = 121, FileRead = 122, FileFind = 133;
    const uint PathGeneric = 1, ReadBinary = 0x1 | 0x10;      // open for reading, binary
    const int MaxEntries = 5000;
    int size;                                                 // index in EntrySizes that this target accepts

    readonly AdsClient ads = new() { Timeout = 5000 };
    public AdsTargetFiles(string netId) => ads.Connect(AmsNetId.Parse(netId), 10000);
    public void Dispose() => ads.Dispose();

    public List<TargetFile> Find(string folder)
    {
        var list = new List<TargetFile>();
        var path = TargetDumps.PathBytes(folder + (folder.StartsWith('/') ? "/*" : "\\*"));
        uint handle = PathGeneric;                            // first request: the kind of path, then the handle of the search
        for (int i = 0; i < MaxEntries; i++)
        {
            var buffer = new byte[TargetDumps.EntrySizes[size]];
            var error = ads.TryReadWrite(FileFind, handle, buffer, path, out int n);
            if (error == AdsErrorCode.DeviceInvalidSize && i == 0 && size + 1 < TargetDumps.EntrySizes.Length) { size++; i--; continue; }
            if (error == AdsErrorCode.DeviceNotFound) return i == 0 ? null : list;       // 1804: no (more) entry; ends the search on the target
            if (error != AdsErrorCode.NoError) throw Error("folder " + folder, error);
            handle = BinaryPrimitives.ReadUInt32LittleEndian(buffer);
            path = [];
            if (TargetDumps.Parse(buffer.AsSpan(0, n)) is { } e && e.Name is not ("." or "..")) list.Add(e);
        }
        return list;
    }

    public void Read(string file, Stream to)
    {
        var open = new byte[4];
        Check(ads.TryReadWrite(FileOpen, (PathGeneric << 16) | ReadBinary, open, TargetDumps.PathBytes(file), out _), file);
        uint handle = BinaryPrimitives.ReadUInt32LittleEndian(open);
        try
        {
            var buffer = new byte[256 * 1024];
            while (true)
            {
                Check(ads.TryReadWrite(FileRead, handle, buffer, ReadOnlyMemory<byte>.Empty, out int n), file);
                if (n <= 0) break;
                to.Write(buffer, 0, n);
            }
        }
        finally { ads.TryReadWrite(FileClose, handle, Memory<byte>.Empty, ReadOnlyMemory<byte>.Empty, out _); }
    }

    static void Check(AdsErrorCode error, string file)
    {
        if (error != AdsErrorCode.NoError) throw Error("file " + file, error);
    }

    static TargetFileException Error(string what, AdsErrorCode error) =>
        new($"{what} of the target not readable: {error}", error is AdsErrorCode.ClientSyncTimeOut or AdsErrorCode.TargetMachineNotFound or AdsErrorCode.TargetPortNotFound);
}
