using TcAgent;
using Xunit;

public class DiagNotesTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "tcagent-notes-" + Guid.NewGuid().ToString("N"));
    static readonly DateTime Now = new(2026, 12, 27, 19, 30, 0);
    public void Dispose() { if (Directory.Exists(dir)) Directory.Delete(dir, true); }

    [Fact]
    public void AnAnswerIsKeptInTheFolderOfItsCategoryAndIsNotCheckedYet()
    {
        var f = DiagNotes.Save(dir, "Erklärungen", "Warum der Spanner wartet", "Warum?\nchecked: 2026-01-01 10:00", "Text\n---\nmore", Now);
        Assert.Equal(Path.Combine(dir, "Erklärungen", "warum-der-spanner-wartet.md"), f);
        Assert.True(DiagNotes.IsNote(f));
        Assert.True(DiagDocs.ForPeople(f));
        var n = DiagNotes.Read(f);
        Assert.Equal("Text\n---\nmore", n.Text);
        Assert.Null(n.Checked);                       // a line break in the question makes no line of the head
        Assert.Equal(Now, n.Created);
        DiagNotes.Change(f, "Spanner", true, Now);
        n = DiagNotes.Read(f);
        Assert.Equal(("Spanner", Now, "Text\n---\nmore"), (n.Title, n.Checked, n.Text));
        Assert.EndsWith("warum-der-spanner-wartet-2.md", DiagNotes.Save(dir, "Erklärungen", "Warum der Spanner wartet", null, "x", Now));
    }

    [Fact]
    public void AnotherMarkdownFileIsNoDocumentForPeople()
    {
        Directory.CreateDirectory(dir);
        var f = Path.Combine(dir, "skill.md");
        File.WriteAllText(f, "---\nname: skill\n---\ntext");
        Assert.False(DiagDocs.ForPeople(f));
    }

    [Theory]
    [InlineData("Schaltpläne", "Schaltpläne")]
    [InlineData(" Station 10 \\ Pläne", "Station 10/Pläne")]
    [InlineData("..", null)]
    [InlineData("a/../b", null)]
    [InlineData("C:/x", null)]
    [InlineData("/x", null)]
    [InlineData("con", null)]
    [InlineData("nul.txt", null)]
    [InlineData("a.", null)]
    [InlineData("a/b/c/d", null)]
    [InlineData("", null)]
    public void ACategoryIsAFolderAndNeverLeavesThePlace(string name, string folder)
    {
        if (folder == null) Assert.Throws<ArgumentException>(() => DiagNotes.Category(name));
        else Assert.Equal(folder, DiagNotes.Category(name));
    }

    [Fact]
    public void TheCategoryIsTheNameOfTheFolder()
    {
        var root = Path.Combine(dir, "Doku");
        Assert.Equal("Pläne/Station 10", DiagNotes.CategoryOf(Path.Combine(root, "Pläne", "Station 10", "a.pdf"), root, false));
        Assert.Equal("Doku", DiagNotes.CategoryOf(Path.Combine(root, "a.pdf"), root, false));
        Assert.Equal("", DiagNotes.CategoryOf(Path.Combine(root, "a.pdf"), root, true));
        var f = DiagNotes.Save(root, "A", "x", null, "t", Now);
        var g = DiagNotes.Move(f, root, "B/C");
        Assert.False(File.Exists(f));
        Assert.Equal("B/C", DiagNotes.CategoryOf(g, root, true));
    }

    [Fact]
    public void ThePlaceComesFromTheSetting()
    {
        var sln = Path.Combine(dir, "Line 1");
        Assert.Equal(Path.Combine(dir, "web-advisor", "documents", "line-1"), DiagNotes.Folder("", sln, dir));
        Assert.Equal(Path.Combine(sln, ".tcagent", "knowledge"), DiagNotes.Folder("Project", sln, dir));
        Assert.Equal(dir, DiagNotes.Folder(dir, sln, dir));
        Assert.Throws<ArgumentException>(() => DiagNotes.Folder("documents", sln, dir));
    }
}
