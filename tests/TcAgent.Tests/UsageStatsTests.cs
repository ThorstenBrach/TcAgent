// Tests for the usage statistics of the TcAgent Chat (UsageStats.cs, TcAgent-internal#620): records per answer, the months,
// the import of saved conversations, grouping by period / project / model + effort / question, ratings, CSV.
//
// SPDX-License-Identifier: MIT
using Xunit;

namespace TcAgent.Tests;

[Collection("chat-history")]
public sealed class UsageStatsTests : IDisposable
{
    readonly string dir = Path.Combine(Path.GetTempPath(), "tcagent-usage-" + Guid.NewGuid().ToString("N"));
    static readonly DateTime T0 = new(2026, 12, 21, 10, 0, 0);       // a Monday

    public UsageStatsTests()
    {
        UsageStats.RootOverride = Path.Combine(dir, "usage");
        ChatHistory.RootOverride = Path.Combine(dir, "chats");
    }

    public void Dispose()
    {
        UsageStats.RootOverride = null;
        ChatHistory.RootOverride = null;
        try { Directory.Delete(dir, true); } catch { }
    }

    static UsageStats.Usage U(DateTime t, string project, string model, string effort, double? cost, long inTok = 1000, long outTok = 100, long read = 0,
                              string turn = null, string changeset = null, string title = "q") =>
        new() { Time = t, Solution = project, SolutionKey = project + "-00000000", Model = model, Effort = effort, Cost = cost, In = inTok, Out = outTok,
                CacheRead = read, CacheWrite = 0, Turn = turn ?? Guid.NewGuid().ToString("N"), Changeset = changeset, Title = title, Backend = "Claude", Conversation = "c1" };

    [Fact]
    public void The_weekday_stands_behind_the_date()
        => Assert.Equal(("2026-12-04", "2026-12-04 Fri"), UsageStats.TimeKey(new DateTime(2026, 12, 4, 21, 6, 0), "day"));

    [Fact]
    public void Records_go_into_one_file_per_month_and_come_back()
    {
        Assert.True(UsageStats.Append(U(T0, "Line1", "Opus", "high", 0.5)));
        Assert.True(UsageStats.Append(U(T0.AddMonths(-1), "Line1", "Sonnet", null, 0.1)));
        Assert.True(File.Exists(Path.Combine(dir, "usage", "usage-2026-12.jsonl")));
        Assert.True(File.Exists(Path.Combine(dir, "usage", "usage-2026-11.jsonl")));
        var all = UsageStats.Read();
        Assert.Equal(2, all.Count);
        Assert.Equal("Sonnet", all[0].Model);                     // oldest first
        Assert.Equal(0.5, all[1].Cost);
        Assert.Equal("Opus · high", all[1].ModelEffort);
        Assert.Single(UsageStats.Read(new DateTime(2026, 12, 1), null));
    }

    [Fact]
    public void A_broken_line_is_skipped()
    {
        UsageStats.Append(U(T0, "Line1", "Opus", "high", 0.5));
        File.AppendAllText(UsageStats.FileFor(T0), "{\"t\":\"2026-12-21T10:0\n");
        Assert.Single(UsageStats.Read());
    }

    [Fact]
    public void Grouping_by_project_model_and_period()
    {
        var list = new List<UsageStats.Usage>
        {
            U(T0, "Line1", "Opus", "high", 1.0), U(T0.AddHours(1), "Line1", "Opus", "high", 0.5), U(T0.AddDays(1), "Line2", "Sonnet", "low", 0.25),
            U(T0.AddDays(-1), "Line2", "Opus", "high", null),
        };
        var byProject = UsageStats.Group(list, "project");
        Assert.Equal("Line1", byProject[0].Label);                // most expensive first
        Assert.Equal(1.5, byProject[0].Cost, 6);
        Assert.Equal(2, byProject[1].Answers);
        Assert.Equal(1, byProject[1].WithCost);
        var byModel = UsageStats.Group(list, "model");
        Assert.Equal("Opus · high", byModel[0].Label);
        Assert.Equal(3, byModel[0].Answers);
        var byDay = UsageStats.Group(list, "day");
        Assert.Equal(new[] { "2026-12-20", "2026-12-21", "2026-12-22" }, byDay.Select(r => r.Key));
        var byWeek = UsageStats.Group(list, "week");
        Assert.Equal(2, byWeek.Count);                             // Sunday 20th is the week before Monday 21st
        Assert.StartsWith("2026-W52", byWeek[1].Label);
        Assert.Single(UsageStats.Group(list, "month"));
        Assert.Equal(2, UsageStats.Filter(list, null, null, "Line2").Count);
        Assert.Equal(2, UsageStats.Filter(list, null, null, null, "Opus · high").Count - 1);
        Assert.Single(UsageStats.Filter(list, T0.Date.AddDays(1), null));
    }

    [Fact]
    public void A_question_is_its_changeset()
    {
        var list = new List<UsageStats.Usage> { U(T0, "Line1", "Opus", "high", 0.3, changeset: "638", title: "Add a motor FB"), U(T0.AddMinutes(5), "Line1", "Opus", "high", 0.2, changeset: "639", title: "Build it") };
        var rows = UsageStats.Group(list, "question");
        Assert.Equal("Build it", rows[0].Label);                   // newest first
        Assert.Equal("639", rows[0].Key);
    }

    [Fact]
    public void Cache_hit_rate_and_cost_per_answer()
    {
        var total = UsageStats.Total(new[] { U(T0, "A", "Opus", null, 0.2, inTok: 100, read: 900), U(T0, "A", "Opus", null, null, inTok: 0, read: 0) });
        Assert.Equal(0.9, total.CacheHit!.Value, 6);
        Assert.Equal(0.2, total.CostPerAnswer!.Value, 6);
    }

    [Fact]
    public void Month_so_far_and_forecast()
    {
        var list = new[] { U(new DateTime(2026, 12, 2), "A", "Opus", null, 3.0), U(new DateTime(2026, 11, 30), "A", "Opus", null, 100.0) };
        var (soFar, forecast) = UsageStats.Month(list, new DateTime(2026, 12, 11));
        Assert.Equal(3.0, soFar, 6);
        Assert.Equal(3.0 / 10 * 31, forecast, 6);
    }

    [Fact]
    public void Saved_conversations_are_taken_over_once_and_not_twice()
    {
        var sln = Path.Combine(dir, "work", "Plant");
        Directory.CreateDirectory(sln);
        File.WriteAllText(Path.Combine(sln, "Plant.sln"), "");
        var f = ChatHistory.NewFile(sln, T0);
        ChatHistory.Append(f, "start", new() { ["backend"] = "Claude" }, T0);
        ChatHistory.Append(f, "question", new() { ["text"] = "Write a conveyor FB", ["turn"] = "t1" }, T0);
        ChatHistory.Append(f, "answer", new() { ["text"] = "Done", ["model"] = "Opus", ["effort"] = "high", ["seconds"] = 42 }, T0);
        ChatHistory.Append(f, "tokens", new() { ["n"] = 1, ["in"] = 10, ["out"] = 20, ["cacheRead"] = 300, ["cost"] = 0.12 }, T0);
        ChatHistory.Append(f, "question", new() { ["text"] = "No numbers here" }, T0);
        ChatHistory.Append(f, "answer", new() { ["text"] = "ok" }, T0);

        // the live record of the same answer is already there: the import does not add it again
        UsageStats.Append(new UsageStats.Usage { Time = T0, Turn = "t1", Cost = 0.12, In = 10, Solution = "Plant" });
        Assert.Equal(0, UsageStats.ImportChats());
        File.Delete(Path.Combine(UsageStats.Root, "imported-chats.done"));
        foreach (var m in Directory.GetFiles(UsageStats.Root, "usage-*.jsonl")) File.Delete(m);
        Assert.Equal(1, UsageStats.ImportChats());
        Assert.Equal(0, UsageStats.ImportChats());                 // once
        Assert.Equal(0, UsageStats.ImportChats(force: true));      // forced: nothing new
        var u = Assert.Single(UsageStats.Read());
        Assert.Equal("Plant", u.Solution);
        Assert.Equal("Opus · high", u.ModelEffort);
        Assert.Equal("imported", u.Source);
        Assert.Equal(42, u.Seconds);
        Assert.Equal(0.12, u.Cost);
    }

    [Fact]
    public void Ratings_join_by_turn_newest_wins()
    {
        var lines = new[]
        {
            "{\"kind\":\"rating\",\"id\":\"RT-1\",\"turn\":\"a\",\"value\":\"up\"}",
            "{\"kind\":\"rating\",\"id\":\"RT-2\",\"turn\":\"b\",\"value\":\"down\"}",
            "{\"kind\":\"rating\",\"id\":\"RT-3\",\"turn\":\"a\",\"value\":\"clear\"}",
            "{\"id\":\"FB-1\",\"summary\":\"not a rating\"}",
        };
        var r = UsageStats.Ratings(lines);
        Assert.False(r.ContainsKey("a"));
        Assert.Equal("down", r["b"]);
        var list = new List<UsageStats.Usage> { U(T0, "A", "Opus", null, 1, turn: "b") };
        UsageStats.JoinRatings(list, r);
        var total = UsageStats.Total(list);
        Assert.Equal(1, total.Down);
        Assert.Equal(0.0, total.GoodShare);
    }

    [Fact]
    public void Csv_quotes_text_and_uses_invariant_numbers()
    {
        var list = new List<UsageStats.Usage> { U(T0, "Line, 1", "Opus", "high", 0.125, title: "Say \"hi\"") };
        var rows = UsageStats.RowsCsv(UsageStats.Group(list, "project"), "project");
        Assert.Contains("\"Line, 1\"", rows);
        Assert.Contains(",0.125,", rows);
        var answers = UsageStats.RecordsCsv(list);
        Assert.Contains("\"Say \"\"hi\"\"\"", answers);
    }

    [Fact]
    public void Amounts_always_have_two_decimals()
    {
        Assert.Equal("$0.95", UsageStats.Money(0.952));
        Assert.Equal("$0.18", UsageStats.Money(0.178));
        Assert.Equal("$248.00", UsageStats.Money(248));
        Assert.Equal("$1,234.50", UsageStats.Money(1234.5));
    }

    [Fact]
    public void Default_model_and_effort_are_one_group()
    {
        var list = new List<UsageStats.Usage> { U(T0, "A", "Default model", "Default effort", 1), U(T0, "A", "Default", "Default", 2) };
        var row = Assert.Single(UsageStats.Group(list, "model"));
        Assert.Equal("Default · Default", row.Label);
    }

    [Fact]
    public void Periods()
    {
        var now = new DateTime(2026, 12, 22, 21, 0, 0);
        Assert.Equal((new DateTime(2026, 12, 1), (DateTime?)null), UsageStats.Period("month", now));
        Assert.Equal((new DateTime(2026, 11, 1), new DateTime(2026, 12, 1)), UsageStats.Period("lastmonth", now));
        Assert.Equal(new DateTime(2026, 12, 16), UsageStats.Period("7d", now).From);
        Assert.Equal(((DateTime?)null, (DateTime?)null), UsageStats.Period("all", now));
    }
    [Fact]
    public void Web_searches_per_service_with_the_month_and_the_free_quota()
    {
        Directory.CreateDirectory(UsageStats.Root);
        File.WriteAllLines(Path.Combine(UsageStats.Root, "searches-2026-12.jsonl"), new[]
        {
            "{\"t\":\"2026-12-02T10:00:00\",\"provider\":\"Own-A\",\"ok\":true,\"results\":8}",
            "{\"t\":\"2026-12-21T10:00:00\",\"provider\":\"own-a\",\"ok\":false,\"error\":\"quota\"}",
            "{\"t\":\"2026-12-21T11:00:00\",\"provider\":\"own-a\",\"ok\":true,\"cached\":true}",
            "{\"t\":\"2026-12-21T12:00:00\",\"provider\":\"own-b\",\"ok\":true}",
            "not json",
        });
        File.WriteAllLines(Path.Combine(UsageStats.Root, "searches-2026-11.jsonl"), new[] { "{\"t\":\"2026-11-30T10:00:00\",\"provider\":\"own-a\",\"ok\":true}" });
        var all = UsageStats.ReadSearches();
        Assert.Equal(4, all.Count);                                // the cached one and the broken line are left out
        var inRange = UsageStats.ReadSearches(new DateTime(2026, 12, 20), null);
        var rows = UsageStats.SearchRows(inRange, all, new DateTime(2026, 12, 22), new Dictionary<string, int> { ["own-a"] = 2000 });
        Assert.Equal("own-a", rows[0].Provider);
        Assert.Equal(1, rows[0].Count);
        Assert.Equal(1, rows[0].Failed);
        Assert.Equal(2, rows[0].ThisMonth);                        // 2 Dec and 21 Dec, not 30 Nov
        Assert.Equal(0.001, rows[0].QuotaUsed!.Value, 6);
        Assert.Null(rows[1].FreePerMonth);
        Assert.Contains("2 of 2000 free*", UsageStats.FormatSearches(rows));
        Assert.Contains("without guarantee", UsageStats.FormatSearches(rows));
    }

    [Fact]
    public void Web_searches_filtered_grouped_and_as_csv()
    {
        Directory.CreateDirectory(UsageStats.Root);
        File.WriteAllLines(Path.Combine(UsageStats.Root, "searches-2026-12.jsonl"), new[]
        {
            "{\"t\":\"2026-12-01T10:00:00\",\"provider\":\"own-a\",\"ok\":true,\"results\":8,\"client\":\"chat:claude\",\"solution\":\"Line1\"}",
            "{\"t\":\"2026-12-01T11:00:00\",\"provider\":\"own-a\",\"ok\":false,\"error\":\"quota\",\"client\":\"chat:claude\",\"solution\":\"line1\"}",
            "{\"t\":\"2026-12-08T10:00:00\",\"provider\":\"own-b\",\"ok\":true,\"results\":2,\"client\":\"codex\",\"solution\":\"Line2\"}",
            "{\"t\":\"2026-12-09T10:00:00\",\"provider\":\"own-a\",\"ok\":true,\"results\":0,\"solution\":\"Line2\"}",
        });
        var all = UsageStats.ReadSearches();
        Assert.Equal(8, all[0].Results);
        Assert.Null(all[1].Results);

        Assert.Equal(2, UsageStats.FilterSearches(all, null, null, "LINE1", null).Count);             // the project by name, case ignored
        Assert.Single(UsageStats.FilterSearches(all, null, null, "Line2", "own-b"));
        Assert.Equal(2, UsageStats.FilterSearches(all, new DateTime(2026, 12, 8), null, null, null).Count);

        var days = UsageStats.GroupSearches(all, "day");
        Assert.Equal(new[] { "2026-12-01", "2026-12-08", "2026-12-09" }, days.Select(r => r.Key).ToArray());
        Assert.Equal(2, days[0].Count);
        Assert.Equal(1, days[0].Failed);
        Assert.Equal(8, days[0].ResultsPerSearch);                  // the failed one has no results and is left out of the average
        var weeks = UsageStats.GroupSearches(all, "week");
        Assert.Equal(2, weeks.Count);
        Assert.StartsWith("2026-W49", weeks[0].Label);

        var services = UsageStats.GroupSearches(all, "service", new Dictionary<string, string> { ["own-a"] = "Own service A" });
        Assert.Equal("Own service A", services[0].Label);           // most searches first, with the display name
        Assert.Equal(3, services[0].Count);
        Assert.Equal("own-b", services[1].Label);
        var projects = UsageStats.GroupSearches(all, "project");
        Assert.Equal(2, projects.Count);                            // Line1 and line1 are one project
        var clients = UsageStats.GroupSearches(all, "client");
        Assert.Equal("chat:claude", clients[0].Label);
        Assert.Contains(clients, r => r.Label == "(not known)");

        var csv = UsageStats.SearchGroupsCsv(services, "service");
        Assert.StartsWith("service,searches,failed,results_per_search,first,last\n", csv);
        Assert.Contains("Own service A,3,1,4,2026-12-01T10:00:00,2026-12-09T10:00:00", csv);
        var lines = UsageStats.SearchRecordsCsv(all).Split('\n');
        Assert.Equal("time,service,ok,error,results,client,project", lines[0]);
        Assert.Equal("2026-12-01T11:00:00,own-a,false,quota,,chat:claude,line1", lines[2]);
    }

    [Fact]
    public void A_continued_session_does_not_count_its_earlier_cost_again()
    {
        var sln = Path.Combine(dir, "work", "Plant");
        Directory.CreateDirectory(sln);
        File.WriteAllText(Path.Combine(sln, "Plant.sln"), "");
        // conversation 1: session s1 costs 3.90 in two answers
        var a = ChatHistory.NewFile(sln, T0);
        ChatHistory.Append(a, "start", new() { ["backend"] = "Claude Code" }, T0);
        ChatHistory.Append(a, "question", new() { ["text"] = "one", ["turn"] = "a1" }, T0);
        ChatHistory.Append(a, "session", new() { ["id"] = "s1", ["backend"] = "claude" }, T0);
        ChatHistory.Append(a, "answer", new() { ["text"] = "ok" }, T0);
        ChatHistory.Append(a, "tokens", new() { ["n"] = 1, ["in"] = 5, ["cost"] = 1.5, ["costTotal"] = 1.5 }, T0);
        ChatHistory.Append(a, "question", new() { ["text"] = "two", ["turn"] = "a2" }, T0.AddMinutes(1));
        ChatHistory.Append(a, "answer", new() { ["text"] = "ok" }, T0.AddMinutes(1));
        ChatHistory.Append(a, "tokens", new() { ["n"] = 2, ["in"] = 5, ["cost"] = 2.4, ["costTotal"] = 3.9 }, T0.AddMinutes(1));
        // conversation 2 continues s1: the first answer was saved with the whole total
        var b = ChatHistory.NewFile(sln, T0.AddHours(2));
        ChatHistory.Append(b, "start", new() { ["backend"] = "Claude Code" }, T0.AddHours(2));
        ChatHistory.Append(b, "session", new() { ["id"] = "s1", ["backend"] = "claude" }, T0.AddHours(2));
        ChatHistory.Append(b, "question", new() { ["text"] = "three", ["turn"] = "b1" }, T0.AddHours(3));
        ChatHistory.Append(b, "answer", new() { ["text"] = "ok" }, T0.AddHours(3));
        ChatHistory.Append(b, "tokens", new() { ["n"] = 1, ["in"] = 5, ["cost"] = 4.0, ["costTotal"] = 4.0 }, T0.AddHours(3));
        // an older conversation without costTotal: a new process continued the session after a pause and saved the sum
        var c = ChatHistory.NewFile(sln, T0.AddDays(-1));
        ChatHistory.Append(c, "start", new() { ["backend"] = "Claude Code" }, T0.AddDays(-1));
        ChatHistory.Append(c, "session", new() { ["id"] = "s0", ["backend"] = "claude" }, T0.AddDays(-1));
        foreach (var (n, minutes, price) in new[] { (1, 0, 1.6), (2, 120, 2.6), (3, 121, 0.05), (4, 122, 2.0) })
        {
            ChatHistory.Append(c, "question", new() { ["text"] = "q" + n, ["turn"] = "c" + n }, T0.AddDays(-1).AddMinutes(minutes));
            ChatHistory.Append(c, "answer", new() { ["text"] = "ok" }, T0.AddDays(-1).AddMinutes(minutes));
            ChatHistory.Append(c, "tokens", new() { ["n"] = n, ["in"] = 5, ["cost"] = price }, T0.AddDays(-1).AddMinutes(minutes));
        }

        // records written before the correction (live) - corrected through the fixes file, once
        UsageStats.Append(new UsageStats.Usage { Time = T0.AddHours(3), Turn = "b1", Cost = 4.0, In = 5, Solution = "Plant" });
        UsageStats.ImportChats();
        var all = UsageStats.Read().ToDictionary(u => u.Turn);
        Assert.Equal(0.1, all["b1"].Cost!.Value, 6);               // 4.0 - 3.9 of the session before, from conversation 1
        Assert.Equal(4.0, all["b1"].CostWas);
        Assert.Equal(1.5, all["a1"].Cost);
        Assert.Equal(2.4, all["a2"].Cost);
        Assert.Equal(1.6, all["c1"].Cost);
        Assert.Equal(1.0, all["c2"].Cost!.Value, 6);               // 2.6 after the pause = 1.6 before + 1.0 own
        Assert.Equal(0.05, all["c3"].Cost);                        // no pause: its own
        Assert.Equal(2.0, all["c4"].Cost);                         // no pause: its own, although larger than the sum
        Assert.Single(File.ReadAllLines(Path.Combine(UsageStats.Root, "cost-fixes.jsonl")));
        UsageStats.ImportChats();
        Assert.Single(File.ReadAllLines(Path.Combine(UsageStats.Root, "cost-fixes.jsonl")));

        // reopening conversation 2: the session goes on from 4.0; a new conversation's session from 0
        var cost = new ChatHistory.SessionCost();
        var totals = new ChatHistory.SessionTotals().Add(ChatHistory.Load(a)).Add(ChatHistory.Load(b));
        var conv = ChatHistory.Load(b);
        cost.Restore(conv, totals.Before);
        Assert.Equal(4.0, cost.Total);
        Assert.Equal(0.3, cost.Next(4.3)!.Value, 6);
        var fresh = new ChatHistory.Conversation();
        fresh.Entries.Add(new ChatHistory.Entry { Type = "session", Time = T0.AddDays(1), Data = new() { ["id"] = "s9" } });
        cost.Restore(fresh, totals.Before);
        Assert.Equal(0, cost.Total);
    }

    [Fact]
    public void Tool_calls_are_recorded_grouped_and_taken_over_from_saved_chats()
    {
        // live: one answer with its calls
        var live = new UsageStats.Usage { Time = T0, Turn = "t1", Solution = "Plant", SolutionKey = "Plant-00000000", Model = "Opus", Effort = "high", Title = "Write FB",
                                          Calls = new() { new() { Name = "tc_plc_read", Ms = 300, Chars = 6000 }, new() { Name = "tc_plc_read", Ms = 500, Chars = 2000 },
                                                          new() { Name = "tc_build", Ok = false, Ms = 9000, Chars = 900 } } };
        Assert.True(UsageStats.AppendTools(live));
        Assert.False(UsageStats.AppendTools(new UsageStats.Usage { Time = T0, Turn = "t0", Calls = new() }));   // no calls: no record
        Assert.False(File.Exists(UsageStats.FileFor(T0)));                                                    // not a cost record

        // a saved conversation of a backend without tokens: calls and sizes are taken over, older lines without ms/chars get the size from "tokens"
        var sln = Path.Combine(dir, "work", "Plant");
        Directory.CreateDirectory(sln);
        File.WriteAllText(Path.Combine(sln, "Plant.sln"), "");
        var f = ChatHistory.NewFile(sln, T0.AddDays(-1));
        ChatHistory.Append(f, "start", new() { ["backend"] = "Codex CLI" }, T0.AddDays(-1));
        ChatHistory.Append(f, "question", new() { ["text"] = "Read MAIN", ["turn"] = "c1" }, T0.AddDays(-1));
        ChatHistory.Append(f, "tool", new() { ["name"] = "tc_plc_read", ["ok"] = true, ["result"] = "# MAIN" }, T0.AddDays(-1));
        ChatHistory.Append(f, "tool", new() { ["name"] = "tc_check", ["ok"] = false, ["result"] = "Error", ["ms"] = 700, ["chars"] = 50 }, T0.AddDays(-1));
        ChatHistory.Append(f, "answer", new() { ["text"] = "ok", ["model"] = "gpt" }, T0.AddDays(-1));
        ChatHistory.Append(f, "tokens", new() { ["n"] = 1, ["tools"] = new List<object> { new Dictionary<string, object> { ["name"] = "tc_plc_read", ["chars"] = 1234 },
                                                                                         new Dictionary<string, object> { ["name"] = "tc_check", ["chars"] = 50 } } }, T0.AddDays(-1));
        ChatHistory.Append(f, "question", new() { ["text"] = "Thanks", ["turn"] = "c2" }, T0.AddDays(-1));
        ChatHistory.Append(f, "answer", new() { ["text"] = "ok" }, T0.AddDays(-1));
        // the live answer is in the chat too: it is not taken over twice
        ChatHistory.Append(f, "question", new() { ["text"] = "Write FB", ["turn"] = "t1" }, T0);
        ChatHistory.Append(f, "tool", new() { ["name"] = "tc_plc_read", ["ok"] = true }, T0);
        UsageStats.ImportChats();
        UsageStats.ImportChats();                                                                              // once

        var all = UsageStats.ReadTools();
        Assert.Equal(2, all.Count);                                // c1 and t1; c2 had no tool call
        var c1 = all.Single(u => u.Turn == "c1");
        Assert.Equal("imported", c1.Source);
        Assert.Equal(1234, c1.Calls[0].Chars);
        Assert.Null(c1.Calls[0].Ms);
        Assert.False(c1.Calls[1].Ok);
        Assert.Equal(700, c1.Calls[1].Ms);
        Assert.Equal(3, all.Single(u => u.Turn == "t1").Calls.Count);          // the live record, not the import

        var tools = UsageStats.GroupTools(all, "tool");
        Assert.Equal("tc_plc_read", tools[0].Label);               // most calls first
        Assert.Equal(3, tools[0].Calls);
        Assert.Equal(2, tools[0].Answers.Count);
        Assert.Equal(400, tools[0].MedianMs);                      // only the calls with a time
        Assert.Equal(9234, tools[0].TotalChars);
        var one = Assert.Single(UsageStats.GroupTools(all, "all"));
        Assert.Equal(5, one.Calls);
        Assert.Equal(2, one.Failed);
        Assert.Equal(2, UsageStats.GroupTools(all, "day").Count);
        Assert.Equal(3, Assert.Single(UsageStats.GroupTools(all, "tool", "tc_plc_read")).Calls);
        Assert.Single(UsageStats.Filter(all, null, null, null, "Opus · high"));

        // one conversation: project folder and file name
        Assert.Equal("c1", Assert.Single(UsageStats.Filter(all, null, null, conversation: UsageStats.ConversationKey(f))).Turn);
        Assert.Empty(UsageStats.Filter(all, null, null, conversation: UsageStats.ConversationKey(Path.Combine(dir, "Other-00000000", Path.GetFileName(f)))));

        var csv = UsageStats.ToolRowsCsv(tools, "tool");
        Assert.StartsWith("tool,calls,failed,answers,median_ms,max_ms,median_chars,max_chars,total_chars,last\n", csv);
        Assert.Contains("tc_build,1,1,1,9000,9000,900,900,900,", csv);
        var calls = UsageStats.ToolCallsCsv(all, "tc_check").Split('\n');
        Assert.Equal(3, calls.Length);                             // head, one call, empty end
        Assert.EndsWith(",tc_check,false,700,50", calls[1]);
    }
}
