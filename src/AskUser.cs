// tc_ask_user: the agent asks the user a question with options and/or a free answer - in every AI client.
//
// Channel (like the confirmations, Confirm.cs): from the TcAgent Chat a question card in the chat window of the IDE
// (TcAgentBridge command "ask"); in other clients the client's own question dialog (MCP elicitation), the card in the IDE
// as fallback. Without any channel the agent gets a clear answer: ask in the reply instead. The format and the checks are
// in AskQuestions.cs.
//
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;

namespace TcAgent;

public sealed partial class ToolRegistry
{
    void RegisterAskUser()
    {
        var option = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["label"] = new JsonObject { ["type"] = "string", ["description"] = "short answer (1-5 words)" },
                ["description"] = new JsonObject { ["type"] = "string", ["description"] = "what it means / consequences" }
            },
            ["required"] = new JsonArray("label")
        };
        var question = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["question"] = new JsonObject { ["type"] = "string", ["description"] = "the complete question" },
                ["header"] = new JsonObject { ["type"] = "string", ["description"] = "very short topic label, e.g. 'Cycle time'" },
                ["options"] = new JsonObject { ["type"] = "array", ["items"] = option, ["description"] = "2-4 options, recommended one first; the user can always type an own answer" },
                ["multiSelect"] = new JsonObject { ["type"] = "boolean", ["description"] = "several options may be picked" }
            },
            ["required"] = new JsonArray("question")
        };
        Add("tc_ask_user", "Ask the user when a decision or missing information blocks the work: 1-4 questions, each with 2-4 options " +
                           "(recommended option first, with a short description) - the user can always answer in free text. Shown as a question " +
                           "card in the TcAgent Chat or as the client's question dialog. Do not ask what the project or the tools can tell you. " +
                           "Use it instead of ending your reply with a question.",
            new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["questions"] = new JsonObject { ["type"] = "array", ["items"] = question, ["description"] = "1-4 questions" },
                    ["action"] = new JsonObject { ["type"] = "string", ["description"] = "ask (default) or wait: get the answer of a question that returned PENDING" },
                    ["id"] = new JsonObject { ["type"] = "string", ["description"] = "wait: the id from the PENDING answer" },
                    ["waitSeconds"] = new JsonObject { ["type"] = "integer", ["description"] = "how long this call waits for the answer before it returns PENDING (default: what the client allows; keep it below the client's call timeout)" }
                },
                ["required"] = new JsonArray()
            },
            a => AskUser(a));
    }

    // A question can wait longer than the client's request timeout (Copilot CLI: -32001 "Request timed out" - the answer was
    // lost and the agent did not know what happened, #487). The question runs on its own thread; after waitSeconds the call
    // returns PENDING with an id, the card stays open, and action=wait returns the answer (or PENDING again).
    sealed class PendingAsk
    {
        public string Id;
        public List<AskQuestions.Question> Questions;
        public System.Threading.Tasks.Task<(Dictionary<string, string> answers, bool blocked, bool expired)> Task;
        public DateTime Started = DateTime.Now;
    }
    readonly List<PendingAsk> pendingAsks = new();

    string AskUser(JsonObject a)
    {
        int wait = Math.Clamp(Int(a, "waitSeconds", AskQuestions.CallWait(AskValid, Environment.GetEnvironmentVariable("TCAGENT_CLIENT"))), 1, 3600);
        if (string.Equals(Str(a, "action"), "wait", StringComparison.OrdinalIgnoreCase))
        {
            var id = Str(a, "id") ?? throw new Exception("id is required for action=wait (from the PENDING answer)");
            PendingAsk p;
            lock (pendingAsks) p = pendingAsks.FirstOrDefault(x => x.Id == id);
            if (p == null) return $"No question with id {id} is waiting (it was answered and returned already, or TcAgent was restarted). Ask again if you still need the answer.";
            return AskResult(p, wait);
        }
        if (a["questions"] == null) throw new Exception("NOT asked: questions is required (or action=wait with id)");
        List<AskQuestions.Question> qs;
        try { qs = AskQuestions.Parse(a["questions"]); }
        catch (ArgumentException ex) { throw new Exception("NOT asked: " + ex.Message); }

        var pending = new PendingAsk { Id = "q" + Guid.NewGuid().ToString("N")[..6], Questions = qs };
        pending.Task = System.Threading.Tasks.Task.Run(() =>
        {
            var ans = AskAnswers(qs, skipCardWhenModal: true, id: pending.Id);
            return (ans, LastAskBlockedByDialog, LastAskExpired);
        });
        lock (pendingAsks)
        {
            pendingAsks.Add(pending);
            if (pendingAsks.Count > 10) pendingAsks.RemoveAll(x => x.Task.IsCompleted && x != pending);
        }
        return AskResult(pending, wait);
    }

    /// <summary>Whether the question goes to the client's own dialog first (MCP elicitation): that dialog belongs to the call,
    /// so the call waits for it as before instead of returning PENDING.</summary>
    bool AsksInClientDialogFirst()
    {
        int pid = TwinCatSession.QuestionIde(tc.AttachedPid);
        bool fromChat = (Environment.GetEnvironmentVariable("TCAGENT_CLIENT") ?? "").StartsWith("chat:", StringComparison.OrdinalIgnoreCase)
                        || TwinCatSession.StartedFrom(pid);
        return AskQuestions.Channels(fromChat, Mcp.CanElicit, true).FirstOrDefault() == "client";
    }

    string AskResult(PendingAsk p, int waitSeconds)
    {
        if (AsksInClientDialogFirst()) p.Task.Wait();
        if (!p.Task.Wait(TimeSpan.FromSeconds(waitSeconds)))
            return AskQuestions.PendingText(p.Id, (int)(DateTime.Now - p.Started).TotalSeconds,
                                            TellChat("ask_pending", p.Id)?["passedOn"]?.ToString() == "true");
        TellChat("ask_taken", p.Id);          // before the agent gets the answer: the chat must not send it a second time
        lock (pendingAsks) pendingAsks.Remove(p);
        var (answers, blocked, expired) = p.Task.Result;
        if (expired) { Log.Info("tc_ask_user: the card expired"); return AskQuestions.ExpiredText; }
        return AskOutcome(p.Questions, answers, blocked);
    }

    static int AskValid => AskQuestions.ValidSeconds(Environment.GetEnvironmentVariable("TCAGENT_ASK_WAIT"));

    static bool InChat => (Environment.GetEnvironmentVariable("TCAGENT_CLIENT") ?? "").StartsWith("chat:", StringComparison.OrdinalIgnoreCase);

    // late answers (vsbridge/LateAnswers.cs, #680): only for the agent of the TcAgent Chat; null = no chat or an older bridge
    JsonObject TellChat(string command, string id)
    {
        if (!InChat) return null;
        try
        {
            int pid = TwinCatSession.QuestionIde(tc.AttachedPid);
            return BridgeClient.Available(pid) ? BridgeClient.Call(pid, command, new JsonObject { ["id"] = id }, 3000) : null;
        }
        catch (Exception ex) { Log.Error($"tc_ask_user, {command}: {ex.Message}"); return null; }
    }

    string AskOutcome(List<AskQuestions.Question> qs, Dictionary<string, string> answers, bool blocked)
    {
        if (answers == null && blocked)
            return "NOT asked: the IDE shows a modal dialog, which blocks the chat card until it is closed (tc_dialogs lists it). " +
                   "Say in your reply what the dialog is about and what to answer there, or ask your question in the reply.";
        if (answers == null)
            return "NOT asked: no question dialog is available (the client cannot show questions and no TcAgent Chat is reachable). " +
                   "Ask the user in your reply instead and wait for the answer.";
        if (answers.Count == 0 || answers.Values.All(string.IsNullOrWhiteSpace))
            return "The user closed the question without answering. Do not ask the same again; continue without it if you can, " +
                   "otherwise say in your reply what you need.";
        Log.Info("tc_ask_user answered: " + string.Join("; ", answers.Values));
        // for the run log: an answer other than the recommended (first) option is a correction of the agent
        if (run != null) run.Corrections += qs.Count(q => q.Options.Count > 0 && answers.TryGetValue(q.Text, out var v) && !string.IsNullOrWhiteSpace(v)
                                                          && !v.Trim().Equals(q.Options[0].Label, StringComparison.OrdinalIgnoreCase));
        return AskQuestions.Format(qs, answers);
    }

    /// <summary>Asks in the TcAgent Chat or the client's dialog. null = nobody can be asked, empty = closed without an answer.
    /// ideCardFallback=false: a client other than the TcAgent Chat is asked only in its own dialog, never by a card in the IDE
    /// (for questions that must not block when nobody of this client can see them - the new-code gate).</summary>
    /// <summary>The last AskAnswers skipped the chat card because a modal IDE dialog was open.</summary>
    bool LastAskBlockedByDialog;

    /// <summary>The card of the last AskAnswers expired (#685).</summary>
    bool LastAskExpired;

    Dictionary<string, string> AskAnswers(List<AskQuestions.Question> qs, bool ideCardFallback = true, bool skipCardWhenModal = false, string id = null)
    {
        int pid = TwinCatSession.QuestionIde(tc.AttachedPid);
        bool fromChat = (Environment.GetEnvironmentVariable("TCAGENT_CLIENT") ?? "").StartsWith("chat:", StringComparison.OrdinalIgnoreCase)
                        || TwinCatSession.StartedFrom(pid);

        // the card in the chat window of the IDE: null = not reachable, "" entries = skipped
        Dictionary<string, string> ViaBridge()
        {
            // pid 0 (not attached): the only running bridge, if there is exactly one
            if (!BridgeClient.Available(pid)) return null;
            try
            {
                var card = AskQuestions.ForCard(qs);
                // without an id the call itself waits for the card: it must expire before the pipe gives up (30 minutes)
                card["validSeconds"] = AskValid;
                card["maxSeconds"] = id != null ? 0 : 28 * 60;
                if (id != null && InChat) card["id"] = id;
                // with an id the call has returned PENDING long ago: the question lives as long as its card (#680)
                var r = BridgeClient.Call(pid, "ask", card, id != null ? 24 * 60 * 60_000 : 30 * 60_000);
                LastAskExpired = r["expired"]?.GetValue<bool>() == true;
                if (r["answered"]?.GetValue<bool>() != true) return new Dictionary<string, string>();
                var d = new Dictionary<string, string>();
                if (r["answers"] is JsonObject ans) foreach (var kv in ans) d[kv.Key] = kv.Value?.ToString();
                return d;
            }
            catch (UntrustedBridgeException ex) { Log.Error("tc_ask_user via the bridge: " + ex.Message); return null; }
            catch (TimeoutException) { return new Dictionary<string, string>(); }
            catch (Exception ex) { Log.Error("tc_ask_user via the bridge: " + ex.Message); return null; }     // e.g. an older bridge without "ask"
        }
        Dictionary<string, string> ViaClient()
        {
            if (!Mcp.CanElicit) return null;
            var answer = Mcp.Elicit(qs.Count == 1 ? qs[0].Text : "Questions from the agent", AskQuestions.ElicitationSchema(qs), 30 * 60_000);
            if (answer != null) return AskQuestions.FromElicitation(qs, answer);
            // decline/cancel count as the user's answer only if the question was really on screen
            return Mcp.LastElicitOutcome is "decline" or "cancel" && Mcp.LastElicitMs >= 1500 ? new Dictionary<string, string>() : null;
        }

        // a modal dialog of the IDE blocks every input in its windows, the chat card included: the person could not answer
        // the card before closing that dialog - often the very dialog the question is about. Then only the client's own
        // dialog is used (outside the IDE); without one the caller asks in its reply.
        bool modal = false;
        try { modal = skipCardWhenModal && pid > 0 && IdeDialogs.Find(pid).Count > 0; } catch { }
        LastAskBlockedByDialog = modal;
        LastAskExpired = false;
        foreach (var channel in AskQuestions.Channels(fromChat, Mcp.CanElicit, ideCardFallback))
        {
            if (channel == "bridge" && modal) { Log.Info("question not shown as a chat card: the IDE shows a modal dialog"); continue; }
            if ((channel == "bridge" ? ViaBridge() : ViaClient()) is { } answers) return answers;
        }
        return null;
    }
}
