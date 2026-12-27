// SPDX-License-Identifier: MIT
using Xunit;

namespace TcAgent.Tests;

[Collection("diagnosis role")]
public class DiagDocsTests
{
    const string Plan = "/docs/Eplan [M1].pdf", Manual = "/docs/Manual.md";
    const string PlanText = "--- Page 1 ---\nCover sheet fuse overview\n--- Page 2 ---\nfuse -17F3 belt drive 10 A\n--- Page 3 ---\nfuse -17F4 lighting\n";

    static List<DiagDocs.Hit> Search(string q) => DiagDocs.Search(new[] { (Plan, PlanText), (Manual, "How to start the belt.") }, q);

    [Fact]
    public void ThePageWithAllWordsComesFirst()
    {
        var h = Search("fuse belt")[0];
        Assert.Equal((Plan, 2), (h.Path, h.Page));
        Assert.Equal(3, Search("-17F4")[0].Page);           // a device tag is one word
        Assert.Equal(0, Search("start")[0].Page);           // a document without pages
        Assert.Empty(Search("pump"));
        Assert.Throws<ArgumentException>(() => Search("- ?"));
    }

    [Fact]
    public void ReadsFromAPageOn()
    {
        Assert.StartsWith("--- Page 2 ---\nfuse -17F3", DiagDocs.From(PlanText, 2));
        Assert.DoesNotContain("Cover", DiagDocs.From(PlanText, 2));
        Assert.Contains("later page", DiagDocs.From(PlanText, 1, 20));
        Assert.Throws<ArgumentException>(() => DiagDocs.From(PlanText, 9));
    }

    [Theory]
    [InlineData("0123456789abcdef:17", true)]
    [InlineData("[[doc:0123456789abcdef:17]]", true)]
    [InlineData("0123456789abcdef", true)]
    [InlineData(@"C:\Windows\win.ini", false)]
    [InlineData(@"\\host\share\x.pdf", false)]
    [InlineData("https://example.com/x.pdf", false)]
    [InlineData("../x.pdf", false)]
    [InlineData(null, false)]
    public void TheAgentNamesNoPathAndNoAddress(string s, bool ok)
    {
        if (ok) Assert.Equal("0123456789abcdef", DiagDocs.ParseRef(s).Id);
        else Assert.Throws<ArgumentException>(() => DiagDocs.ParseRef(s));
    }

    [Fact]
    public void TheMarkGetsTheRealNameAndAnUnknownOneDisappears()
    {
        var id = DiagDocs.IdOf(Plan);
        string Name(string i) => i == id ? "Eplan [M1].pdf" : null;
        Assert.Equal($"Fuse 17F3 [[doc:{id}:2:Eplan (M1).pdf]].", DiagDocs.WithNames($"Fuse 17F3 [[doc:{id}:2:Click here]].", Name));
        Assert.Equal("x ", DiagDocs.WithNames("x [[doc:0123456789abcdef:2]]", Name));
        Assert.DoesNotContain("docs", DiagDocs.ToolText(Search("fuse"), "fuse", null).Split('\n')[1]);      // the name, not the folder
    }

    [Theory]
    [InlineData("a.pdf", "application/pdf", false)]
    [InlineData("a.html", "text/plain", false)]         // never as a page of ours
    [InlineData("a.xml", "text/plain", false)]
    [InlineData("a.svg", "text/plain", false)]
    public void NothingRunsInOurPage(string file, string type, bool download) => Assert.Equal((type, download), DiagDocs.ContentOf(file));

    [Fact]
    public void TheToolIsThereOnlyWhenAllowed()
    {
        Assert.False(DiagnosisRole.Lists("tc_docs"));
        Environment.SetEnvironmentVariable(DiagnosisRole.DocsEnvName, "1");
        try
        {
            Assert.True(DiagnosisRole.Lists("tc_docs"));
            Assert.False(DiagnosisRole.Lists("tc_docs_add"));
        }
        finally { Environment.SetEnvironmentVariable(DiagnosisRole.DocsEnvName, null); }
        Assert.DoesNotContain("tc_docs", DiagRequests.OperatorPrompt("en", null, "local", 851));
        Assert.Contains("Reference documents", DiagRequests.OperatorPrompt("en", null, "local", 851));          // where a person switches them on
        Assert.Contains("tc_docs", DiagRequests.OperatorPrompt("en", null, "local", 851, docs: true));
        Assert.Equal("a%0D%0Ab.pdf", DiagDocs.Disposition("a\r\nb.pdf", false).Split("''")[1]);
    }

    [Theory]
    [InlineData(@"D:\docs\Eplan.pdf", true)]
    [InlineData("Manual.docx", true)]
    [InlineData("notes.txt", true)]
    [InlineData("SKILL.md", false)]
    [InlineData("overview.MD", false)]
    public void TheOperatorSeesNoFilesOfTheAgent(string file, bool shown) => Assert.Equal(shown, DiagDocs.ForPeople(file));
}
