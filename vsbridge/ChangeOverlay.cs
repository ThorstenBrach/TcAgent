// Review of agent changes directly in the TwinCAT ST editor (TcAgent-internal#434, stage 2 spike): an overlay over the
// editor's text area tints the lines an agent changed (green; orange = conflict), marks removed lines, and puts Keep / Undo
// at each block - the way VS Code shows agent edits. The TwinCAT editor (_3S SynEdControl, WinForms) cannot hold such
// elements itself, so two borderless windows follow it: one click-through window for the tints, one for the buttons
// (transparent pixels let the mouse through to the editor). Geometry from the editor (verified by the probe of
// 2026-11): SynEdControl.FirstLine (first visible screen line), VisibleLineCount, FindScreenLineByOffset (folding),
// TextArea.LineHeight; the text of each half from SynEdControl.Text.
//
// Data: `TcAgent.exe changes list` (src/CliChanges.cs) for the open solution, read again when <solution>\.tcagent\changes
// changes. Keep marks a block reviewed (files only); Undo reverts it through `changes revert --attach <this IDE>` and runs
// tc_check. Only the active editor gets an overlay. TCAGENT_CHANGES_OVERLAY=0 switches it off.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Rectangle = System.Windows.Shapes.Rectangle;
using System.Windows.Threading;
using Microsoft.VisualStudio.Shell;
using Microsoft.VisualStudio.Shell.Interop;

namespace TcAgentBridge
{
    public sealed partial class BridgePackage
    {
        ChangeOverlay changeOverlay;

        /// <summary>The open agent changes after each read: (objects, open blocks, solution). UI thread. The chat bar listens (ChatChangesBar.cs).</summary>
        internal static event Action<int, int, string> ChangesUpdated;
        internal static int ChangedObjects, OpenChanges;
        internal static string ChangesSolution;

        /// <summary>Started once from InitializeAsync (UI thread, idle).</summary>
        void StartChangeOverlay()
        {
            if (Environment.GetEnvironmentVariable("TCAGENT_CHANGES_OVERLAY") == "0" || Environment.GetEnvironmentVariable("TCAGENT_CHANGES") == "0") return;
            try { changeOverlay = new ChangeOverlay(this); }
            catch (Exception ex) { Log("Change overlay: " + ex.Message); }
        }

        sealed class ChangeOverlay
        {
            readonly BridgePackage pkg;
            readonly DispatcherTimer timer;
            readonly Layer[] layers = new Layer[2];
            string sln, watchedDir;
            FileSystemWatcher watcher;
            volatile bool dirty = true, loading;
            DateTime nextSolutionCheck;
            List<Dictionary<string, object>> objects = new List<Dictionary<string, object>>();
            bool busy;                                   // a Keep/Undo runs
            internal readonly HashSet<string> alt = new HashSet<string>();   // blocks shown as "Alt" (path|block id)
            string lastError;

            public ChangeOverlay(BridgePackage p)
            {
                pkg = p;
                layers[0] = new Layer(this, "decl");
                layers[1] = new Layer(this, "impl");
                timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(120) };
                timer.Tick += (s, e) => { try { Tick(); } catch (Exception ex) { if (ex.Message != lastError) pkg.Log("Change overlay: " + ex); lastError = ex.Message; HideAll(); } };
                timer.Start();
                pkg.Log("Change overlay started");
            }

            void HideAll() { foreach (var l in layers) l.Hide(); }

            string lastTrace, lastEditors;
            int lastCount = -1, shownCount = -1;
            /// <summary>Logs a state of the overlay once when it changes (bridge.log) - to see why nothing is shown.</summary>
            void Trace(string state) { if (state != lastTrace) { lastTrace = state; pkg.Log("Change overlay: " + state); } }

            void Tick()
            {
                if (DateTime.Now >= nextSolutionCheck)
                {
                    nextSolutionCheck = DateTime.Now.AddSeconds(2);
                    var s = TcUnitControl.SolutionPath();
                    if (!string.Equals(s, sln, StringComparison.OrdinalIgnoreCase)) { sln = s; dirty = true; shownCount = -1; objects = new List<Dictionary<string, object>>(); }
                    Watch();
                }
                if (dirty && !loading && !string.IsNullOrEmpty(sln)) Load();
                if (objects.Count == 0) { HideAll(); return; }

                // the active TwinCAT editor and its object
                // the same route as the inline completion and the formatter: DocView of the active document frame > EditorView
                var dv = ActiveDocView(out _);
                var view = SafeGet(dv, "EditorView") ?? dv;
                if (SafeGet(view, "ImplementationEditorView") == null && SafeGet(view, "InterfaceEditorView") == null)
                    view = SafeGet(SafeGet(pkg.EnvProp("Engine"), "Frame"), "ActiveView");   // the route of the first version (needs the editor focused)
                var caption = ActiveCaption();
                var entry = view == null || caption == null ? null : Match(caption);
                Trace(objects.Count == 0 ? "no open changes" : view == null ? "no TwinCAT editor active" : entry == null ? $"no change for '{caption}'" : $"overlay for '{caption}'");
                if (entry == null) { HideAll(); return; }
                var parts = new[] { "InterfaceEditorView", "ImplementationEditorView" };
                var syns = new System.Windows.Forms.Control[2];
                for (int i = 0; i < 2; i++) syns[i] = Syn(SafeGet(view, parts[i]) as System.Windows.Forms.Control);
                // DUT, GVL, action, transition: one text editor without the two halves - it gets the part the change has
                // (a new enum showed the buttons in the window but nothing in the editor - Thorsten 2026-12-20)
                if (syns[0] == null && syns[1] == null && SafeCall(dv, "GetActiveSynEdControl", SafeGet(dv, "EditorView")) is System.Windows.Forms.Control only)
                {
                    bool decl = entry.TryGetValue("blocks", out var bl) && bl is object[] ba &&
                                ba.OfType<Dictionary<string, object>>().Any(x => Str(x, "part") == "decl") &&
                                !ba.OfType<Dictionary<string, object>>().Any(x => Str(x, "part") == "impl");
                    syns[decl ? 0 : 1] = only;
                }
                var editors = $"editors for '{caption}': decl={(syns[0] != null ? syns[0].GetType().Name : "-")} impl={(syns[1] != null ? syns[1].GetType().Name : "-")} view={view?.GetType().Name}";
                if (editors != lastEditors) { lastEditors = editors; pkg.Log("Change overlay: " + editors); }
                for (int i = 0; i < 2; i++) layers[i].Update(syns[i], entry);
            }

            // ------------------------------------------------------------ data

            void Watch()
            {
                var dir = string.IsNullOrEmpty(sln) ? null : Path.Combine(Path.GetDirectoryName(sln) ?? "", ".tcagent", "changes");
                if (dir == watchedDir && (watcher != null || dir == null)) return;
                watcher?.Dispose(); watcher = null; watchedDir = dir;
                if (dir == null) return;
                try
                {
                    Directory.CreateDirectory(dir);
                    watcher = new FileSystemWatcher(dir) { IncludeSubdirectories = true, NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.DirectoryName };
                    FileSystemEventHandler h = (s, e) => { if (!e.FullPath.EndsWith(".tmp", StringComparison.OrdinalIgnoreCase)) dirty = true; };
                    watcher.Changed += h; watcher.Created += h; watcher.Deleted += h; watcher.Renamed += (s, e) => dirty = true;
                    watcher.EnableRaisingEvents = true;
                }
                catch (Exception ex) { pkg.Log("Change overlay: watcher " + ex.Message); watchedDir = null; }
            }

            void Load()
            {
                loading = true; dirty = false;
                var solution = sln;
                System.Threading.Tasks.Task.Run(() =>
                {
                    List<Dictionary<string, object>> list = null;
                    try
                    {
                        var (code, output) = RunCli($"changes list --solution \"{solution}\"", 20000);
                        var root = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(output) as Dictionary<string, object>;
                        list = new List<Dictionary<string, object>>();
                        if (root != null && root.TryGetValue("groups", out var g) && g is object[] groups)
                            foreach (var grp in groups.OfType<Dictionary<string, object>>())
                                if (grp.TryGetValue("objects", out var o) && o is object[] objs)
                                    list.AddRange(objs.OfType<Dictionary<string, object>>());
                    }
                    catch (Exception ex) { pkg.Log("Change overlay: list " + ex.Message); }
                    if (list != null && list.Count != lastCount) { lastCount = list.Count; pkg.Log($"Change overlay: {list.Count} changed object(s) in {solution}"); }
                    pkg.ui?.BeginInvoke(new Action(() =>
                    {
                        if (list != null && solution == sln)
                        {
                            // the overview: the window TcAgent Changes opens by itself (without taking the focus) when an agent
                            // changed one more object than before - not for the changes that were already open at the start
                            if (shownCount >= 0 && list.Count > shownCount && Environment.GetEnvironmentVariable("TCAGENT_CHANGES_WINDOW") != "0")
                                try { pkg.ShowChanges(false); } catch (Exception ex) { pkg.Log("Changes window: " + ex.Message); }
                            shownCount = list.Count;
                            objects = list;
                            ChangedObjects = list.Select(o => (Str(o, "path") ?? "").ToLowerInvariant()).Distinct().Count(); OpenChanges = list.Sum(o => Int(o, "open")); ChangesSolution = sln;
                            try { ChangesUpdated?.Invoke(ChangedObjects, OpenChanges, sln); } catch (Exception ex) { pkg.Log("Changes bar: " + ex.Message); }
                        }
                        loading = false;
                    }));
                });
            }

            static (int code, string output) RunCli(string args, int timeoutMs)
            {
                var exe = TcUnitControl.TcAgentExe() ?? throw new Exception("TcAgent.exe not found");
                var psi = new ProcessStartInfo(exe, args)
                {
                    UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, RedirectStandardInput = true,
                    StandardOutputEncoding = Encoding.UTF8,
                };
                using (var p = Process.Start(psi))
                {
                    p.StandardInput.Close();
                    var outTask = p.StandardOutput.ReadToEndAsync();
                    p.StandardError.ReadToEndAsync();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } throw new Exception("TcAgent.exe " + args.Split(' ')[0] + " did not answer"); }
                    return (p.ExitCode, outTask.Result);
                }
            }

            /// <summary>The changed object shown in the editor with this caption ("FB_X", "FB_X.Method"), or null.</summary>
            Dictionary<string, object> Match(string caption)
            {
                var c = caption.TrimEnd('*', ' ');
                var cut = c.IndexOf(" [", StringComparison.Ordinal); if (cut > 0) c = c.Substring(0, cut);
                cut = c.IndexOf(" (", StringComparison.Ordinal); if (cut > 0) c = c.Substring(0, cut);
                foreach (var o in objects)
                {
                    var path = Str(o, "path") ?? "";
                    var segs = path.Split('^');
                    var last = segs.Last();
                    var two = segs.Length >= 2 ? segs[segs.Length - 2] + "." + last : last;
                    if (string.Equals(c, last, StringComparison.OrdinalIgnoreCase) || string.Equals(c, two, StringComparison.OrdinalIgnoreCase)) return o;
                }
                return null;
            }

            static string ActiveCaption()
            {
                try
                {
                    var mon = (IVsMonitorSelection)Package.GetGlobalService(typeof(SVsShellMonitorSelection));
                    mon.GetCurrentElementValue(2 /* SEID_DocumentFrame */, out object fo);
                    if (fo is IVsWindowFrame frame) { frame.GetProperty((int)__VSFPROPID.VSFPROPID_Caption, out object cap); return cap?.ToString(); }
                }
                catch { }
                return null;
            }

            static System.Windows.Forms.Control Syn(System.Windows.Forms.Control ctl)
            {
                if (ctl == null) return null;
                return ctl.GetType().Name.IndexOf("SynEd", StringComparison.Ordinal) >= 0 ? ctl
                     : Descendants(ctl).FirstOrDefault(c => c.GetType().Name.IndexOf("SynEd", StringComparison.Ordinal) >= 0);
            }

            // ------------------------------------------------------------ actions

            internal async void Decide(Dictionary<string, object> entry, string blockId, bool keep)
            {
                if (busy) return;
                busy = true;
                try
                {
                    var path = Str(entry, "path"); var group = Str(entry, "group");
                    var pid = Process.GetCurrentProcess().Id;
                    var args = keep
                        ? $"changes keep --solution \"{sln}\" --path \"{path}\" --block {blockId} --group {group}"
                        : $"changes revert --no-check --attach {pid} --path \"{path}\" --block {blockId} --group {group}";
                    pkg.Notify(keep ? "TcAgent: keeping the change …" : "TcAgent: undoing the change …");
                    var (code, output) = await System.Threading.Tasks.Task.Run(() => RunCli(args, 180000));
                    var r = new JavaScriptSerializer().DeserializeObject(output) as Dictionary<string, object>;
                    var text = Str(r, "text") ?? output;
                    var check = Str(r, "check");
                    if (code != 0 || (r != null && r.TryGetValue("ok", out var ok) && ok is bool b && !b))
                        MessageBox.Show(text, "TcAgent Changes", MessageBoxButton.OK, MessageBoxImage.Warning);
                    else pkg.Notify("TcAgent: " + text + (check != null ? "  ·  " + FirstLine(check) : ""));
                }
                catch (Exception ex) { MessageBox.Show(ex.Message, "TcAgent Changes", MessageBoxButton.OK, MessageBoxImage.Error); }
                finally { busy = false; dirty = true; }
            }

            static string FirstLine(string s) { var i = s.IndexOf('\n'); return i < 0 ? s : s.Substring(0, i); }

            // ------------------------------------------------------------ one half of the editor

            sealed class Layer
            {
                readonly ChangeOverlay owner;
                readonly string part;
                OverlayWindow tint, buttons;
                string lastKey;

                public Layer(ChangeOverlay o, string part) { owner = o; this.part = part; }

                public void Hide() { tint?.Hide(); buttons?.Hide(); lastKey = null; }
                DateTime nextGeometryLog;

                public void Update(System.Windows.Forms.Control syn, Dictionary<string, object> entry)
                {
                    var blocks = Blocks(entry);
                    var area = syn == null ? null : SafeGet(syn, "TextArea") as System.Windows.Forms.Control;
                    if (blocks.Count == 0 || area == null || area.IsDisposed || !area.IsHandleCreated || !area.Visible || !Visible(area)) { Hide(); return; }

                    var text = SafeGet(syn, "Text") as string ?? "";
                    int first = SafeGet(syn, "FirstLine") is int f ? f : 0;
                    int lh = SafeGet(area, "LineHeight") is int h && h > 0 ? h : area.Font.Height;
                    var rect = area.RectangleToScreen(area.ClientRectangle);
                    var key = $"{rect}|{first}|{lh}|{text.GetHashCode()}|{string.Join(",", blocks.Select(b => Str(b, "id") + Str(b, "state")))}|{owner.busy}";
                    if (key == lastKey && tint != null && tint.IsVisible) return;
                    lastKey = key;

                    var nl = text.Contains("\r\n") ? 2 : 1;
                    var lines = text.Replace("\r\n", "\n").Split('\n');
                    var offsets = new int[lines.Length + 1];
                    for (int i = 0; i < lines.Length; i++) offsets[i + 1] = offsets[i] + lines[i].Length + nl;
                    var find = syn.GetType().GetMethod("FindScreenLineByOffset", new[] { typeof(int) });
                    int Screen(int line)
                    {
                        int screen = line;
                        if (find != null) try { screen = (int)find.Invoke(syn, new object[] { offsets[Math.Min(line, lines.Length)] }); } catch { }
                        return screen;
                    }
                    // the physical line at the top of the editor, from the text under its top left corner: FindScreenLineByOffset counts
                    // from there in the editor seen in the IDE, not from FirstLine - with FirstLine the green ended half-way after
                    // scrolling (Thorsten 2026-12-20). FirstLine stays the fallback.
                    int topLine = -1;
                    try
                    {
                        var xy2off = syn.GetType().GetMethod("XYToOffset", new[] { typeof(int), typeof(int) });
                        if (xy2off != null && xy2off.Invoke(syn, new object[] { 40, lh / 2 }) is int topOff && topOff >= 0)
                        {
                            topLine = Array.BinarySearch(offsets, topOff);
                            if (topLine < 0) topLine = ~topLine - 1;
                            topLine = Math.Max(0, Math.Min(topLine, lines.Length - 1));
                        }
                    }
                    catch { }
                    int origin = topLine >= 0 ? Screen(topLine) : first;
                    if (DateTime.Now > nextGeometryLog)
                    {
                        nextGeometryLog = DateTime.Now.AddSeconds(3);
                        owner.pkg.Log($"Change overlay geometry: first={first} topLine={topLine} origin={origin} screen(0)={Screen(0)} screen(top)={(topLine >= 0 ? Screen(topLine) : -9)} lh={lh} h={rect.Height}");
                    }
                    int Y(int line) => (Screen(line) - origin) * lh;     // pixel top of a physical line, relative to the area

                    tint = tint ?? new OverlayWindow(clickThrough: true);
                    buttons = buttons ?? new OverlayWindow(clickThrough: false);
                    tint.Place(rect); buttons.Place(rect);
                    var scale = tint.Scale;
                    tint.Canvas.Children.Clear(); buttons.Canvas.Children.Clear();
                    double W = rect.Width / scale;

                    // the editor's font and where its text starts (column 0), for the old code shown in place ("Alt")
                    var font = area.Font;
                    float areaDpi = 96; try { using (var gr = area.CreateGraphics()) areaDpi = gr.DpiY; } catch { }
                    double fontPx = font.SizeInPoints * areaDpi / 72.0 / scale;
                    var toXY = syn.GetType().GetMethods().FirstOrDefault(m => m.Name == "OffsetToXY" && m.GetParameters().Length == 1);
                    double TextX(int line)
                    {
                        try
                        {
                            var xy = toXY?.Invoke(syn, new object[] { offsets[Math.Min(line, lines.Length)] });
                            if (xy is System.Drawing.Point dp) return dp.X / scale;
                            if (SafeGet(xy, "X") is int xx) return xx / scale;
                        }
                        catch { }
                        return 30;
                    }

                    foreach (var b in blocks)
                    {
                        var state = Str(b, "state");
                        var newLines = Arr(b, "new"); var oldLines = Arr(b, "old");
                        int at = Locate(lines, newLines, Str(b, "before"), Int(b, "newStart") - 1);
                        if (at < 0) continue;                              // not found as the agent left it (edited meanwhile)
                        int top, bottom;
                        if (newLines.Count == 0) top = bottom = Y(at);
                        else
                        {
                            // FindScreenLineByOffset is only reliable for lines on screen: off-screen lines give -1 or a stale
                            // value (a new object, one long block: no green at all, then green that stopped half-way after
                            // scrolling - Thorsten 2026-12-20). So span the block from its lines that are on screen and run
                            // it to the editor's edge when its first/last line lies beyond.
                            int last = at + newLines.Count - 1, minY = int.MaxValue, maxY = int.MinValue, minL = -1, maxL = -1;
                            for (int l = at; l <= last && l < lines.Length; l++)
                            {
                                int y = Y(l);
                                if (y < 0 || y >= rect.Height) continue;
                                if (y < minY) { minY = y; minL = l; }
                                if (y > maxY) { maxY = y; maxL = l; }
                            }
                            if (minL < 0) continue;                        // no line of the block on screen
                            top = minY - (minL - at) * lh;                 // lines above/below the view counted unfolded
                            bottom = Math.Min(maxY + (last - maxL + 1) * lh, (int)rect.Height + lh);
                        }
                        if (bottom < 0 || top > rect.Height) continue;
                        bool conflict = state == "conflict";
                        var id = Str(b, "id");
                        var altKey = Str(current, "path") + "|" + id;
                        bool alt = owner.alt.Contains(altKey) && Arr(b, "old").Count > 0;
                        var color = conflict ? Color.FromArgb(70, 230, 140, 0) : Color.FromArgb(55, 60, 180, 75);
                        if (!alt)
                        {
                            // "Neu": the agent's lines green (orange: edited after the agent), a thin red line where lines went away
                            if (newLines.Count > 0)
                            {
                                var r = new Rectangle { Width = W, Height = (bottom - top) / scale, Fill = new SolidColorBrush(color) };
                                Canvas.SetLeft(r, 0); Canvas.SetTop(r, top / scale); tint.Canvas.Children.Add(r);
                                var bar = new Rectangle { Width = 3, Height = (bottom - top) / scale, Fill = new SolidColorBrush(conflict ? Color.FromRgb(230, 140, 0) : Color.FromRgb(60, 170, 75)) };
                                Canvas.SetLeft(bar, 0); Canvas.SetTop(bar, top / scale); tint.Canvas.Children.Add(bar);
                            }
                            else
                            {
                                var mark = new Rectangle { Width = W, Height = 2, Fill = new SolidColorBrush(Color.FromArgb(200, 210, 60, 50)) };
                                Canvas.SetLeft(mark, 0); Canvas.SetTop(mark, Math.Max(0, top / scale - 1)); tint.Canvas.Children.Add(mark);
                            }
                        }
                        else
                        {
                            // "Alt": the lines before the agent's change at the same place, red, over the block (only shown - nothing
                            // changes in the project); as many lines as the longer of the two
                            int rows = Math.Max(Math.Max(oldLines.Count, newLines.Count), 1);
                            var panel = new Canvas { Width = W, Height = rows * lh / scale, Background = new SolidColorBrush(Color.FromRgb(253, 232, 230)), ClipToBounds = true,
                                                     ToolTip = T("Before the agent's change - only shown. ✕ Reject brings it back into the project.",
                                                                 "Vor der Änderung des Agents - nur angezeigt. ✕ Ablehnen holt es ins Projekt zurück.") };
                            var redBar = new Rectangle { Width = 3, Height = panel.Height, Fill = new SolidColorBrush(Color.FromRgb(210, 60, 50)) };
                            panel.Children.Add(redBar);
                            double x0 = TextX(at);
                            var shown = oldLines.Count > 0 ? oldLines : new List<string> { T("(nothing here before - the agent added these lines)", "(vorher stand hier nichts - der Agent hat die Zeilen eingefügt)") };
                            for (int i = 0; i < shown.Count && i < rows; i++)
                            {
                                var tb = new TextBlock
                                {
                                    Text = shown[i].Replace("\t", "    "), FontFamily = new FontFamily(font.Name), FontSize = fontPx,
                                    Foreground = new SolidColorBrush(oldLines.Count > 0 ? Color.FromRgb(140, 25, 20) : Color.FromRgb(150, 110, 110)),
                                    FontStyle = oldLines.Count > 0 ? FontStyles.Normal : FontStyles.Italic,
                                };
                                Canvas.SetLeft(tb, x0); Canvas.SetTop(tb, i * lh / scale + Math.Max(0, (lh / scale - fontPx * 1.2) / 2));
                                panel.Children.Add(tb);
                            }
                            Canvas.SetLeft(panel, 0); Canvas.SetTop(panel, top / scale);
                            buttons.Canvas.Children.Add(panel);
                        }

                        // the tabs of the block, top right: Neu | Alt −n | ⇆ | ✓ | ✕  (compare next to the views, the decisions last)
                        var tabs = new StackPanel { Orientation = Orientation.Horizontal };
                        var frame = new Border { Child = tabs, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(3), Background = Brushes.White,
                                                 BorderBrush = new SolidColorBrush(Color.FromRgb(185, 192, 203)) };
                        tabs.Children.Add(Tab(T("New", "Neu"), !alt, Color.FromRgb(47, 125, 67), T("The agent's code (as it is in the project now)", "Der Code des Agents (so steht er jetzt im Projekt)"),
                                              () => { owner.alt.Remove(altKey); lastKey = null; }));
                        // no old lines (new object, or lines only added): nothing to show, so "Alt" is greyed out (Thorsten 2026-12-20)
                        bool hasOld = oldLines.Count > 0;
                        tabs.Children.Add(Tab(T("Old", "Alt") + (hasOld ? " −" + oldLines.Count : ""), alt && hasOld, Color.FromRgb(192, 57, 43),
                                              hasOld ? T("Show the code before the agent's change at this place (nothing changes)", "Den Code vor der Änderung des Agents an dieser Stelle zeigen (es ändert sich nichts)")
                                                     : T("Nothing here before - the agent added these lines", "Vorher stand hier nichts - der Agent hat die Zeilen eingefügt"),
                                              () => { owner.alt.Add(altKey); lastKey = null; }, enabled: hasOld));
                        tabs.Children.Add(Tab("⇆", false, Colors.Gray, T("Compare old and new side by side (window TcAgent Changes)", "Alt und neu nebeneinander vergleichen (Fenster TcAgent Changes)"),
                                              () => { try { owner.pkg.ShowChanges(true); ChangesControl.Select(Str(current, "path"), sideBySide: true); } catch (Exception ex) { owner.pkg.Log("Changes window: " + ex.Message); } }, null));
                        if (conflict)
                            tabs.Children.Add(new TextBlock
                            {
                                Text = "⚠", Foreground = Brushes.DarkOrange, Margin = new Thickness(5, 0, 5, 0), VerticalAlignment = VerticalAlignment.Center,
                                ToolTip = T("Changed after the agent - Reject is refused so your edit is not lost. ✓ marks it reviewed.",
                                            "Nach dem Agent geändert - Ablehnen wird verweigert, damit deine Änderung nicht verloren geht. ✓ markiert ihn als geprüft."),
                            });
                        tabs.Children.Add(Tab("✓", false, Color.FromRgb(47, 125, 67), T("Accept this change (the code stays)", "Änderung übernehmen (der Code bleibt)"),
                                              () => { owner.alt.Remove(altKey); owner.Decide(entryRef(b), id, keep: true); }, Color.FromRgb(47, 125, 67), last: conflict));
                        if (!conflict)
                            tabs.Children.Add(Tab("✕", false, Color.FromRgb(192, 57, 43), T("Reject this change: the old code comes back (tc_check runs once all changes are decided)", "Änderung ablehnen: der alte Code kommt zurück (tc_check läuft, wenn alle Änderungen bearbeitet sind)"),
                                                  () => { owner.alt.Remove(altKey); owner.Decide(entryRef(b), id, keep: false); }, Color.FromRgb(176, 48, 36), last: true));
                        frame.IsEnabled = !owner.busy;
                        frame.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                        Canvas.SetLeft(frame, Math.Max(0, W - frame.DesiredSize.Width - 22));
                        Canvas.SetTop(frame, Math.Max(0, top / scale - 1));
                        buttons.Canvas.Children.Add(frame);
                    }
                    if (tint.Canvas.Children.Count == 0 && buttons.Canvas.Children.Count == 0) { Hide(); return; }
                    tint.ShowNoActivate(); buttons.ShowNoActivate();

                    Dictionary<string, object> entryRef(Dictionary<string, object> blk) => current;
                }

                Dictionary<string, object> current;

                List<Dictionary<string, object>> Blocks(Dictionary<string, object> entry)
                {
                    current = entry;
                    var list = new List<Dictionary<string, object>>();
                    if (entry != null && entry.TryGetValue("blocks", out var b) && b is object[] arr)
                        foreach (var x in arr.OfType<Dictionary<string, object>>())
                            if (Str(x, "part") == part && Str(x, "state") is "open" or "conflict") list.Add(x);
                    return list;
                }

                /// <summary>One cell of the block's tabs: selected = filled in its colour; otherwise flat, the text in fore (or the editor's grey).</summary>
                static Border Tab(string text, bool selected, Color color, string tip, Action click, Color? fore = null, bool last = false, bool enabled = true)
                {
                    var t = new TextBlock { Text = text, FontSize = 11, FontWeight = selected ? FontWeights.SemiBold : FontWeights.Normal, Margin = new Thickness(7, 1, 7, 1),
                                            Foreground = selected ? Brushes.White : new SolidColorBrush(enabled ? fore ?? Color.FromRgb(60, 60, 60) : Color.FromRgb(175, 180, 188)) };
                    if (!enabled)                                         // greyed out, the tooltip says why (shown although disabled)
                    {
                        var off = new Border { Child = t, ToolTip = tip, Background = Brushes.White,
                                               BorderThickness = new Thickness(0, 0, last ? 0 : 1, 0), BorderBrush = new SolidColorBrush(Color.FromRgb(214, 218, 225)) };
                        off.MouseLeftButtonUp += (s, e) => e.Handled = true;
                        return off;
                    }
                    var cell = new Border { Child = t, ToolTip = tip, Cursor = System.Windows.Input.Cursors.Hand,
                                            Background = selected ? new SolidColorBrush(color) : Brushes.White,
                                            BorderThickness = new Thickness(0, 0, last ? 0 : 1, 0), BorderBrush = new SolidColorBrush(Color.FromRgb(214, 218, 225)) };
                    var normal = cell.Background;
                    cell.MouseEnter += (s, e) => { if (!selected) cell.Background = new SolidColorBrush(Color.FromRgb(236, 240, 246)); };
                    cell.MouseLeave += (s, e) => cell.Background = normal;
                    cell.MouseLeftButtonUp += (s, e) => { e.Handled = true; click(); };
                    return cell;
                }

                static Button Btn(string text, string tip, Action click)
                {
                    var b = new Button { Content = text, ToolTip = tip, Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(2, 0, 0, 0), FontSize = 11, Cursor = System.Windows.Input.Cursors.Hand };
                    b.Click += (s, e) => click();
                    return b;
                }

                /// <summary>Where the block's lines are now: the agent's lines as one run, nearest to where the agent left them;
                /// for a pure removal the line after the 'before' context line. -1 = not there any more.</summary>
                static int Locate(string[] lines, List<string> run, string before, int hint)
                {
                    if (run.Count == 0)
                    {
                        if (string.IsNullOrEmpty(before)) return hint <= 0 ? 0 : -1;
                        int best = -1;
                        for (int i = 0; i < lines.Length; i++)
                            if (lines[i] == before && (best < 0 || Math.Abs(i + 1 - hint) < Math.Abs(best - hint))) best = i + 1;
                        return best;
                    }
                    int found = -1;
                    for (int i = 0; i + run.Count <= lines.Length; i++)
                    {
                        bool ok = true;
                        for (int k = 0; k < run.Count && ok; k++) ok = lines[i + k] == run[k];
                        if (ok && (found < 0 || Math.Abs(i - hint) < Math.Abs(found - hint))) found = i;
                    }
                    return found;
                }

                /// <summary>The text area is really on top at its centre (no other tool window or dialog over it).</summary>
                static bool Visible(System.Windows.Forms.Control area)
                {
                    var r = area.RectangleToScreen(area.ClientRectangle);
                    if (r.Width < 20 || r.Height < 10) return false;
                    var h = WindowFromPoint(new POINT { X = r.Left + r.Width / 2, Y = r.Top + r.Height / 2 });
                    // our own overlay over the middle (e.g. "Alt" of a new object covers the whole editor) is not another window
                    // in front: treating it as one hid the overlay, which uncovered the editor and showed it again - it blinked
                    // (Thorsten 2026-12-20)
                    bool ours; lock (OverlayWindow.Handles) ours = OverlayWindow.Handles.Contains(h);
                    return ours || h == area.Handle || IsChild(area.Handle, h);
                }
            }

            static List<string> Arr(Dictionary<string, object> d, string k) =>
                d != null && d.TryGetValue(k, out var v) && v is object[] a ? a.Select(x => x?.ToString() ?? "").ToList() : new List<string>();
            static int Int(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) && v is int i ? i : 0;
            static string T(string en, string de) =>
                System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de" ? de : en;

            // ------------------------------------------------------------ the borderless windows

            sealed class OverlayWindow : Window
            {
                readonly bool clickThrough;
                public readonly Canvas Canvas = new Canvas();
                IntPtr hwnd;
                public static readonly HashSet<IntPtr> Handles = new HashSet<IntPtr>();   // our own overlays (see Visible)

                public OverlayWindow(bool clickThrough)
                {
                    this.clickThrough = clickThrough;
                    WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
                    ShowInTaskbar = false; ShowActivated = false; Topmost = false; ResizeMode = ResizeMode.NoResize;
                    Content = Canvas;
                    var main = IntPtr.Zero;
                    try
                    {
                        // HWnd is an IntPtr in the VS 2022 interop and an int in the XAE Shell's (VS 2017) EnvDTE
                        object h = (Package.GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE.DTE)?.MainWindow?.HWnd;
                        main = h is IntPtr p ? p : h != null ? new IntPtr(Convert.ToInt64(h)) : IntPtr.Zero;
                    }
                    catch { }
                    var helper = new WindowInteropHelper(this) { Owner = main };
                    hwnd = helper.EnsureHandle();
                    lock (Handles) Handles.Add(hwnd);
                    var ex = GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE | WS_EX_LAYERED;
                    if (clickThrough) ex |= WS_EX_TRANSPARENT;
                    SetWindowLong(hwnd, GWL_EXSTYLE, ex);
                }

                public double Scale
                {
                    get { var s = PresentationSource.FromVisual(this); return s?.CompositionTarget?.TransformToDevice.M11 ?? 1.0; }
                }

                public void Place(System.Drawing.Rectangle r) =>
                    SetWindowPos(hwnd, IntPtr.Zero, r.Left, r.Top, r.Width, r.Height, SWP_NOACTIVATE | SWP_NOZORDER);

                public void ShowNoActivate()
                {
                    if (!IsVisible) { Show(); }
                    ShowWindow(hwnd, SW_SHOWNOACTIVATE);
                }
            }

            const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x08000000;
            const uint SWP_NOACTIVATE = 0x10, SWP_NOZORDER = 0x4;
            const int SW_SHOWNOACTIVATE = 4;
            [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
            [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
            [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
            [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
            [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
            [DllImport("user32.dll")] static extern IntPtr WindowFromPoint(POINT p);
            [DllImport("user32.dll")] static extern bool IsChild(IntPtr parent, IntPtr child);
        }
    }
}
