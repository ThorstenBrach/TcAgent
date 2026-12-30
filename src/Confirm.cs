// Confirmation by the user before runtime actions (activate, PLC start/stop, ADS write, runtime start mode).
// The whitelist (TCAGENT_ALLOW_TARGETS) decides WHERE the agent may act - this decides WHETHER a person agrees each time.
//
//   TCAGENT_CONFIRM   runtime (default) = ask before runtime actions
//                     all               = also before project changes (code, I/O, tasks ...)
//                     (tc_delete always asks, at every level except off - and only after its backup is written)
//                     off               = never ask (pipelines, unattended agents)
//
// Channel: from the TcAgent Chat a Yes/No dialog in Visual Studio (TcAgentBridge); in other clients the client's own
// question dialog (MCP elicitation), if it supports one. Without any channel the call is refused: running without a
// question needs the deliberate setting TCAGENT_CONFIRM=off (pipelines, unattended agents).
//
// SPDX-License-Identifier: MIT
using System.Text.Json.Nodes;

namespace TcAgent;

public static class Confirm
{
    public enum Level { Off, Runtime, All }

    public static Level Configured => (Environment.GetEnvironmentVariable("TCAGENT_CONFIRM") ?? "runtime").Trim().ToLowerInvariant() switch
    {
        "off" or "0" or "false" or "no" => Level.Off,
        "all" or "project" => Level.All,
        _ => Level.Runtime
    };

    public static bool Needed(string tool, JsonObject args)
    {
        var cls = Policy.ClassOf(tool, args);
        if (cls == ToolClass.Read) return false;
        if (tool == "tc_delete") return Configured != Level.Off;   // always asks, like the refactorings (ADR 0023, GAP-007)
        // a built-in runtime action has no dry run, except these two (ToolArgs.DecidingRefusal refuses it before)
        bool canShowOnly = cls != ToolClass.RuntimeWrite || !Policy.HasExplicitClass(tool) || tool is "tc_packages_change" or "tc_backup";
        if (canShowOnly && args?["dryRun"] is JsonValue v && v.ToString().Equals("true", StringComparison.OrdinalIgnoreCase)) return false;
        if (tool == "tc_runtime_startup" && string.IsNullOrEmpty(args?["mode"]?.ToString())) return false;   // only shows the mode
        if (tool == "tc_motion" && args?["dryRun"] == null) return false;   // action=link is a dry run unless dryRun=false
        if (tool == "tc_refactor") return false;     // asks per change itself (Apply / Apply all / Reject / Cancel)
        if (tool == "tc_improve") return false;      // asks itself, with the diff of the change
        if (tool == "tc_sources" && args?["action"]?.ToString() is "install" or "pull" or "promote") return false;   // asks itself: files, scripts, license
        if (Plugins.Undeclared(tool) && Configured != Level.Off) return true;   // a plugin tool that did not say what it does
        return Configured switch
        {
            Level.Off => false,
            Level.All => true,
            _ => cls == ToolClass.RuntimeWrite
        };
    }

    /// <summary>true after Ask returned false because the client could not show the question (not the user's "no").</summary>
    public static bool LastNotShown;

    /// <summary>true after Ask returned false because the card expired (not the user's "no", #685).</summary>
    public static bool LastExpired;

    // A confirmation is valid for TCAGENT_CONFIRM_WAIT seconds, and never longer than 25 minutes in total: Claude Code gives a
    // call up after 30 minutes, and an action must not run after that. The pipe waits a little longer than the card.
    public const int MaxValid = 25 * 60;
    const int PipeWaitMs = (MaxValid + 60) * 1000;

    /// <summary>Seconds a confirmation card is valid: the setting, default 900, 0 = as long as possible.</summary>
    public static int ValidSeconds(string setting) =>
        !int.TryParse(setting, out var s) || s < 0 ? 15 * 60 : s == 0 ? MaxValid : Math.Min(s, MaxValid);

    static JsonObject WithTime(JsonObject o)
    {
        o["validSeconds"] = ValidSeconds(Environment.GetEnvironmentVariable("TCAGENT_CONFIRM_WAIT"));
        o["maxSeconds"] = MaxValid;
        return o;
    }

    /// <summary>true after Ask returned false because nobody chose Yes or No (in time) - not the user's "no" either (#637).</summary>
    public static bool LastNoAnswer;

    /// <summary>The refusal text of the last Ask (Guards.ConfirmRefusal), null = go ahead.</summary>
    public static string Refusal(bool? ok, string what) => Guards.ConfirmRefusal(ok, LastNotShown, what, LastNoAnswer, LastExpired);

    /// <summary>The last Ask was refused by the user themselves (counts as a correction of the agent).</summary>
    public static bool UserSaidNo(bool? ok) => ok == false && !LastNotShown && !LastNoAnswer && !LastExpired;

    /// <summary>true = go ahead. null = nobody could be asked (no channel).</summary>
    public static bool? Ask(string tool, string what, int idePid, string target = null, bool local = true)
    {
        LastNotShown = LastExpired = LastNoAnswer = false;
        what = ConfirmForm.Visible(what);
        idePid = TwinCatSession.QuestionIde(idePid);     // not attached yet: the IDE of the chat (TcAgent#10)
        bool fromChat = (Environment.GetEnvironmentVariable("TCAGENT_CLIENT") ?? "").StartsWith("chat:", StringComparison.OrdinalIgnoreCase)
                        || TwinCatSession.StartedFrom(idePid);
        // the bridge in the IDE: a card in the TcAgent Chat (dialog when the chat is not open). A client that cannot ask
        // itself (no elicitation, e.g. Claude Desktop, remote sessions) gets its question there too (TcAgent-internal#420);
        // the card names the client that asks. null = no bridge / an error: the next way is tried.
        bool? ViaBridge()
        {
            if (!BridgeClient.Available(idePid)) return null;
            try
            {
                var text = fromChat ? what : what + $"\n\nAsked by: {Program.ClientName} (outside the TcAgent Chat)";
                var r = BridgeClient.Call(idePid, "confirm", WithTime(new JsonObject { ["title"] = "TcAgent - " + tool, ["text"] = text, ["target"] = target, ["local"] = local, ["external"] = !fromChat }), PipeWaitMs);
                LastExpired = r["expired"]?.GetValue<bool>() == true;
                // the card went away without an answer (chat stopped): no, but not the user's no (an older bridge does not say it)
                LastNoAnswer = !LastExpired && r["answered"]?.GetValue<bool>() == false;
                return r["confirmed"]?.GetValue<bool>() == true;
            }
            // no answer within the time limit (dialog still open / user away) = no - never run the action unconfirmed
            catch (TimeoutException ex) { Log.Error("Confirmation via the bridge: " + ex.Message); LastExpired = true; return false; }
            // a foreign program behind the pipe name = no, not "nobody could be asked"
            catch (UntrustedBridgeException ex) { Log.Error("Confirmation via the bridge: " + ex.Message); return false; }
            catch (Exception ex) { Log.Error("Confirmation via the bridge: " + ex.Message); return null; }
        }
        if (fromChat && ViaBridge() is bool chat) return chat;
        if (Mcp.CanElicit)
        {
            var content = Mcp.Elicit("TcAgent wants to execute: " + what, ConfirmForm.Schema(), 15 * 60_000);
            // only an explicit Yes executes. If the question was evidently not on screen (immediate cancel/decline or an error)
            // or nobody chose, say so instead of "rejected by the user" (ConfirmForm.cs, #637).
            var answer = ConfirmForm.Evaluate(Mcp.LastElicitOutcome, Mcp.LastElicitMs, content);
            Log.Info($"Confirmation via the client: {answer} ({Mcp.LastElicitOutcome} after {Mcp.LastElicitMs} ms, decision {content?["decision"]?.ToJsonString() ?? "-"})");
            LastNotShown = answer == ConfirmForm.Answer.NotShown;
            LastNoAnswer = answer == ConfirmForm.Answer.NoAnswer;
            if (!LastNotShown || fromChat) return answer == ConfirmForm.Answer.Yes;
            Log.Info($"Confirmation via the client not shown ({Mcp.LastElicitOutcome} after {Mcp.LastElicitMs} ms) - asking in the IDE");
        }
        if (!fromChat && ViaBridge() is bool ide) { LastNotShown = false; return ide; }
        return LastNotShown ? false : null;
    }

    /// <summary>Question with the answers apply / all (apply this and every following one) / reject / cancel (stop).
    /// Returns null if nobody can be asked. In the TcAgent Chat (or when the client cannot ask) a dialog in Visual Studio,
    /// otherwise the client's own question (MCP elicitation). No answer = cancel.</summary>
    public static string Choose(string title, string text, int idePid)
    {
        text = ConfirmForm.Visible(text);
        idePid = TwinCatSession.QuestionIde(idePid);
        bool fromChat = (Environment.GetEnvironmentVariable("TCAGENT_CLIENT") ?? "").StartsWith("chat:", StringComparison.OrdinalIgnoreCase)
                        || TwinCatSession.StartedFrom(idePid);
        string ViaBridge()
        {
            if (!BridgeClient.Available(idePid)) return null;
            try
            {
                var r = BridgeClient.Call(idePid, "choice", WithTime(new JsonObject { ["title"] = title, ["text"] = text }), PipeWaitMs);
                return r["choice"]?.ToString();
            }
            catch (TimeoutException ex) { Log.Error("Choice via the bridge: " + ex.Message); return "cancel"; }
            catch (UntrustedBridgeException ex) { Log.Error("Choice via the bridge: " + ex.Message); return "cancel"; }
            catch (Exception ex) { Log.Error("Choice via the bridge: " + ex.Message); return null; }     // e.g. older bridge without 'choice'
        }
        string ViaClient()
        {
            if (!Mcp.CanElicit) return null;
            var schema = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["decision"] = new JsonObject
                    {
                        ["type"] = "string", ["title"] = "Decision",
                        ["enum"] = new JsonArray("apply", "all", "reject", "cancel"),
                        ["enumNames"] = new JsonArray("Apply", "Apply all (this and all following)", "Reject", "Cancel (stop)")
                    }
                },
                ["required"] = new JsonArray("decision")
            };
            var answer = Mcp.Elicit(text, schema);
            if (answer?["decision"]?.ToString() is { Length: > 0 } d) return d;
            // decline/cancel only count as the user's answer if the question was really on screen: a client that cannot show
            // it (CLI in non-interactive mode, e.g. the TcAgent Chat backend) answers at once or with an error
            if (Mcp.LastElicitOutcome is "decline" or "cancel" && Mcp.LastElicitMs >= 1500) return "cancel";
            Log.Info($"Choice via the client not shown ({Mcp.LastElicitOutcome} after {Mcp.LastElicitMs} ms)");
            return null;
        }
        var choice = fromChat ? ViaBridge() ?? ViaClient() : ViaClient() ?? ViaBridge();
        return choice is "apply" or "all" or "reject" or "cancel" ? choice : choice == null ? null : "cancel";
    }

    /// <summary>Readable description of the action for the question.</summary>
    public static string Describe(string tool, JsonObject a, string target)
    {
        string S(string k) => a?[k] is JsonValue v ? v.ToString() : null;
        bool B(string k) => bool.TryParse(S(k), out var b) && b;       // as the tools read it (ToolRegistry.Bool)
        var on = string.IsNullOrEmpty(target) ? "" : $" on target system {target}";
        switch (tool)
        {
            case "tc_activate":
                return $"Activate configuration{on}" + (bool.TryParse(S("restart"), out var r) && !r ? "" : " and restart TwinCAT in Run mode") + ".";
            case "tc_plc_online":
                var cmds = new[] { "login", "stop", "start", "logout" }.Where(B).ToList();
                return ConfirmForm.PlcOnline(S("plcProjectPath"), cmds, on);
            case "tc_backup":
                return $"Restore runtime data from {Path.GetFileName(S("file") ?? "?")}{(string.IsNullOrEmpty(target) ? " to the local PLC" : on)}, port {S("port") ?? "851"}: " +
                       "every stored value that differs is written" + (B("whileRunning") ? " - while the PLC is running" : "") + ".";
            case "ads_write":
                return AdsWrites.Describe(AdsWrites.Parse(a), string.IsNullOrEmpty(target) ? " (local PLC)" : on, S("port") ?? "851");
            case "tc_runtime_mode":
                return S("mode")?.Trim().Equals("config", StringComparison.OrdinalIgnoreCase) == true ? $"Switch TwinCAT{on} to Config mode - running PLC programs will be stopped."
                                             : $"Restart TwinCAT{on} in Run mode with the active configuration.";
            case "tc_route_add":
                return $"Add ADS route '{S("name")}' to {S("netId")} ({S("ip") ?? S("host")}) - also stored on the target system.";
            case "tc_packages_change":
                return $"TwinCAT Package Manager on this PC: {ConfirmForm.Packages(S)}" +
                       (B("allowDowngrade") ? " (downgrade allowed)" : "") + " - runs with administrator rights (Windows asks again)." +
                       (ToolRegistry.TcpkgWarning is { } w ? " WARNING: " + w : "");
            case "tc_test_run":
                return $"Run TcUnit tests {(string.IsNullOrWhiteSpace(S("tests")) ? "(all)" : S("tests"))}{(string.IsNullOrEmpty(target) ? " on the local runtime" : on)}: " +
                       "build and activate if the code changed, reset and start the PLC, write the test selection via ADS.";
            case "tc_delete":
                try { var t = DeleteTargets.Parse(a); return t.Count == 1 ? $"Delete {t[0].Parent}^{t[0].Child} from the project." : DeleteTargets.Describe(t, null, null); }
                catch { return $"Delete {S("parentPath")}^{S("name")} from the project."; }
            case "tc_boot_project":
                return $"Boot project{(S("plcPath") is { Length: > 0 } p ? " of " + p : "")}{(on.Length > 0 ? on : " on the current target")}: " +
                       string.Join(" and ", new[] { a?["autostart"] != null ? "autostart " + (bool.TryParse(S("autostart"), out var au) && !au ? "off" : "on") : null, B("generate") ? "generate it now" : null }.Where(x => x != null)) + ".";
            case "tc_runtime_startup":
                return $"Set the start mode of the local TwinCAT runtime to '{S("mode")}' (takes effect from the next boot).";
            default:
                var args = a == null ? "" : string.Join(", ", a.Where(p => p.Value != null).Select(p =>
                {
                    var v = p.Key.Contains("password", StringComparison.OrdinalIgnoreCase) ? "***" : p.Value is JsonValue ? p.Value.ToString() : p.Value!.ToJsonString();
                    return $"{p.Key}={(v.Length > 200 ? v[..200] + $"... ({v.Length - 200} more characters)" : v)}";
                }));
                return $"{tool}({args}){on}";
        }
    }
}
