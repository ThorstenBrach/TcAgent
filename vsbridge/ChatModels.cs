// TcAgent Chat - model and reasoning-effort picker next to Send (internal#441).
//
// Only what the backend offers is shown; a backend without it hides the controls.
//   ACP backends   the session's config options (agentclientprotocol.com, "session config options"): the select options of the
//                  categories "model" and "thought_level" (reasoning effort). Changed with session/set_config_option; the agent
//                  answers with all options (a new model can bring other effort levels). Agents that only have the older
//                  "models" block (availableModels / currentModelId) get the model box and session/set_model.
//                  Options of other categories (mode, permissions) are never offered here.
//   Claude Code    (format claude-stream) the aliases of --model and the levels of --effort. A change restarts the session
//                  with --resume, so the conversation goes on.
// The choice applies from the next question and is remembered per backend as its default in chat-backends.json
// ("modelChoice": {"<backend>": {"model": "...", "effort": "..."}}); "" or a missing value = the backend's own default.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    public sealed partial class ChatControl
    {
        internal sealed class PickOption
        {
            public string Value, Name, Description, Group;
            public string Detail;       // right-aligned grey in the menu ("loaded · 16k context", "cloud") - only what the backend or server reports
            public string Short;        // the text on the button, when it differs from the menu (null: Name)
            public override string ToString() => Name;
        }

        sealed class PickState
        {
            public string ModelId, EffortId;                // config option ids (ACP); null = not offered
            public List<PickOption> Models = new List<PickOption>(), Efforts = new List<PickOption>();
            public string Model, Effort;                    // current values
            public bool LegacyModels;                       // only "models" + session/set_model
        }

        // flat text with a small arrow; a click opens a menu with the options, the current one ticked (ChatPicker below)
        readonly ChatPicker modelBox = new ChatPicker(220, "🤖", "Model"), effortBox = new ChatPicker(120, "🧠", "Thinking effort");
        bool pickFilling;
        PickState acpPick;                                  // the options of the open ACP session (null: not known yet)

        static readonly PickOption[] ClaudeModels =
        {
            new PickOption { Value = "", Name = "Default", Short = "Default", Description = "The model Claude Code uses without --model (its own settings)" },
            new PickOption { Value = "fable", Name = "Fable", Description = "--model fable" },
            new PickOption { Value = "opus", Name = "Opus", Description = "--model opus" },
            new PickOption { Value = "sonnet", Name = "Sonnet", Description = "--model sonnet" },
            new PickOption { Value = "haiku", Name = "Haiku", Description = "--model haiku" },
        };
        static readonly PickOption[] ClaudeEfforts =
        {
            new PickOption { Value = "", Name = "Default", Short = "Default", Description = "The effort Claude Code uses without --effort" },
            new PickOption { Value = "low", Name = "Low", Description = "--effort low" },
            new PickOption { Value = "medium", Name = "Medium", Description = "--effort medium" },
            new PickOption { Value = "high", Name = "High", Description = "--effort high" },
            new PickOption { Value = "xhigh", Name = "Extra high", Description = "--effort xhigh" },
            new PickOption { Value = "max", Name = "Max", Description = "--effort max" },
        };

        void InitPickers()
        {
            modelBox.Changed += () => { if (!pickFilling) PickChanged(true); };
            effortBox.Changed += () => { if (!pickFilling) PickChanged(false); };
            backendBox.SelectionChanged += (s, e) => { acpPick = sess != null && sess.Be == Current ? acpPick : null; FillPickers(); };
            FillPickers();
        }

        // ------------------------------------------------------------------ remembered choice (chat-backends.json "modelChoice")
        (string Model, string Effort) SavedChoice(Backend be)
        {
            try
            {
                if (be == null || !File.Exists(SettingsFile)) return (null, null);
                var js = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsFile));
                if (js.TryGetValue("modelChoice", out var mc) && mc is Dictionary<string, object> all && all.TryGetValue(be.Key, out var c) && c is Dictionary<string, object> d)
                    return (d.TryGetValue("model", out var m) ? m as string : null, d.TryGetValue("effort", out var e) ? e as string : null);
            }
            catch { }
            return (null, null);
        }

        void SaveChoice(Backend be, string model, string effort)
        {
            try
            {
                if (be == null || !File.Exists(SettingsFile)) return;     // setup-clients.ps1 writes the full template later
                var ser = new JavaScriptSerializer();
                var js = ser.Deserialize<Dictionary<string, object>>(File.ReadAllText(SettingsFile));
                var all = js.TryGetValue("modelChoice", out var mc) && mc is Dictionary<string, object> d ? d : new Dictionary<string, object>();
                var entry = new Dictionary<string, object>();
                if (!string.IsNullOrEmpty(model)) entry["model"] = model;
                if (!string.IsNullOrEmpty(effort)) entry["effort"] = effort;
                if (entry.Count == 0) all.Remove(be.Key); else all[be.Key] = entry;
                if (all.Count == 0) js.Remove("modelChoice"); else js["modelChoice"] = all;
                File.WriteAllText(SettingsFile, Indent(ser.Serialize(js)), new UTF8Encoding(false));
                settingsStamp = File.GetLastWriteTimeUtc(SettingsFile);     // our own change - nothing to reload
            }
            catch (Exception ex) { status.Text = "Could not remember the model: " + ex.Message; }
        }

        // ------------------------------------------------------------------ the controls
        void FillPickers()
        {
            var be = Current;
            List<PickOption> models = null, efforts = null; string model = null, effort = null;
            modelBox.BeforeOpen = null;
            if (be != null && be.Format == "claude-stream" && IsPersistent(be) && !HasArg(be, "--model") && !HasArg(be, "--effort"))
            {
                var (m, e) = SavedChoice(be);
                models = ClaudeModels.ToList(); efforts = ClaudeEfforts.ToList();
                model = m ?? ""; effort = e ?? "";
            }
            else if (IsAcp(be) && acpPick != null)
            {
                models = acpPick.ModelId != null || acpPick.LegacyModels ? acpPick.Models : null; model = acpPick.Model;
                if (IsOpenCode(be)) models = LocalFirst(models);
                modelBox.BeforeOpen = IsOpenCode(be) && models != null ? (Func<Task>)(() => LocalDetails(models)) : null;
                efforts = acpPick.EffortId != null ? acpPick.Efforts : null; effort = acpPick.Effort;
            }
            pickFilling = true;
            try
            {
                modelBox.Set(models, model, "Model for the next question" + (be?.Format == "claude-stream" ? " (Claude Code --model)" : ""), "Model");
                effortBox.Set(efforts, effort, "Reasoning effort for the next question" + (be?.Format == "claude-stream" ? " (Claude Code --effort)" : ""), "Reasoning effort");
            }
            finally { pickFilling = false; }
        }

        static bool HasArg(Backend be, string arg) => (" " + (be.Args ?? "") + " ").Contains(" " + arg + " ");

        static string Picked(ChatPicker box) => box.Selected?.Value;

        async void PickChanged(bool model)
        {
            var be = Current;
            if (be == null) return;
            var value = Picked(model ? modelBox : effortBox);
            if (be.Format == "claude-stream")
            {
                SaveChoice(be, Picked(modelBox), Picked(effortBox));
                // the running session keeps its arguments: start it again with --resume, so the conversation goes on
                if (sess != null && sess.Be == be && !sess.Exited)
                {
                    if (busy) { status.Text = "The new " + (model ? "model" : "effort") + " applies from the next question."; RestartAfterTurn = true; return; }
                    RestartForPick(be);
                }
                status.Text = (model ? "Model: " : "Effort: ") + (model ? modelBox : effortBox).Selected?.Name + " - from the next question.";
                return;
            }
            if (!IsAcp(be) || acpPick == null) return;
            SaveChoice(be, acpPick.ModelId != null || acpPick.LegacyModels ? Picked(modelBox) : null, acpPick.EffortId != null ? Picked(effortBox) : null);
            var s = sess;
            if (s == null || s.Exited || s.Be != be || s.Acp?.SessionId == null) return;     // applied when the session opens
            try { await AcpApplyPick(s, model, value); status.Text = (model ? "Model: " : "Effort: ") + (model ? modelBox : effortBox).Selected?.Name + " - from the next question."; }
            catch (Exception ex) { status.Text = $"{ShortName(be.Name)} did not take the {(model ? "model" : "effort")}: {ex.Message}"; FillPickers(); }
        }

        bool RestartAfterTurn;

        /// <summary>Claude Code: the session ends and starts again with --resume of its own session id and the new arguments.</summary>
        void RestartForPick(Backend be)
        {
            string id;
            lock (writesLock) id = agentSessionBackend == be.Key ? agentSession : null;
            KillSession();
            if (id != null) resumeSession = id;
            if (IsVisible) WarmUp();
        }

        /// <summary>After a turn: a model/effort change made while it ran restarts the Claude session now.</summary>
        void PickAfterTurn()
        {
            if (!RestartAfterTurn) return;
            RestartAfterTurn = false;
            var be = Current;
            if (be != null && be.Format == "claude-stream" && sess != null && sess.Be == be) RestartForPick(be);
        }

        /// <summary>The --model / --effort arguments of the Claude backend from the remembered choice.</summary>
        string PickArgs(Backend be)
        {
            if (be == null || be.Format != "claude-stream" || !IsPersistent(be) || HasArg(be, "--model") || HasArg(be, "--effort")) return "";
            var (m, e) = SavedChoice(be);
            var a = "";
            if (!string.IsNullOrEmpty(m) && ClaudeModels.Any(x => x.Value == m)) a += " --model " + m;
            if (!string.IsNullOrEmpty(e) && ClaudeEfforts.Any(x => x.Value == e)) a += " --effort " + e;
            return a;
        }

        // ------------------------------------------------------------------ ACP
        /// <summary>Reads configOptions (and the older "models" block) of a session/new, session/load or set_config_option result,
        /// or of a config_option_update; null when the agent offers neither.</summary>
        static PickState ParsePick(Dictionary<string, object> r, PickState old = null)
        {
            if (r == null) return old;
            var st = new PickState();
            if (r.TryGetValue("configOptions", out var co) && co is IEnumerable list)
                foreach (var o in list.OfType<Dictionary<string, object>>())
                {
                    var cat = o.TryGetValue("category", out var c) ? c as string : null;
                    var type = o.TryGetValue("type", out var t) ? t as string : null;
                    if (type != "select" || (cat != "model" && cat != "thought_level")) continue;
                    var id = o.TryGetValue("id", out var i) ? i as string : null;
                    var cur = o.TryGetValue("currentValue", out var cv) ? cv as string : null;
                    var opts = Options(o.TryGetValue("options", out var op) ? op as IEnumerable : null);
                    if (id == null || opts.Count == 0) continue;
                    if (cat == "model" && st.ModelId == null) { st.ModelId = id; st.Models = opts; st.Model = cur; }
                    else if (cat == "thought_level" && st.EffortId == null) { st.EffortId = id; st.Efforts = opts; st.Effort = cur; }
                }
            if (st.ModelId == null && r.TryGetValue("models", out var mo) && mo is Dictionary<string, object> models && models.TryGetValue("availableModels", out var am) && am is IEnumerable al)
            {
                st.LegacyModels = true;
                st.Models = al.OfType<Dictionary<string, object>>().Select(m => new PickOption
                {
                    Value = m.TryGetValue("modelId", out var v) ? v as string : null, Name = m.TryGetValue("name", out var n) ? n as string : null,
                    Description = m.TryGetValue("description", out var d) ? d as string : null
                }).Where(m => m.Value != null).ToList();
                foreach (var m in st.Models) m.Name = m.Name ?? m.Value;
                st.Model = models.TryGetValue("currentModelId", out var cm) ? cm as string : null;
            }
            if (st.ModelId == null && !st.LegacyModels && st.EffortId == null) return old;
            return st;
        }

        // flat options or groups of options
        static List<PickOption> Options(IEnumerable items)
        {
            var list = new List<PickOption>();
            foreach (var o in (items ?? new object[0]).OfType<Dictionary<string, object>>())
            {
                if (o.ContainsKey("group") && o.TryGetValue("options", out var inner) && inner is IEnumerable ie) { list.AddRange(Options(ie)); continue; }
                var v = o.TryGetValue("value", out var vv) ? vv as string : null;
                if (v == null) continue;
                list.Add(new PickOption { Value = v, Name = (o.TryGetValue("name", out var n) ? n as string : null) ?? v, Description = o.TryGetValue("description", out var d) ? d as string : null });
            }
            return list;
        }

        /// <summary>After session/new or session/load: show the options and apply the remembered choice if it differs.</summary>
        async Task AcpPickOpened(Session s, Dictionary<string, object> result)
        {
            var st = ParsePick(result);
            await Dispatcher.InvokeAsync(() => { if (sess == s || sess == null) { acpPick = st; if (Current == s.Be) FillPickers(); } });
            if (st == null) return;
            var (m, e) = SavedChoice(s.Be);
            try
            {
                if (!string.IsNullOrEmpty(m) && m != st.Model && st.Models.Any(x => x.Value == m)) await AcpApplyPick(s, true, m);
                var now = acpPick ?? st;
                if (!string.IsNullOrEmpty(e) && now.EffortId != null && e != now.Effort && now.Efforts.Any(x => x.Value == e)) await AcpApplyPick(s, false, e);
            }
            catch (Exception ex) { BridgePackage.Instance?.LogLine("Chat: remembered model/effort not taken - " + ex.Message); }
        }

        async Task AcpApplyPick(Session s, bool model, string value)
        {
            var st = acpPick;
            if (st == null || value == null) return;
            Dictionary<string, object> r;
            if (model && st.ModelId == null && st.LegacyModels)
            {
                await AcpCall(s, "session/set_model", new Dictionary<string, object> { ["sessionId"] = s.Acp.SessionId, ["modelId"] = value });
                st.Model = value;
                return;
            }
            var id = model ? st.ModelId : st.EffortId;
            if (id == null) return;
            r = await AcpCall(s, "session/set_config_option", new Dictionary<string, object> { ["sessionId"] = s.Acp.SessionId, ["configId"] = id, ["value"] = value });
            AcpPickUpdate(s, r);
        }

        /// <summary>A set_config_option answer or a config_option_update notification: all options with their current values.</summary>
        void AcpPickUpdate(Session s, Dictionary<string, object> r)
        {
            var st = ParsePick(r, null);
            if (st == null) return;
            Dispatcher.BeginInvoke(new Action(() => { if (sess != s) return; acpPick = st; if (Current == s.Be) FillPickers(); }));
        }
    }

    /// <summary>A choice in the input row of the chat, in the look of the input row of current IDE chats: the current value as
    /// flat text with a small arrow; a click opens a menu with the options (group headings, the current one ticked).</summary>
    sealed class ChatPicker : Button
    {
        readonly TextBlock label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
        List<ChatControl.PickOption> options = new List<ChatControl.PickOption>();
        string heading;
        public ChatControl.PickOption Selected { get; private set; }
        public event Action Changed;
        /// <summary>Runs before the menu opens (at most 1.5 s), e.g. to read the details of the models from a local server.</summary>
        public Func<Task> BeforeOpen;
        bool opening;

        // the symbol says what the text is the value of ("Default" of the model or of the effort), the tooltip says it in words
        readonly string kind;
        string note;

        public ChatPicker(double maxWidth, string symbol, string kind) : this(maxWidth, new TextBlock { Text = symbol }, kind) { }

        public ChatPicker(double maxWidth, FrameworkElement symbol, string kind)
        {
            this.kind = kind;
            Template = TcUnitControl.FlatButton;
            Focusable = false;
            Padding = new Thickness(5, 1, 3, 1);
            Margin = new Thickness(0, 0, 2, 0);
            VerticalAlignment = VerticalAlignment.Center;
            Visibility = Visibility.Collapsed;
            label.MaxWidth = maxWidth;
            var arrow = new TextBlock { Text = "\uE70D", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 8, Margin = new Thickness(4, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center, Opacity = 0.75 };
            var sp = new StackPanel { Orientation = Orientation.Horizontal };
            symbol.Margin = new Thickness(0, 0, 4, 0);
            symbol.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(symbol);
            sp.Children.Add(label); sp.Children.Add(arrow);
            System.Windows.Automation.AutomationProperties.SetName(this, kind);
            Content = sp;
            SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            Click += (s, e) => Open();
        }

        /// <summary>Shows the options (hidden with fewer than two); fires no Changed.</summary>
        public void Set(List<ChatControl.PickOption> list, string current, string tip, string menuHeading)
        {
            options = (list ?? new List<ChatControl.PickOption>()).GroupBy(o => o.Value).Select(g => g.First()).ToList();
            heading = menuHeading;
            if (options.Count < 2) { Visibility = Visibility.Collapsed; Selected = null; return; }
            Selected = options.FirstOrDefault(o => o.Value == (current ?? "")) ?? options[0];
            note = tip;
            ShowSelected();
            Visibility = Visibility.Visible;
        }

        void ShowSelected()
        {
            label.Text = Selected.Short ?? Selected.Name;
            ToolTip = kind + ": " + (Selected.Value == "" ? "the default of the CLI" : Selected.Name) + "\n" + note;
        }

        async void Open()
        {
            if (opening) return;
            if (BeforeOpen != null)
            {
                opening = true;
                try { var t = BeforeOpen(); await Task.WhenAny(t, Task.Delay(1500)); }
                catch { }
                finally { opening = false; }
            }
            var menu = new ContextMenu { PlacementTarget = this, Placement = PlacementMode.Top };
            // headings: small, semibold, in capitals, not clickable (the menu's first one with a line under it)
            MenuItem Heading(string text)
            {
                var t = new TextBlock { Text = text.ToUpperInvariant(), FontSize = 10.5, FontWeight = FontWeights.SemiBold, Opacity = 0.65, Margin = new Thickness(-2, 2, 0, 1) };
                return new MenuItem { Header = t, IsEnabled = false, IsHitTestVisible = false, Focusable = false };
            }
            if (heading != null) { menu.Items.Add(Heading(heading)); menu.Items.Add(new Separator()); }
            string group = null;
            foreach (var o in options)
            {
                if (o.Group != group)
                {
                    if (menu.Items.Count > 0 && !(menu.Items[menu.Items.Count - 1] is Separator)) menu.Items.Add(new Separator());
                    group = o.Group;
                    if (group != null) menu.Items.Add(Heading(group));
                }
                // the details right-aligned and grey, in the column of the shortcut keys
                var mi = new MenuItem { Header = o.Name, IsCheckable = true, Padding = new Thickness(2, 3, 2, 3), IsChecked = o == Selected, InputGestureText = o.Detail ?? "",
                                        ToolTip = string.IsNullOrEmpty(o.Description) || o.Description == o.Name ? null : o.Description };
                var pick = o;
                mi.Click += (s, e) =>
                {
                    if (pick == Selected) return;
                    Selected = pick; ShowSelected();
                    Changed?.Invoke();
                };
                menu.Items.Add(mi);
            }
            menu.IsOpen = true;
        }
    }
}
