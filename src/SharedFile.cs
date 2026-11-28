// Appending lines to files that several TcAgent processes write at the same time (audit log, daily log, feedback):
// File.AppendAllText opens the file without write sharing - a second process then gets "file in use" and the line was lost.
// Here: append with a few retries. Writers hold the file exclusively for the moment of their write (readers may keep it
// open): two handles that both may write each keep their own end-of-file position, so a line written through one was
// overwritten by the next line of the other (lost audit entries). A second writer now gets "in use" and retries.
//
// SPDX-License-Identifier: MIT
using System.Text;

namespace TcAgent;

public static class SharedFile
{
    static readonly UTF8Encoding Utf8 = new(false);

    /// <summary>Appends text (one or more complete lines) - retries for about a second if another process holds the file.</summary>
    public static void Append(string path, string text, int attempts = 25)
    {
        var bytes = Utf8.GetBytes(text);
        for (int i = 1; ; i++)
        {
            try
            {
                // FileShare.Read: no second writer at the same time (its own end position would overwrite this line)
                using var f = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read | FileShare.Delete);
                f.Write(bytes, 0, bytes.Length);
                return;
            }
            catch (IOException) when (i < attempts) { Thread.Sleep(Math.Min(10 * i, 100) + Random.Shared.Next(10)); }
            catch (UnauthorizedAccessException) when (i < attempts) { Thread.Sleep(Math.Min(10 * i, 100) + Random.Shared.Next(10)); }
        }
    }

    /// <summary>Reads all lines while other processes may still be appending.</summary>
    public static List<string> ReadLines(string path)
    {
        var list = new List<string>();
        using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        using var r = new StreamReader(f, Utf8, true);
        string l;
        while ((l = r.ReadLine()) != null) list.Add(l);
        return list;
    }
}
