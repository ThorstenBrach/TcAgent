using System.Collections.Generic;
using System.Linq;
using TcAgentBridge;
using Xunit;

namespace TcAgent.Tests;

// old and new text of a tool call as a comparison in its details (TcAgent-internal#698)
public class ToolDetailsTests
{
    static Dictionary<string, object> In(params (string, object)[] kv) => kv.ToDictionary(x => x.Item1, x => x.Item2);

    [Fact]
    public void The_passage_of_an_edit_is_found()
    {
        var used = new List<string>();
        var p = ToolDetails.Passages(In(("file_path", "a.st"), ("old_string", "x := 1;"), ("new_string", "x := 2;"), ("replace_all", true)), used);
        Assert.Equal(("x := 1;", "x := 2;"), Assert.Single(p));
        Assert.Equal(new[] { "old_string", "new_string" }, used);
    }

    [Fact]
    public void Several_edits_only_when_all_are_passages()
    {
        var used = new List<string>();
        var good = In(("old_string", "a"), ("new_string", "b"));
        Assert.Equal(2, ToolDetails.Passages(In(("edits", new object[] { good, good })), used).Count);
        Assert.Equal(new[] { "edits" }, used);
        used.Clear();
        Assert.Empty(ToolDetails.Passages(In(("edits", new object[] { good, In(("insert", "c")) })), used));
        Assert.Empty(used);                 // shown as a parameter then
        Assert.Empty(ToolDetails.Passages(null, used));
    }

    [Fact]
    public void The_comparison_of_a_passage_has_no_line_numbers()
    {
        var l = ToolDetails.Compare("a\nb\n--- c", "a\nB", false);
        Assert.Equal(" --+", string.Concat(l.Select(x => x.Sign)));
        Assert.All(l, x => Assert.Equal(0, x.No));
        Assert.Contains(l, x => x.Text == "--- c");
        Assert.Equal('!', Assert.Single(ToolDetails.Compare("a", "a", true)).Sign);      // no change
        Assert.Equal("+", string.Concat(ToolDetails.Compare("x", "x\ny", true).Where(x => x.Sign != ' ').Select(x => x.Sign)));
    }
}
