// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;
using TcAgent;
using Xunit;

public class DiagSequenceTests
{
    // ---- a small .TcPOU as the IDE stores it
    static string At(string id, string v) => $"<o><v n=\"AttributeId\">{{{id}}}</v><o n=\"Value\" t=\"StringValue\"><v n=\"Value\">\"{System.Security.SecurityElement.Escape(v)}\"</v></o></o>";
    static string Element(string type, params string[] at) => $"<o t=\"{type}\"><l2 n=\"Attributes\" cet=\"SFCAttribute\">{string.Concat(at)}</l2></o>";
    static string Step(string name, string comment = "", bool initial = false) => Element("SFCStep", At("38391c6d-6d4a-42f8-8ee7-9f45e5adafa8", name), At("7d894980-aeea-405c-a0f6-e2b26429c58f", comment),
        At("6844a48e-46c2-4cc8-a185-a478f3b99cc0", initial ? "TRUE" : "FALSE"), At("700a583f-b4d4-43e4-8c14-629c7cd3bec8", "_a" + name + "_active"));
    static string Tr(string text) => Element("SFCTransition", At("38391c6d-6d4a-42f8-8ee7-9f45e5adafa8", text));
    static string Jump(string to) => Element("SFCJump", At("38391c6d-6d4a-42f8-8ee7-9f45e5adafa8", to));
    static string List(string inner, string cet = null) => $"<o n=\"ElementList\" t=\"SFCElementList\"><l2 n=\"InnerList\"{(cet == null ? "" : $" cet=\"{cet}\"")}>{inner}</l2></o>";
    static string Branch(bool parallel, params string[] branches) => "<o t=\"SFCBranch\">" + List(string.Concat(branches.Select(b => "<o>" + List(b) + "</o>")), "SFCSegment")
        + $"<l2 n=\"Attributes\" cet=\"SFCAttribute\">{At("23bdaa98-72ec-41f7-817b-9dede5697086", parallel ? "TRUE" : "FALSE")}</l2></o>";
    static string Pou(string chart, string more = "", string decl = "") => $"<TcPlcObject><POU Name=\"StationFB\" SpecialFunc=\"None\"><Declaration><![CDATA[FUNCTION_BLOCK StationFB\nVAR\n{decl}\nEND_VAR\n]]></Declaration><Implementation><SFC><XmlArchive><Data>"
        + $"<o xml:space=\"preserve\" t=\"SFCImplementationObject\"><o n=\"Root\" t=\"SFCSegment\">{List(chart)}</o></o></Data></XmlArchive></SFC></Implementation>{more}</POU></TcPlcObject>";
    static string Action(string step, string code) => $"<Action Name=\"_a{step}_active\"><Implementation><ST><![CDATA[{code}]]></ST></Implementation></Action>";

    // S0 -> S10 -> ( ok: S20 | not ok: S30 -> jump S10 ) -> S40 -> jump S0
    static readonly string Chart = Step("S0", "Idle", true) + Tr("bStart") + Step("S10", "Check\nthe part") +
        Branch(false, Tr("nRet = OK") + Step("S20") + Tr("bReleased"), Tr("nRet = NOK") + Step("S30") + Tr("TRUE") + Jump("S10")) + Step("S40") + Tr("bGone") + Jump("S0");
    static DiagSequence Chain(string actions = "", string decl = "  nRet : INT;\n  bDone : BOOL;") => DiagSequence.Parse(Pou(Chart, actions, decl));

    [Fact]
    public void Reads_steps_branches_and_jumps()
    {
        var c = Chain();
        Assert.Equal(new[] { "S0", "S10", "S20", "S30", "S40" }, c.Steps.Select(s => s.Name));
        Assert.Equal("S0", c.Initial);
        Assert.False(c.HasParallel);
        Assert.Equal("Check the part", DiagSequence.Title(c.Step("s10")));
        Assert.Equal("S20", DiagSequence.Title(c.Step("S20")));
        var j = c.ToJson();
        Assert.Equal(new[] { "step", "transition", "step", "alternative", "step", "transition", "jump" }, j.Select(n => n["kind"].ToString()));
        Assert.Equal("S10", j[3]["branches"][1].AsArray()[3]["name"].ToString());
    }

    [Fact]
    public void Another_language_is_no_chain() =>
        Assert.Null(DiagSequence.Parse("<TcPlcObject><POU Name=\"X\"><Declaration><![CDATA[PROGRAM X]]></Declaration><Implementation><ST><![CDATA[;]]></ST></Implementation></POU></TcPlcObject>"));

    static string W(DiagSequence c, string step) => string.Join("; ", c.Ways(step).Select(w => $"{w.Transition.Name} -> {string.Join("+", w.To)}{(w.Jump ? " (jump)" : "")}"));

    [Fact]
    public void Knows_the_ways_out_of_a_step()
    {
        var c = Chain();
        Assert.Equal("bStart -> S10", W(c, "S0"));
        Assert.Equal("nRet = OK -> S20; nRet = NOK -> S30", W(c, "S10"));
        Assert.Equal("bReleased -> S40", W(c, "S20"));
        Assert.Equal("TRUE -> S10 (jump)", W(c, "S30"));
        Assert.Equal("bGone -> S0 (jump)", W(c, "S40"));
    }

    [Fact]
    public void Parallel_branches_leave_together()
    {
        var c = DiagSequence.Parse(Pou(Step("A", "", true) + Tr("t") + Branch(true, Step("B") + Tr("b") + Step("B2"), Step("C")) + Tr("both") + Step("D") + Tr("d") + Jump("A")));
        Assert.True(c.HasParallel);
        Assert.Equal("t -> B+C", W(c, "A"));
        Assert.Equal("b -> B2", W(c, "B"));
        Assert.Equal("both -> D", W(c, "B2"));
        Assert.Equal("both -> D", W(c, "C"));
    }

    [Fact]
    public void Finds_steps_that_were_too_short_to_be_seen()
    {
        var c = Chain();
        Assert.Equal(new[] { "S10", "S20", "S40" }, c.Way("S0", "S40").Select(x => x.Step));
        Assert.Null(c.Way("S0", "S40", 2));
    }

    // ---- what a step waits for
    static SeqWait Wait(string code, string want = "nRet = OK", string decl = "  nRet : INT;\n  bDone : BOOL;")
    {
        var c = DiagSequence.Parse(Pou(Step("S0", "", true) + Tr(want) + Jump("S0"), Action("S0", code), decl));
        return c.WaitsFor(c.Step("S0"), c.Ways("S0")[0].Transition);
    }

    [Theory]
    [InlineData("nRet := RUN;\nIF (bA) AND (NOT bHold)\nTHEN\n  nRet := OK;\nEND_IF", "(bA) AND (NOT bHold)")]
    [InlineData("nRet := RUN;\nIF bA THEN IF fbX.Open() THEN nRet := OK; END_IF END_IF", "(bA) AND (fbX.Open())")]
    [InlineData("nRet := RUN; IF bA THEN nRet := NOK; ELSIF bB THEN nRet := OK; END_IF", "(NOT (bA)) AND (bB)")]
    [InlineData("nRet := RUN; IF bA THEN nRet := OK; ELSE nRet := NOK; END_IF", "bA")]
    [InlineData("nRet := OK; IF bA THEN nRet := RUN; END_IF", "NOT (bA)")]
    [InlineData("nRet := OK; IF bA THEN IF bB THEN nRet := RUN; END_IF ELSIF bC THEN nX := 1; ELSE nRet := NOK; END_IF", "((bA) AND (NOT (bB))) OR ((NOT (bA)) AND (bC))")]
    [InlineData("nRet := RUN; IF bA THEN nRet := OK; END_IF IF bB THEN nRet := OK; END_IF", "(bB) OR (bA)")]
    [InlineData("nRet := RUN; CASE nX OF 1: nRet := OK; 2, 3: IF bB THEN nRet := OK; END_IF ELSE bC := TRUE; END_CASE", "(nX = 1) OR (((nX = 2) OR (nX = 3)) AND (bB))")]
    [InlineData("fbT(IN := TRUE, PT := T#2S); nRet := RUN; FOR i := 1 TO 3 DO nSum := nSum + i; END_FOR IF fbT.Q THEN nRet := OK; END_IF", "fbT.Q")]
    public void The_real_condition_stands_in_the_action(string code, string expected)
    {
        var w = Wait(code);
        Assert.True(w.Derived);
        Assert.Equal(expected, w.Condition);
        StLogic.Parse(w.Condition);          // and the condition view can read it
    }

    [Theory]
    [InlineData("bDone := fbX.bReady AND bA;", "bDone", "fbX.bReady AND bA")]
    [InlineData("bDone := FALSE; IF bA THEN bDone := TRUE; END_IF", "bDone", "bA")]
    public void A_flag_is_followed_too(string code, string transition, string expected) => Assert.Equal(new SeqWait(expected, true), Wait(code, transition));

    [Theory]
    [InlineData("nRet := OK;", "nRet = OK")]                                         // always
    [InlineData("nRet := RUN; IF bA THEN RETURN; END_IF nRet := OK;", "nRet = OK")]  // not followed
    [InlineData("nRet := nOther;", "nRet = OK")]
    [InlineData("WHILE bA DO nRet := OK; END_WHILE", "nRet = OK")]
    [InlineData("fbX();", "nRet = OK")]
    [InlineData("fbX(nOut => nRet, bIn := bA);", "nRet = OK")]
    [InlineData("nRet := RUN; IF bA THEN", "nRet = OK")]
    [InlineData("bDone := bA;", "bDone AND bB")]
    [InlineData("nRet := RUN; IF bA THEN nRet := OK; END_IF", "nRet = nOther")]
    public void Else_the_text_of_the_transition(string code, string transition) =>
        Assert.Equal(new SeqWait(transition, false), Wait(code, transition, "  nRet : INT;\n  nOther : INT;\n  bDone : BOOL;"));

    [Fact]
    public void A_transition_can_be_an_object_of_its_own()
    {
        var c = DiagSequence.Parse(Pou(Step("S0", "", true) + Tr("Ready") + Jump("S0"), "<Transition Name=\"Ready\"><Implementation><ST><![CDATA[Ready := bA AND bB;]]></ST></Implementation></Transition>"));
        Assert.Equal("bA AND bB", c.Expression(c.Ways("S0")[0].Transition));
    }

    // ---- what was seen
    static readonly DateTime T0 = new(2026, 1, 1, 8, 0, 0);
    static string[] Texts(JsonNode n) => n.AsArray().Select(x => x.ToString()).ToArray();

    [Fact]
    public void Follows_the_way_of_this_round()
    {
        var h = new SeqHistory(Chain());
        void At(double s, params string[] steps) => h.Seen(T0.AddSeconds(s), steps);
        At(0, "S0"); At(1, "S10"); At(3, "S30");
        var j = h.ToJson(T0.AddSeconds(4));
        Assert.Equal("S30", j["active"][0]["step"].ToString());
        Assert.Equal(1.0, (double)j["active"][0]["seconds"]);
        Assert.False((bool)j["active"][0]["atLeast"]);
        Assert.Equal(new[] { "S0", "S10" }, Texts(j["passed"]).Order());
        Assert.Equal(new[] { "t1", "t4" }, Texts(j["taken"]).Order());
        At(5, "S10");                                                                // the jump back begins a new round
        j = h.ToJson(T0.AddSeconds(5));
        Assert.Empty(j["passed"].AsArray());
        At(6, "S40");                                                                // S20 was too short
        j = h.ToJson(T0.AddSeconds(6));
        Assert.Equal(new[] { "S10", "S20" }, Texts(j["passed"]).Order());
        Assert.Equal(2.0, (double)h.ToJson(T0.AddSeconds(6), "S30")["runs"][0]["seconds"]);
    }

    [Fact]
    public void The_first_step_and_the_first_after_a_gap_count_as_at_least()
    {
        var h = new SeqHistory(Chain());
        h.Seen(T0, new[] { "S10" });
        Assert.True((bool)h.ToJson(T0)["active"][0]["atLeast"]);
        h.Seen(T0.AddSeconds(1), new[] { "S20" });
        Assert.False((bool)h.ToJson(T0)["active"][0]["atLeast"]);
        h.Lost();
        h.Seen(T0.AddSeconds(9), new[] { "S40" });
        Assert.True((bool)h.ToJson(T0)["active"][0]["atLeast"]);
        Assert.Empty(h.ToJson(T0)["passed"].AsArray());
    }

    [Fact]
    public void The_usual_time_needs_three_whole_runs()
    {
        var h = new SeqHistory(Chain()); double t = 0;
        void Round(double s10) { h.Seen(T0.AddSeconds(t), new[] { "S0" }); t += 1; h.Seen(T0.AddSeconds(t), new[] { "S10" }); t += s10; h.Seen(T0.AddSeconds(t), new[] { "S40" }); t += 1; }
        Round(2); Round(3); Assert.Null(h.Usual("S10"));
        Round(30); Assert.Equal(3, h.Usual("S10"));
    }

    [Fact]
    public void Several_steps_of_parallel_branches_at_once()
    {
        var h = new SeqHistory(DiagSequence.Parse(Pou(Step("A", "", true) + Tr("t") + Branch(true, Step("B") + Tr("b") + Step("B2"), Step("C")) + Tr("both") + Step("D") + Tr("d") + Jump("A"))));
        h.Seen(T0, new[] { "A" }); h.Seen(T0.AddSeconds(1), new[] { "B", "C" }); h.Seen(T0.AddSeconds(2), new[] { "B2", "C" });
        var j = h.ToJson(T0.AddSeconds(2));
        Assert.Equal(2, j["active"].AsArray().Count);
        Assert.Equal(new[] { "A", "B" }, Texts(j["passed"]).Order());
        h.Seen(T0.AddSeconds(3), new[] { "D" });
        Assert.Equal(new[] { "A", "B", "B2", "C" }, Texts(h.ToJson(T0.AddSeconds(3))["passed"]).Order());
    }

    // ---- the code for the page
    [Fact]
    public void Code_lines_name_their_variables_and_what_holds_the_step()
    {
        var l = DiagSequence.Lines("// bA is in the comment\nIF (bA AND fbX.bReady)\nTHEN\n  bAB := 'bA'; // done\nEND_IF", new[] { "bA", "fbX.bReady", "bAB" }, new[] { "fbX.bReady" });
        Assert.Equal(5, l.Count);
        Assert.Null(l[0]["vars"]);
        Assert.Equal(new[] { "bA", "fbX.bReady" }, Texts(l[1]["vars"]));
        Assert.True((bool)l[1]["mark"]);
        Assert.Equal(new[] { "bAB" }, Texts(l[3]["vars"]));
        Assert.Null(l[3]["mark"]);
        Assert.Equal("k", l[1]["parts"][0][0].ToString());
        Assert.Equal("bA\nAND (bB OR bC)\nAND NOT bD", DiagSequence.Spread("bA AND (bB OR bC) AND NOT bD"));
    }
}
