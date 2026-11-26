// Tests for merging the private copies of MSIX-packaged clients into the real TcAgent folder (PackageMerge.cs, #17):
// lines of the audit log are added once, files only in the copy are copied, different files are kept both, nothing is
// deleted and merged copies are renamed; inside a package only what has a real counterpart.
//
// SPDX-License-Identifier: MIT
using Xunit;

namespace TcAgent.Tests;

public sealed class PackageMergeTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "tcagent-pkg-" + Guid.NewGuid().ToString("N"));
    string Local => Path.Combine(dir, "Local");
    string Real => Path.Combine(Local, "TcAgent");
    string Copy => PackageIdentity.RedirectedRoot(Local, "SomeClient_abc123");
    static readonly DateTime Now = new(2026, 11, 26, 15, 0, 0);

    public PackageMergeTests() { Directory.CreateDirectory(Real); Directory.CreateDirectory(Copy); }
    public void Dispose() { try { Directory.Delete(dir, true); } catch { } }

    static void Put(string root, string rel, string text)
    {
        var f = Path.Combine(root, rel);
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllText(f, text);
    }

    static string Read(string root, string rel) => File.ReadAllText(Path.Combine(root, rel));

    [Fact]
    public void OutsideMergesAuditCopiesNewFilesAndKeepsBothOnConflicts()
    {
        Put(Real, "audit.jsonl", "{\"a\":1}\n{\"a\":2}\n");
        Put(Copy, "audit.jsonl", "{\"a\":2}\n{\"a\":3}\n");
        Put(Copy, @"lessons\new-lesson.md", "learned");
        Put(Real, "modules.json", "{\"off\":[]}");
        Put(Copy, "modules.json", "{\"off\":[\"hmi\"]}");
        Put(Real, "lessons.md", "same");
        Put(Copy, "lessons.md", "same");
        Put(Copy, "busy.1234.txt", "tc_save");                   // transient: skipped
        Put(Copy, @"logs\tcagent-20261126.log", "x");            // logs: skipped

        var r = PackageMerge.Merge(Real, Copy, "SomeClient_abc123", Now, inside: false);

        Assert.Equal("{\"a\":1}\n{\"a\":2}\n{\"a\":3}" + Environment.NewLine, Read(Real, "audit.jsonl"));
        Assert.Equal("learned", Read(Real, @"lessons\new-lesson.md"));
        Assert.Equal("{\"off\":[]}", Read(Real, "modules.json"));                                  // the real file stays
        Assert.Equal("{\"off\":[\"hmi\"]}", Read(Real, "modules.json.from-SomeClient_abc123"));   // ... next to the package's
        Assert.Equal((1, 1, 1, 1), (r.Copied, r.LinesAppended, r.Same, r.Conflicts));
        // nothing deleted: the copies are renamed, the transient ones untouched
        Assert.True(File.Exists(Path.Combine(Copy, "audit.jsonl.merged-20261126")));
        Assert.True(File.Exists(Path.Combine(Copy, @"lessons\new-lesson.md.merged-20261126")));
        Assert.True(File.Exists(Path.Combine(Copy, "modules.json.merged-20261126")));
        Assert.True(File.Exists(Path.Combine(Copy, "lessons.md.merged-20261126")));
        Assert.False(File.Exists(Path.Combine(Copy, "audit.jsonl")));
        Assert.True(File.Exists(Path.Combine(Copy, "busy.1234.txt")));
        Assert.False(File.Exists(Path.Combine(Real, "busy.1234.txt")));
        Assert.False(File.Exists(Path.Combine(Real, @"logs\tcagent-20261126.log")));
    }

    [Fact]
    public void SecondRunFindsNothingAndANewCopyIsMergedAgain()
    {
        Put(Real, "audit.jsonl", "{\"a\":1}\n");
        Put(Copy, "audit.jsonl", "{\"a\":2}\n");
        PackageMerge.Merge(Real, Copy, "SomeClient_abc123", Now, inside: false);
        Assert.Empty(PackageMerge.Copies(Local));
        // the packaged client wrote a new private audit.jsonl: merged again, the earlier renamed file is not overwritten
        Put(Copy, "audit.jsonl", "{\"a\":2}\n{\"a\":4}\n");
        Assert.Single(PackageMerge.Copies(Local));
        var r = PackageMerge.Merge(Real, Copy, "SomeClient_abc123", Now, inside: false);
        Assert.Equal(1, r.LinesAppended);
        Assert.Equal(3, File.ReadAllLines(Path.Combine(Real, "audit.jsonl")).Length);
        Assert.True(File.Exists(Path.Combine(Copy, "audit.jsonl.merged-20261126-2")));
    }

    [Fact]
    public void InsideOnlyMergesFilesWithARealCounterpart()
    {
        Put(Real, "audit.jsonl", "{\"a\":1}\n");
        Put(Copy, "audit.jsonl", "{\"a\":1}\n{\"a\":9}\n");
        Put(Copy, "only-here.md", "x");                          // a packaged process cannot create it in the real folder
        Put(Real, "settings.json", "{}");
        Put(Copy, "settings.json", "{\"env\":{}}");

        var r = PackageMerge.Merge(Real, Copy, "SomeClient_abc123", Now, inside: true);

        Assert.Equal(2, File.ReadAllLines(Path.Combine(Real, "audit.jsonl")).Length);
        Assert.True(File.Exists(Path.Combine(Copy, "only-here.md")));                  // left where it was
        Assert.False(File.Exists(Path.Combine(Real, "only-here.md")));
        Assert.Equal("{}", Read(Real, "settings.json"));                               // the real one is used now
        Assert.True(File.Exists(Path.Combine(Copy, "settings.json.merged-20261126")));
        Assert.False(File.Exists(Path.Combine(Real, "settings.json.from-SomeClient_abc123")));
        Assert.Equal((0, 1, 0, 1, 1), (r.Copied, r.LinesAppended, r.Same, r.Conflicts, r.Left));
    }

    [Fact]
    public void CopiesListsOnlyPackagesWithSomethingToMerge()
    {
        Put(Copy, "busy.1.txt", "x");
        Assert.Empty(PackageMerge.Copies(Local));
        Put(Copy, "audit.jsonl", "{}\n");
        Assert.Equal("SomeClient_abc123", Assert.Single(PackageMerge.Copies(Local)).Family);
        Assert.Empty(PackageMerge.Copies(Local, "OtherClient_x"));
    }
}
