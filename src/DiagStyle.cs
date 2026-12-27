// The look of its own of the web Advisor (TcAgent-internal#649): one CSS file the person names (TCAGENT_WEB_CSS), loaded after the
// built-in style, so it holds only what is different and an update of TcAgent keeps it. The page asks for the stamp of the file
// and loads it again when it changed: save in the editor, see it in the browser.
//
// Linked into the unit tests.
//
// SPDX-License-Identifier: MIT
using System.Text;
using System.Text.RegularExpressions;

namespace TcAgent;

public sealed class DiagStyle
{
    public const int MaxBytes = 512 * 1024;
    readonly string file;

    /// <summary>null = the built-in look.</summary>
    public static DiagStyle For(string setting)
    {
        var f = Environment.ExpandEnvironmentVariables((setting ?? "").Trim().Trim('"'));
        return f.Length == 0 ? null : new DiagStyle(f);
    }

    DiagStyle(string file) => this.file = file;

    public string Name => Path.GetFileName(file);

    /// <summary>What the page asks for every second: another stamp = another look. With an error the page keeps the last one.</summary>
    public (string Stamp, string Error) Look()
    {
        // the page can read this file, so the setting must not be able to hand out any other one by mistake
        if (!file.EndsWith(".css", StringComparison.OrdinalIgnoreCase)) return (null, "not a .css file: " + Name);
        try
        {
            var i = new FileInfo(file);
            if (!i.Exists) return (null, "not found: " + Name);
            if (i.Length > MaxBytes) return (null, $"larger than {MaxBytes / 1024} KB: " + Name);
            return ($"{i.LastWriteTimeUtc.Ticks:x}-{i.Length:x}", null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return (null, ex.Message); }
    }

    /// <summary>The text, or null when it cannot be read now (an editor may be writing it).</summary>
    public string Read()
    {
        if (Look().Error != null) return null;
        try { using var r = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete), Encoding.UTF8); return r.ReadToEnd(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>A file to start with: the variables of the built-in style, light and dark, one per line.</summary>
    public static string Starter(string builtIn)
    {
        var sb = new StringBuilder("""
            /* The look of the TcAgent web Advisor. This file is loaded after the built-in style: change what you want to look different
               and delete the rest, then the rest follows the updates of TcAgent. Save the file and an open page shows it within a second.

               --bg page  --card areas  --sub, --soft, --line shades and borders  --ink, --mut text  --head, --headink header
               --acc, --on buttons and their text  --brand mark of the open tab  --r corners  --font font
               --ok --warn --bad --info states (the ...T ones: their light backgrounds)  --s1 to --s8 lines of the charts

               Any other CSS works too. Pictures only inside the file, nothing is loaded from outside:
               .logo img{content:url("data:image/png;base64,...")} */

            """.Replace("\r", ""));
        foreach (Match m in Regex.Matches(builtIn, @"^(:root[^{]*)\{([^}]*)\}", RegexOptions.Multiline))
        {
            sb.Append('\n').Append(m.Groups[1].Value).Append(" {\n");
            foreach (var d in m.Groups[2].Value.Split(';')) if (d.Trim().Length > 0) { var at = d.IndexOf(':'); sb.Append("  ").Append(d[..at].Trim()).Append(": ").Append(d[(at + 1)..].Trim()).Append(";\n"); }
            sb.Append("}\n");
        }
        return sb.ToString();
    }

    /// <summary>Writes the starter; a file that is there stays as it is.</summary>
    public static void WriteStarter(string path, string builtIn)
    {
        if (!path.EndsWith(".css", StringComparison.OrdinalIgnoreCase)) throw new ArgumentException("not a .css file: " + path);
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        using var w = new StreamWriter(new FileStream(path, FileMode.CreateNew, FileAccess.Write), new UTF8Encoding(false));
        w.Write(Starter(builtIn));
    }
}
