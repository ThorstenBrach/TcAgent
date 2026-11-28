// Manual test steps (Operator in the Loop, OIL - a person at the machine answers; not Hardware in the Loop; PLC library TcAgent: ManualCheckFB, UserInputFB) - the parts both sides share:
// TcAgent (OilOperator.cs reads the request over ADS and writes the answer), the dialog in Visual Studio
// (vsbridge\ManualCheckDialog.cs) and the unit tests. Plain C# without System.Text.Json: also compiled into the VS
// extension (.NET Framework).
//
// Handshake (TcAgentManualQueue.Handshake in the PLC, interface version 1; TcAgentManualQueue.LibraryVersion and
// .InterfaceVersion tell which library runs):
//   PLC writes      RequestId (new for every request), State, Kind, Title, Instruction, Image, Buttons, TimeoutMs,
//                   InstancePath, TestName, FieldCount, Fields[1..8]
//   TcAgent writes  Heartbeat (counted up while a person can answer), ShownId (the dialog shows this request),
//                   Answer, Comment, User, AnsweredAt, Values[1..8], AbortRun - and AnswerId LAST (the PLC takes the answer
//                   when AnswerId = RequestId)
// Only one request is active at a time; the library queues the others. The timeout runs in the PLC, from the moment
// ShownId names the request. Without heartbeat the FB ends at once as "skipped" (manual) - never as passed, never hangs.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace TcAgent
{
    /// <summary>ManualStateEnum of the library.</summary>
    public enum OilState { Idle = 0, Pending = 1, Shown = 2, Answered = 3, Timeout = 4, Aborted = 5, Skipped = 6 }

    /// <summary>ManualKindEnum of the library.</summary>
    public enum OilKind { None = 0, ManualCheck = 1, UserInput = 2 }

    /// <summary>UserInputTypeEnum of the library.</summary>
    public enum OilFieldType { None = 0, Number = 1, Text = 2, Selection = 3, Checkbox = 4 }

    /// <summary>One input field of UserInputFB (UserInputField).</summary>
    public sealed class OilField
    {
        public OilFieldType Type;
        public string Label = "", Unit = "", Options = "", DefaultText = "";
        public double Min, Max, DefaultNumber;
        public int Decimals, MaxLength, DefaultSelection;
        public bool DefaultChecked;

        /// <summary>The entries of a selection list ('A|B|C').</summary>
        public List<string> OptionList => OilProtocol.Split(Options);
    }

    /// <summary>A value entered by the person (UserInputValue).</summary>
    public sealed class OilValue
    {
        public double Number;
        public string Text = "";
        public int Selection;
        public bool Checked;
    }

    public static class OilProtocol
    {
        /// <summary>Interface versions of the handshake this TcAgent understands (TcAgentManualQueue.InterfaceVersion of the library).</summary>
        public static readonly int[] SupportedInterfaceVersions = { 1 };

        /// <summary>Version of the PLC library shipped with this TcAgent.</summary>
        public const string ShippedLibraryVersion = "0.1.0";

        public const int MaxFields = 8;

        /// <summary>The global variable list of the handshake; over ADS without the namespace (like GVL_TcUnit), the qualified
        /// name as fallback.</summary>
        public static readonly string[] GvlPrefixes = { "TcAgentManualQueue.", "TcAgent.TcAgentManualQueue." };

        /// <summary>The answer TcAgent writes when the person pressed "Abort test run" (with AbortRun).</summary>
        public const string AbortAnswer = "Abort test run";

        /// <summary>The start of the assertion message of a manual step that nobody could answer (AssertManual /
        /// AssertUserInput): TcAgent reports such a test as "manual" (JUnit skipped), not as failed.</summary>
        public const string SkippedMarker = "MANUAL SKIPPED:";

        public const string DefaultButtons = "OK|Not OK";

        /// <summary>'A|B| C ' -> [A, B, C]: trimmed, empty parts dropped, each once (case-insensitive), at most 8.</summary>
        public static List<string> Split(string list)
        {
            var r = new List<string>();
            foreach (var p in (list ?? "").Split('|'))
            {
                var t = p.Trim();
                if (t.Length == 0 || r.Any(x => string.Equals(x, t, StringComparison.OrdinalIgnoreCase))) continue;
                r.Add(t);
                if (r.Count == 8) break;
            }
            return r;
        }

        /// <summary>The buttons of a manual check; "Abort test run" is not one of them (the dialog always shows it apart).</summary>
        public static List<string> Buttons(string list)
        {
            var b = Split(list).Where(x => !string.Equals(x, AbortAnswer, StringComparison.OrdinalIgnoreCase)).ToList();
            return b.Count > 0 ? b : Split(DefaultButtons);
        }

        /// <summary>true when a failure message is the one of a manual step that was not shown (no operator).</summary>
        public static bool IsManualSkip(string message) =>
            message != null && message.IndexOf(SkippedMarker, StringComparison.OrdinalIgnoreCase) >= 0;

        /// <summary>Checks the text the person typed into a field. Returns null when it is valid (value = the typed value),
        /// otherwise the reason shown next to the field.</summary>
        public static string Validate(OilField f, string input, out OilValue value)
        {
            value = new OilValue();
            input = input ?? "";
            switch (f.Type)
            {
                case OilFieldType.Number:
                {
                    var s = input.Trim().Replace(',', '.');
                    if (!double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) || double.IsNaN(d) || double.IsInfinity(d))
                        return "a number is needed";
                    if (f.Decimals >= 0)
                    {
                        int dot = s.IndexOf('.');
                        int decimals = dot < 0 ? 0 : s.Length - dot - 1;
                        if (s.IndexOfAny(new[] { 'e', 'E' }) < 0 && decimals > f.Decimals)
                            return f.Decimals == 0 ? "no decimals allowed" : $"at most {f.Decimals} decimal(s)";
                    }
                    if (f.Max > f.Min && (d < f.Min || d > f.Max))
                        return $"between {Num(f.Min)} and {Num(f.Max)}{(string.IsNullOrEmpty(f.Unit) ? "" : " " + f.Unit)}";
                    value.Number = d;
                    return null;
                }
                case OilFieldType.Text:
                {
                    int max = f.MaxLength > 0 ? Math.Min(f.MaxLength, 255) : 255;
                    if (input.Length > max) return $"at most {max} characters";
                    if (input.Any(c => c > 255)) return "only Latin-1 characters (the PLC string)";
                    value.Text = input;
                    return null;
                }
                case OilFieldType.Selection:
                {
                    var opts = f.OptionList;
                    if (!int.TryParse(input, NumberStyles.Integer, CultureInfo.InvariantCulture, out var i) || i < 1 || i > opts.Count)
                        return "choose an entry";
                    value.Selection = i;
                    return null;
                }
                case OilFieldType.Checkbox:
                    value.Checked = input.Trim().Equals("true", StringComparison.OrdinalIgnoreCase) || input.Trim() == "1";
                    return null;
                default:
                    return "unknown field type";
            }
        }

        /// <summary>The default value of a field as the dialog shows it first (the same text form Validate reads).</summary>
        public static string DefaultInput(OilField f)
        {
            switch (f.Type)
            {
                case OilFieldType.Number: return f.DefaultNumber.ToString("F" + Math.Max(0, Math.Min(f.Decimals, 9)), CultureInfo.InvariantCulture);
                case OilFieldType.Text: return f.DefaultText ?? "";
                case OilFieldType.Selection: return (f.DefaultSelection >= 1 && f.DefaultSelection <= f.OptionList.Count ? f.DefaultSelection : 1).ToString(CultureInfo.InvariantCulture);
                case OilFieldType.Checkbox: return f.DefaultChecked ? "true" : "false";
                default: return "";
            }
        }

        /// <summary>A value as text for the report: number with unit, the selected entry, yes/no.</summary>
        public static string Describe(OilField f, OilValue v)
        {
            switch (f.Type)
            {
                case OilFieldType.Number: return v.Number.ToString("F" + Math.Max(0, Math.Min(f.Decimals, 9)), CultureInfo.InvariantCulture) + (string.IsNullOrEmpty(f.Unit) ? "" : " " + f.Unit);
                case OilFieldType.Text: return v.Text ?? "";
                case OilFieldType.Selection: var o = f.OptionList; return v.Selection >= 1 && v.Selection <= o.Count ? o[v.Selection - 1] : "#" + v.Selection;
                case OilFieldType.Checkbox: return v.Checked ? "yes" : "no";
                default: return "";
            }
        }

        /// <summary>The PLC strings of the answer are Latin-1 with a fixed length: longer text is cut, other characters become '?'.</summary>
        public static string Fit(string s, int max)
        {
            s = s ?? "";
            var chars = s.Select(c => c > 255 ? '?' : c).ToArray();
            var t = new string(chars);
            return t.Length > max ? t.Substring(0, max) : t;
        }

        /// <summary>The line under the dialog: "Time left: 4:12", or "No time limit" for Timeout := T#0S (timeoutMs 0).</summary>
        public static string TimeLimitText(long timeoutMs, TimeSpan left)
        {
            if (timeoutMs <= 0) return "No time limit - answer, or \"Abort test run\"";
            if (left < TimeSpan.Zero) left = TimeSpan.Zero;
            return "Time left: " + (left.TotalHours >= 1 ? left.ToString(@"h\:mm\:ss") : left.ToString(@"m\:ss"));
        }

        /// <summary>How long TcAgent waits for the dialog over the bridge: the time limit of the step plus 2 minutes; without
        /// a time limit (0) as long as the dialog is open (the PLC still ends the step when the operator goes away).</summary>
        public static int DialogWaitMs(long timeoutMs) => timeoutMs <= 0 ? int.MaxValue - 1 : (int)Math.Min(int.MaxValue - 1, timeoutMs + 120_000L);

        /// <summary>Why nobody can answer a manual step in this run, or null when a person can. confirmEnv/manualEnv are the
        /// values of TCAGENT_CONFIRM / TCAGENT_MANUAL; ideKnown = the run belongs to a Visual Studio (window, chat, --attach);
        /// dialogReady = the VS extension answered oil_ready (running, IDE visible).</summary>
        public static string OperatorUnavailable(string confirmEnv, string manualEnv, bool ideKnown, bool dialogReady)
        {
            bool Off(string v) => (v ?? "").Trim().ToLowerInvariant() is "off" or "0" or "false" or "no" or "skip";
            if (Off(manualEnv)) return "TCAGENT_MANUAL=off";
            if (Off(confirmEnv)) return "TCAGENT_CONFIRM=off (unattended run)";
            if (!ideKnown) return "no Visual Studio is connected (command line or pipeline)";
            if (!dialogReady) return "the TcAgent extension in Visual Studio cannot show the dialog (IDE hidden, extension not running or older than this TcAgent)";
            return null;
        }

        /// <summary>true when the instance path of the library FB (reflection 'instance-path', e.g.
        /// "MyPlc.PRG_TEST.fbSuite.Check.Client") lies in the TcUnit suite instance (e.g. "PRG_TEST.fbSuite").</summary>
        public static bool InSuite(string instancePath, string suiteInstance)
        {
            if (string.IsNullOrEmpty(instancePath) || string.IsNullOrEmpty(suiteInstance)) return false;
            var p = "." + instancePath.Trim() + ".";
            return p.IndexOf("." + suiteInstance.Trim() + ".", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static string Num(double d) => d.ToString("0.########", CultureInfo.InvariantCulture);

        /// <summary>Symbols an AI agent must not write over ads_write (or a runtime restore): the handshake and the state of
        /// the library's FBs - only a person answers a manual step. path = the symbol, types = the type names of the symbol
        /// and of every symbol above it (e.g. TcAgent.ManualCheckFB of an instance the path lies in).</summary>
        public static bool IsProtectedSymbol(string path, IEnumerable<string> types = null)
        {
            var p = (path ?? "").Trim();
            foreach (var g in GvlPrefixes)
                if (p.StartsWith(g, StringComparison.OrdinalIgnoreCase) || p.Equals(g.TrimEnd('.'), StringComparison.OrdinalIgnoreCase)) return true;
            if (p.IndexOf(".TcAgentManualQueue.", StringComparison.OrdinalIgnoreCase) >= 0 || p.EndsWith(".TcAgentManualQueue", StringComparison.OrdinalIgnoreCase)) return true;
            foreach (var t in types ?? Enumerable.Empty<string>())
            {
                var n = (t ?? "").Trim();
                int dot = n.LastIndexOf('.');
                var bare = dot >= 0 ? n.Substring(dot + 1) : n;
                if (bare.Equals("ManualCheckFB", StringComparison.OrdinalIgnoreCase) || bare.Equals("UserInputFB", StringComparison.OrdinalIgnoreCase) ||
                    bare.Equals("ManualClientFB", StringComparison.OrdinalIgnoreCase) || bare.Equals("ManualHandshake", StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
    }
}
