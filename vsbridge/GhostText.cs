// Inline completion test bed (TcAgent-internal#587, spike): grey "ghost text" after the cursor in the TwinCAT ST editor,
// Tab accepts, Ctrl+Right accepts one word, Esc dismisses, any other key dismisses - the way VS Code shows inline
// suggestions. The ST editor (_3S SynEdControl, WinForms) cannot hold such text itself, so a borderless click-through
// window is drawn at the caret and follows it while it is visible.
//
// What the spike answers (everything is written to %LOCALAPPDATA%\TcAgent\logs\ghost-text.log):
//   - can the keyboard hook take Tab/Esc away from the editor only while a suggestion is shown,
//   - does the window sit exactly on the caret (font, line height, DPI, scroll, zoom, folding),
//   - which way of inserting works with one undo step (editor method, SelectedText, paste),
//   - how fast a real model answers (fill-in-the-middle over an OpenAI-compatible /v1/completions endpoint),
//   - what the editor offers natively (ghost-text-probe.txt: members of SynEdControl, TextArea, *InlineTextBox* types).
//
// Settings: TcAgent settings > Inline completion (CompletionPage.cs, inline-completion.json, CompletionHost.cs): on/off,
// built-in model server (llama-server, /infill) or an own OpenAI-compatible server (/v1/completions with prompt + suffix),
// model, graphics card, typing pause or hotkey. Read again when the page saves.
// Left for testing (TcAgent settings "env" or Windows environment; read when the IDE starts):
//   TCAGENT_GHOST          off: no keyboard hook at all
//   TCAGENT_GHOST_LAYOUT   auto (default: at the caret, a box right of the code when code is below) | column (always in one
//                          column right of the whole code, an arrow at the caret)
//   naming style (#594)    TcAgent.exe naming --json, else .tcagent\config.json "namingStyle" / TCAGENT_NAMING_STYLE:
//                          with "plain" new names in the declaration part are suggested without type prefixes
//   TCAGENT_GHOST_COLOR    green (default: green on a light green tint) | grey (like VS Code) | #RRGGBB text colour
//   TCAGENT_GHOST_SYNTAX   off: one colour instead of the editor's syntax colours
//   TCAGENT_GHOST_INSERT   force one insert way for testing: method | selectedtext | paste
//   TCAGENT_GHOST_DX / _DY pixel correction of the window position, for the test only
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using TcAgent;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace TcAgentBridge
{
    public sealed partial class BridgePackage
    {
        GhostText ghostText;

        /// <summary>Started once from InitializeAsync (UI thread, idle).</summary>
        void StartGhostText()
        {
            var mode = (ChatControl.TcSetting("TCAGENT_GHOST") ?? "").Trim().ToLowerInvariant();
            if (mode == "off" || mode == "0" || mode == "false") { Log("Ghost text: off (TCAGENT_GHOST)"); return; }
            try { ghostText = new GhostText(this); }
            catch (Exception ex) { Log("Ghost text: " + Inner(ex)); }
        }

        sealed class GhostText
        {
            delegate IntPtr KeyProc(int code, IntPtr wParam, IntPtr lParam);
            [DllImport("user32.dll", SetLastError = true)] static extern IntPtr SetWindowsHookEx(int idHook, KeyProc fn, IntPtr hMod, uint threadId);
            [DllImport("user32.dll")] static extern IntPtr CallNextHookEx(IntPtr hhk, int code, IntPtr wParam, IntPtr lParam);
            [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
            [DllImport("user32.dll")] static extern IntPtr GetFocus();
            [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
            [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid);
            [StructLayout(LayoutKind.Sequential)] struct POINT { public int X, Y; }
            [DllImport("user32.dll")] static extern bool GetCaretPos(out POINT p);
            [DllImport("user32.dll")] static extern bool ClientToScreen(IntPtr hwnd, ref POINT p);
            [StructLayout(LayoutKind.Sequential)] struct RECT { public int Left, Top, Right, Bottom; }
            [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT r);

            const int VK_TAB = 0x09, VK_ESCAPE = 0x1B, VK_RIGHT = 0x27;

            readonly BridgePackage pkg;
            CompletionSettings cfg;                      // TcAgent settings > Inline completion
            readonly KeyProc keyProc;                    // the field keeps the delegate alive
            readonly IntPtr hook;
            readonly KeyProc mouseProc;
            readonly IntPtr mouseHook;
            [DllImport("user32.dll")] static extern short GetKeyState(int vk);
            [StructLayout(LayoutKind.Sequential)] struct MOUSEHOOKSTRUCT { public int X, Y; public IntPtr Hwnd; public uint HitTest; public IntPtr Extra; }
            readonly Dictionary<IntPtr, bool> textAreas = new Dictionary<IntPtr, bool>();
            IntPtr pressedOn;                            // the editor text area that got the left button's down, until its up
            readonly Queue<string> recentMouse = new Queue<string>();
            bool reportedPress;
            System.Windows.Forms.Keys key, mods;
            readonly int dx, dy;
            readonly string forceInsert;
            readonly bool column;                        // TCAGENT_GHOST_LAYOUT=column
            readonly string logFile, probeFile;
            readonly DispatcherTimer follow, pause;
            bool probed;

            // the suggestion on screen
            GhostWindow win;
            System.Windows.Forms.Control syn;
            IntPtr focusHwnd;
            int offset;                                  // caret offset the suggestion belongs to
            string textAtShow, suggestion;
            POINT caretAtShow;
            bool swallowTabUp, swallowEscUp, swallowRightUp;
            int request;                                 // number of the newest request; older answers are dropped

            public GhostText(BridgePackage p)
            {
                pkg = p;
                var logs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "TcAgent", "logs");
                Directory.CreateDirectory(logs);
                logFile = Path.Combine(logs, "ghost-text.log");
                probeFile = Path.Combine(logs, "ghost-text-probe.txt");

                CompletionHost.Log = m => Write(m);
                dx = int.TryParse(ChatControl.TcSetting("TCAGENT_GHOST_DX"), out var x) ? x : 0;
                dy = int.TryParse(ChatControl.TcSetting("TCAGENT_GHOST_DY"), out var y) ? y : 0;
                forceInsert = ChatControl.TcSetting("TCAGENT_GHOST_INSERT")?.ToLowerInvariant();
                column = string.Equals(ChatControl.TcSetting("TCAGENT_GHOST_LAYOUT"), "column", StringComparison.OrdinalIgnoreCase);

                follow = new DispatcherTimer(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(50) };
                follow.Tick += (s, e) => Guard("follow", Follow);
                pause = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(300) };
                pause.Tick += (s, e) => { pause.Stop(); Guard("auto", () => Request(false)); };

                keyProc = OnKey;
                hook = SetWindowsHookEx(2 /* WH_KEYBOARD */, keyProc, IntPtr.Zero, GetCurrentThreadId());
                var hookError = hook == IntPtr.Zero ? Marshal.GetLastWin32Error() : 0;
                mouseProc = OnMouse;
                mouseHook = SetWindowsHookEx(7 /* WH_MOUSE */, mouseProc, IntPtr.Zero, GetCurrentThreadId());
                SettingsChanged();
                Write($"==== started: bridge {BridgePackage.BridgeVersion}, layout {(column ? "column" : "auto")}, insert {forceInsert ?? "auto"}" +
                      (hook == IntPtr.Zero ? $", HOOK FAILED ({hookError})" : "") + (mouseHook == IntPtr.Zero ? ", MOUSE HOOK FAILED" : ""));
                pkg.Log("Ghost text test bed started (logs\\ghost-text.log)");
            }

            /// <summary>Guard for the TwinCAT editor: a mouse move with the left button down over its text area that never got
            /// the button's down throws a NullReferenceException in SynEdControl.DoSingleDrag (Thorsten, 2026-12-19, three
            /// times after taking a suggestion with a click). Such a move is swallowed and logged with the mouse messages before it.</summary>
            IntPtr OnMouse(int code, IntPtr wParam, IntPtr lParam)
            {
                try
                {
                    if (code >= 0)
                    {
                        var msg = wParam.ToInt32();
                        var h = (MOUSEHOOKSTRUCT)Marshal.PtrToStructure(lParam, typeof(MOUSEHOOKSTRUCT));
                        bool IsTextArea(IntPtr w)
                        {
                            if (w == IntPtr.Zero) return false;
                            if (!textAreas.TryGetValue(w, out var yes))
                            {
                                try { yes = System.Windows.Forms.Control.FromHandle(w)?.GetType().Name == "TextArea"; } catch { yes = false; }
                                if (textAreas.Count > 200) textAreas.Clear();
                                textAreas[w] = yes;
                            }
                            return yes;
                        }
                        const int WM_MOUSEMOVE = 0x200, WM_LBUTTONDOWN = 0x201, WM_LBUTTONUP = 0x202, WM_LBUTTONDBLCLK = 0x203;
                        if (msg == WM_LBUTTONDOWN || msg == WM_LBUTTONDBLCLK || msg == WM_LBUTTONUP)
                        {
                            var area = IsTextArea(h.Hwnd);
                            Remember($"{DateTime.Now:HH:mm:ss.fff} {(msg == WM_LBUTTONUP ? "up" : msg == WM_LBUTTONDOWN ? "down" : "dblclk")} on {(area ? "editor" : "other")} {h.Hwnd.ToInt64():X}");
                            if (msg == WM_LBUTTONUP) pressedOn = IntPtr.Zero;
                            else pressedOn = area ? h.Hwnd : IntPtr.Zero;
                            // a click into the editor ends the suggestion - before a click on it could still insert it
                            if (area && msg != WM_LBUTTONUP && Visible) pkg.ui.BeginInvoke(new Action(() => Guard("click in editor", () => Dismiss("click in the editor"))));
                            reportedPress = false;
                        }
                        else if (msg == WM_MOUSEMOVE && (GetKeyState(0x01 /* VK_LBUTTON */) & 0x8000) != 0 && IsTextArea(h.Hwnd) && pressedOn != h.Hwnd)
                        {
                            if (!reportedPress)
                            {
                                reportedPress = true;
                                Write($"mouse guard: move with the left button down over the editor without its button-down - swallowed (it would throw in DoSingleDrag); " +
                                      $"suggestion {(Visible ? "shown" : "not shown")}, recent: {string.Join(" | ", recentMouse)}");
                            }
                            return (IntPtr)1;
                        }
                    }
                }
                catch { }
                return CallNextHookEx(mouseHook, code, wParam, lParam);
            }

            readonly System.Runtime.CompilerServices.ConditionalWeakTable<object, object> guarded = new System.Runtime.CompilerServices.ConditionalWeakTable<object, object>();
            bool reportedDrag;

            /// <summary>Wraps the mouse-move handlers of the editor's text area: a NullReferenceException there (SynEdControl.
            /// DoSingleDrag, after a suggestion was taken with a click and the next click drags in the editor - Thorsten,
            /// 2026-12-19, four times) is caught and logged instead of the .NET error dialog. The move is then only not used
            /// for extending the selection.</summary>
            void GuardMouseMove(System.Windows.Forms.Control s)
            {
                try
                {
                    var area = SafeGet(s, "TextArea") as System.Windows.Forms.Control;
                    if (area == null || guarded.TryGetValue(area, out _)) return;
                    guarded.Add(area, true);
                    var key = typeof(System.Windows.Forms.Control).GetField("EventMouseMove", BindingFlags.NonPublic | BindingFlags.Static)?.GetValue(null);
                    var events = typeof(System.ComponentModel.Component).GetProperty("Events", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(area) as System.ComponentModel.EventHandlerList;
                    if (key == null || events == null) { Write("mouse-move guard: no event list"); return; }
                    var all = events[key] as System.Windows.Forms.MouseEventHandler;
                    if (all == null) { Write("mouse-move guard: no handler"); return; }
                    foreach (System.Windows.Forms.MouseEventHandler h in all.GetInvocationList())
                    {
                        events.RemoveHandler(key, h);
                        var inner = h;
                        events.AddHandler(key, new System.Windows.Forms.MouseEventHandler((snd, e) =>
                        {
                            try { inner(snd, e); }
                            catch (NullReferenceException ex)
                            {
                                if (reportedDrag) return;
                                reportedDrag = true;
                                string F(string n) { try { var f = s.GetType().GetField(n, BindingFlags.NonPublic | BindingFlags.Instance); var v = f?.GetValue(s); return n + "=" + (v == null ? "null" : Short(v.ToString(), 40)); } catch { return n + "=?"; } }
                                Write($"mouse-move guard: {inner.Method.Name} threw {ex.GetType().Name} at {Short(ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim(), 120)} - caught; " +
                                      $"button {e.Button}, {F("_holdPosition")}, {F("_nClickCount")}, {F("_bDragged")}, {F("_nDragStart")}, {F("_nCaret")}, selection {SafeGet(s, "SelectionCount")}, recent: {string.Join(" | ", recentMouse)}");
                            }
                        }));
                    }
                    Write($"mouse-move guard on the editor ({all.GetInvocationList().Length} handler(s): {string.Join(", ", all.GetInvocationList().Select(d => d.Method.Name))})");
                }
                catch (Exception ex) { Write("mouse-move guard: " + Inner(ex)); }
            }

            void Remember(string what)
            {
                recentMouse.Enqueue(what);
                while (recentMouse.Count > 6) recentMouse.Dequeue();
            }

            static (System.Windows.Forms.Keys, System.Windows.Forms.Keys) ParseKey(string spec)
            {
                System.Windows.Forms.Keys m = 0, k = System.Windows.Forms.Keys.Space;
                foreach (var part in spec.Split('+').Select(s => s.Trim()).Where(s => s.Length > 0))
                {
                    var l = part.ToLowerInvariant();
                    if (l == "ctrl" || l == "strg" || l == "control") m |= System.Windows.Forms.Keys.Control;
                    else if (l == "shift" || l == "umschalt") m |= System.Windows.Forms.Keys.Shift;
                    else if (l == "alt") m |= System.Windows.Forms.Keys.Alt;
                    else k = (System.Windows.Forms.Keys)Enum.Parse(typeof(System.Windows.Forms.Keys), part, true);
                }
                return (k, m);
            }

            /// <summary>Reads Settings > Inline completion again (at the start and when the page saves).</summary>
            internal void SettingsChanged()
            {
                cfg = CompletionSettings.Current;
                try { (key, mods) = ParseKey(cfg.Hotkey); } catch { (key, mods) = (System.Windows.Forms.Keys.OemPeriod, System.Windows.Forms.Keys.Alt); }
                pause.Interval = TimeSpan.FromMilliseconds(cfg.PauseMs);
                if (win != null) win.ButtonsFromLines = cfg.Buttons ? cfg.ButtonsFromLines : 0;
                if (win != null) { var k = key == System.Windows.Forms.Keys.OemPeriod ? "." : key == System.Windows.Forms.Keys.Oemcomma ? "," : key.ToString(); win.HotkeyText = (mods == 0 ? "" : mods.ToString().Replace(", ", "+") + "+") + k; }
                Dismiss("settings changed");
                lastWhy = null;
                Write($"settings: {(cfg.Enabled ? "on" : "OFF")}, {(cfg.UsesApi ? "own server " + cfg.ApiUrl + " / " + (cfg.ApiModel.Length == 0 ? "(no model)" : cfg.ApiModel) : "built-in, model " + cfg.Model + (cfg.Gpu ? ", graphics card" : ", CPU") + $", keep {cfg.KeepLoadedMinutes} min")}, " +
                      $"{(cfg.Trigger == "hotkey" ? "hotkey only" : $"pause {cfg.PauseMs} ms")}, key {mods}+{key}");
            }
            string lastWhy;

            void Write(string line) => AppendShared(logFile, $"{DateTime.Now:HH:mm:ss.fff} [{LogPid}] {line}{Environment.NewLine}");

            void Guard(string what, Action a)
            {
                try { a(); }
                catch (Exception ex) { Write($"{what}: {ex}"); Dismiss("error"); }
            }

            bool Visible => win != null && win.IsVisible;

            // ------------------------------------------------------------ keys

            IntPtr OnKey(int code, IntPtr wParam, IntPtr lParam)
            {
                try
                {
                    if (code != 0 || cfg == null || !cfg.Enabled) return CallNextHookEx(hook, code, wParam, lParam);
                    int vk = (int)wParam.ToInt64();
                    long lp = lParam.ToInt64();
                    bool down = (lp & 0x80000000L) == 0, repeat = (lp & 0x40000000L) != 0;
                    var m = System.Windows.Forms.Control.ModifierKeys;

                    // the key-up of a key we took must not reach the editor either
                    if (!down)
                    {
                        if (vk == VK_TAB && swallowTabUp) { swallowTabUp = false; return (IntPtr)1; }
                        if (vk == VK_ESCAPE && swallowEscUp) { swallowEscUp = false; return (IntPtr)1; }
                        if (vk == VK_RIGHT && swallowRightUp) { swallowRightUp = false; return (IntPtr)1; }
                        return CallNextHookEx(hook, code, wParam, lParam);
                    }

                    if (vk == (int)key && m == mods)
                    {
                        // with a suggestion on screen the key asks for another one (like Alt+. in Visual Studio)
                        bool alt = Visible;
                        if (!repeat) pkg.ui.BeginInvoke(new Action(() => Guard("hotkey", () => Request(true, alt))));
                        return (IntPtr)1;
                    }

                    if (Visible)
                    {
                        if (vk == VK_TAB && m == 0)
                        {
                            swallowTabUp = true;
                            pkg.ui.BeginInvoke(new Action(() => Guard("accept", () => Accept(false))));
                            return (IntPtr)1;
                        }
                        if (vk == VK_RIGHT && m == System.Windows.Forms.Keys.Control)
                        {
                            swallowRightUp = true;
                            pkg.ui.BeginInvoke(new Action(() => Guard("accept word", () => Accept(true))));
                            return (IntPtr)1;
                        }
                        if (vk == VK_ESCAPE)
                        {
                            swallowEscUp = true;
                            pkg.ui.BeginInvoke(new Action(() => Dismiss("Esc")));
                            return (IntPtr)1;
                        }
                        if (!IsModifier(vk)) pkg.ui.BeginInvoke(new Action(() => Dismiss("key " + (System.Windows.Forms.Keys)vk)));
                    }

                    // auto: every key that changes text in an editor restarts the pause
                    if (cfg.Trigger != "hotkey" && !IsModifier(vk) && (m & (System.Windows.Forms.Keys.Control | System.Windows.Forms.Keys.Alt)) == 0 && vk != VK_ESCAPE)
                        pkg.ui.BeginInvoke(new Action(() => { pause.Stop(); request++; pause.Start(); }));
                }
                catch { }
                return CallNextHookEx(hook, code, wParam, lParam);
            }

            static bool IsModifier(int vk) => vk == 0x10 || vk == 0x11 || vk == 0x12 || (vk >= 0xA0 && vk <= 0xA5) || vk == 0x5B || vk == 0x5C || vk == 0x14;

            // ------------------------------------------------------------ editor

            /// <summary>The ST editor (SynEdControl) that has the keyboard focus, and the focused window itself.</summary>
            static System.Windows.Forms.Control FocusedSyn(out IntPtr hwnd)
            {
                hwnd = GetFocus();
                System.Windows.Forms.Control c = null;
                try { c = System.Windows.Forms.Control.FromChildHandle(hwnd); } catch { }
                for (var p = c; p != null; p = p.Parent)
                    if (p.GetType().Name.IndexOf("SynEd", StringComparison.Ordinal) >= 0) return p;
                return null;
            }

            static int Caret(System.Windows.Forms.Control s, string text)
            {
                var cp = SafeGet(s, "CaretPosition");
                if (cp is int i && i >= 0 && i <= text.Length) return i;
                if (cp is long l && l >= 0 && l <= text.Length) return (int)l;
                return -1;
            }

            double scale = 1;                            // device pixels per pixel of the editor (1.25 when Windows scales a DPI-unaware editor)
            string where = "";                           // how the last position was found, for the log

            /// <summary>The caret in device pixels of the screen. The TwinCAT editor draws its own caret (GetCaretPos says 0,0),
            /// so the position comes from SynEdControl.OffsetToXY (TextArea client pixels). The editor may also run DPI-unaware
            /// inside a DPI-aware IDE: the factor between its pixels and the screen's comes from the TextArea window's real size
            /// (GetWindowRect, device pixels) over its WinForms size.</summary>
            bool CaretScreen(System.Windows.Forms.Control s, IntPtr hwnd, out POINT p)
            {
                p = default;
                var area = TextAreaOf(s, hwnd);
                if (area == null || !area.IsHandleCreated || area.Width <= 0 || !GetWindowRect(area.Handle, out var r) || r.Right <= r.Left) { where = "no TextArea"; return false; }
                scale = (r.Right - r.Left) / (double)area.Width;
                if (Math.Abs(scale - 1) < 0.02) scale = 1;
                var text = SafeGet(s, "Text") as string ?? "";
                int off = Caret(s, text);
                object xy = null;
                try { xy = AllMethods(s.GetType()).FirstOrDefault(m => m.Name == "OffsetToXY" && m.GetParameters().Length == 1)?.Invoke(s, new object[] { off }); } catch (Exception ex) { where = "OffsetToXY: " + Inner(ex); }
                int x, y;
                if (xy is System.Drawing.Point dp) { x = dp.X; y = dp.Y; }
                else if (xy != null && SafeGet(xy, "X") is int xx && SafeGet(xy, "Y") is int yy) { x = xx; y = yy; }
                else { where = $"OffsetToXY gave {Short(xy, 60)} ({xy?.GetType().FullName})"; return false; }
                p = new POINT { X = r.Left + (int)Math.Round(x * scale), Y = r.Top + (int)Math.Round(y * scale) };
                where = $"OffsetToXY({off}) = {x},{y} ({xy.GetType().Name}), TextArea {r.Left},{r.Top} {r.Right - r.Left}x{r.Bottom - r.Top} device px, WinForms {area.Width}x{area.Height}, scale {scale:0.###}";
                return true;
            }

            static System.Windows.Forms.Control TextAreaOf(System.Windows.Forms.Control s, IntPtr hwnd)
            {
                System.Windows.Forms.Control c = null;
                try { c = System.Windows.Forms.Control.FromHandle(hwnd); } catch { }
                if (c != null && c.GetType().Name == "TextArea") return c;
                return s == null ? null : Descendants(s).FirstOrDefault(k => k.GetType().Name == "TextArea");
            }

            static bool IdeInForeground()
            {
                GetWindowThreadProcessId(GetForegroundWindow(), out var pid);
                return pid == (uint)LogPid;
            }

            // ------------------------------------------------------------ request

            // suggestions already shown for this text and caret, so "another suggestion" does not show the same again
            readonly List<string> seen = new List<string>();
            bool asking;                                  // a question to the model is on its way
            (bool, bool)? askAgain;                       // asked meanwhile (manual, alternative)
            int lastPeek; string peekFor;                // where the last box stood, for the same text and caret
            string seenFor;

            void Request(bool manual, bool alternative = false)
            {
                if (cfg == null || !cfg.Enabled) return;
                var s = FocusedSyn(out var hwnd);
                if (s == null) { if (manual) Write("hotkey: the focus is not in an ST editor (" + FocusName(hwnd) + ")"); return; }
                if (SafeGet(s, "ReadOnly") is bool ro && ro) { Write("read-only editor, no suggestion"); return; }
                if (!probed) { probed = true; Probe(s); }
                GuardMouseMove(s);
                RefreshRules();

                var text = SafeGet(s, "Text") as string ?? "";
                int off = Caret(s, text);
                if (off < 0) { Write("caret offset unknown (CaretPosition = " + Short(SafeGet(s, "CaretPosition"), 40) + ")"); return; }
                if (!CaretScreen(s, hwnd, out var pt)) { Write("caret position unknown: " + where); return; }
                var seenKey = off + "|" + text;
                if (seenKey != seenFor) { seen.Clear(); seenFor = seenKey; }
                // another suggestion: the current one stays on screen until the new one is there
                if (!alternative) Dismiss(null);
                else if (Visible) win.Busy(true);

                var id = ++request;
                var sw = Stopwatch.StartNew();
                var before = text.Substring(0, off);
                var after = text.Substring(off);
                var lineStart = before.LastIndexOf('\n') + 1;
                var linePrefix = before.Substring(lineStart);
                var lineEnd = after.IndexOf('\r'); if (lineEnd < 0) lineEnd = after.IndexOf('\n'); if (lineEnd < 0) lineEnd = after.Length;
                var restOfLine = after.Substring(0, lineEnd);

                var c = cfg;
                if (c.UsesApi && c.ApiUrl.Length == 0)
                {
                    Show(s, hwnd, off, text, pt, Dummy(linePrefix, restOfLine, text.Contains("\r\n") ? "\r\n" : "\n"), id, sw, "test text");
                    return;
                }
                string serverUrl = null, serverKey = null;
                if (!c.UsesApi)
                {
                    (serverUrl, serverKey) = CompletionHost.Ready(c, out var why);
                    if (serverUrl == null)
                    {
                        if (why != lastWhy) Write("no suggestion: " + why);
                        lastWhy = why;
                        return;
                    }
                    lastWhy = null;
                }
                // in the middle of a line one line is enough; on an empty line a block
                int nPredict = linePrefix.Trim().Length == 0 && restOfLine.Trim().Length == 0 ? 128 : 64;
                var other = OtherPart(s);
                var known = seen.ToList();
                // the project's types (#612): the object files below the PLC project of this editor, read in the background
                var inDecl = InDeclaration(text);
                var decl = inDecl ? text : other;
                var projectDir = c.ProjectTypes ? ProjectDir() : null;
                var nearCaret = TailLines(before, 15, 1500) + HeadLines(after, 3, 300);
                PlcTypeIndex index = null;
                string types = null;
                // one question at a time: the server has one slot, so questions that pile up while typing only wait behind
                // each other and come too late. A question asked meanwhile runs when the current one is answered.
                if (asking) { askAgain = (manual, alternative); return; }
                asking = true;
                Task.Run(() =>
                {
                    if (projectDir != null)
                        try
                        {
                            index = PlcTypeIndex.For(projectDir);
                            types = index.Context(decl, inDecl ? other : text, nearCaret, 4000, out var names);
                            var key = projectDir + ":" + string.Join(",", names);
                            if (key != lastTypes) { lastTypes = key; Write($"#{id} project types ({index.Types.Count} in {projectDir}): {(names.Count == 0 ? "none used here" : string.Join(", ", names))} - {types.Length} chars"); }
                        }
                        catch (Exception ex) { Write("project types: " + Inner(ex)); }
                    // another suggestion: sampled more freely, and asked again (up to 3 times) while it only repeats one already shown
                    for (int i = 0; ; i++)
                    {
                        var temp = alternative ? 0.7 + 0.15 * i : 0.1;
                        var r = c.UsesApi ? Complete(c, before, after, other, types, temp) : Infill(serverUrl, serverKey, before, after, other, types, temp, nPredict);
                        var t = Trim(r, linePrefix, restOfLine);
                        if (!alternative || i >= 2 || string.IsNullOrEmpty(t) || !known.Any(k => Same(k, t))) return r;
                    }
                }).ContinueWith(t =>
                {
                    pkg.ui.BeginInvoke(new Action(() => Guard("answer", () =>
                    {
                        asking = false;
                        if (askAgain is (bool m2, bool a2))
                        {
                            // typed on while waiting: this answer is stale, ask for the newest state instead
                            askAgain = null;
                            if (id != request || !t.IsFaulted && (SafeGet(s, "Text") as string) != text) { Write($"#{id} answer after {sw.ElapsedMilliseconds} ms dropped, asking again for the newest text"); Request(m2, a2); return; }
                        }
                        if (Visible) win.Busy(false);
                        if (t.IsFaulted) { Write($"#{id} model error after {sw.ElapsedMilliseconds} ms: {Inner(t.Exception)}"); return; }
                        var answer = Trim(t.Result, linePrefix, restOfLine);
                        if (string.IsNullOrEmpty(answer)) { Write($"#{id} empty suggestion after {sw.ElapsedMilliseconds} ms (model gave {Short((t.Result ?? "").Replace("\r", "").Replace("\n", "⏎"), 80)})"); return; }
                        answer = Style(answer, linePrefix);
                        // the spelling of the declared and known names, keywords as the formatter writes them
                        answer = PlcTypeIndex.NormalizeCase(answer, new[] { PlcTypeIndex.Locals(decl).Keys, (IEnumerable<string>)index?.Names() }, text,
                                                            GhostWindow.Keywords, (Rule("case.keywords") ?? "upper").ToLowerInvariant(), out var respelled);
                        if (respelled.Count > 0) Write($"#{id} spelling: {string.Join(", ", respelled.Take(12))}");
                        answer = Naming(answer, linePrefix, InDeclaration(text), out var renamed);
                        if (renamed != null) Write($"#{id} naming {naming}: {renamed}");
                        var checkedAnswer = Check(answer, other, linePrefix, out var why);
                        if (why != null) Write($"#{id} check: {why}");
                        if (string.IsNullOrEmpty(checkedAnswer)) return;
                        // a member its type does not have (only project types are known; library types are not checked)
                        var unknown = index?.UnknownMember(decl, linePrefix + checkedAnswer, linePrefix.Length);
                        if (unknown != null) { Write($"#{id} check: {unknown} - suggestion dropped"); return; }
                        answer = checkedAnswer;
                        if (alternative && seen.Any(k => Same(k, answer))) { Write($"#{id} no other suggestion, the model repeats itself"); return; }
                        Show(s, hwnd, off, text, pt, answer, id, sw, alternative ? $"model, alternative {seen.Count + 1}" : "model");
                    })));
                });
            }

            string lastTypes;

            /// <summary>The folder of the PLC project (the one with the .plcproj) of the active editor, else the solution folder.</summary>
            static string ProjectDir()
            {
                try
                {
                    ActiveDocView(out var doc);
                    if (!string.IsNullOrEmpty(doc) && (File.Exists(doc) || Directory.Exists(Path.GetDirectoryName(doc) ?? "")))
                        for (var d = Path.GetDirectoryName(doc); !string.IsNullOrEmpty(d); d = Path.GetDirectoryName(d))
                            if (Directory.EnumerateFiles(d, "*.plcproj").Any()) return d;
                }
                catch { }
                try { var sln = TcUnitControl.SolutionPath(); return string.IsNullOrEmpty(sln) ? null : Path.GetDirectoryName(sln); } catch { return null; }
            }

            static bool Same(string a, string b) => Regex.Replace(a, @"\s+", " ").Trim() == Regex.Replace(b, @"\s+", " ").Trim();

            /// <summary>The declaration when the caret is in the implementation, and the other way round - context for the model.</summary>
            string OtherPart(System.Windows.Forms.Control s)
            {
                try
                {
                    var dv = ActiveDocView(out _);
                    var cds = SafeGet(dv, "EditorView") ?? dv;
                    foreach (var pane in new[] { "InterfaceEditorView", "ImplementationEditorView" })
                    {
                        var ctl = SafeGet(cds, pane) as System.Windows.Forms.Control;
                        if (ctl == null) continue;
                        var o = ctl.GetType().Name.IndexOf("SynEd", StringComparison.Ordinal) >= 0 ? ctl
                              : Descendants(ctl).FirstOrDefault(c => c.GetType().Name.IndexOf("SynEd", StringComparison.Ordinal) >= 0);
                        if (o != null && o != s) return SafeGet(o, "Text") as string;
                    }
                }
                catch { }
                return null;
            }

            /// <summary>Fixed test text: several lines on an empty line, the rest of a statement otherwise.</summary>
            static string Dummy(string linePrefix, string restOfLine, string nl)
            {
                var indent = Regex.Match(linePrefix, @"^[ \t]*").Value;
                if (linePrefix.Trim().Length == 0 && restOfLine.Trim().Length == 0)
                    return "IF (bStart)" + nl + indent + "THEN" + nl + indent + "  nState := 10;" + nl + indent + "END_IF";
                if (Regex.IsMatch(linePrefix, @":=\s*$")) return "TRUE;";
                if (Regex.IsMatch(linePrefix, @"\w$")) return " := TRUE; // ghost text test";
                return "nCounter := nCounter + 1;";
            }

            /// <summary>Fill in the middle over llama-server's /infill: the code before and after the caret (about 100 lines
            /// before, 40 after), the other part of the object (declaration or implementation) as extra context ahead of it -
            /// in the same order every time, so the server's prompt cache only works on what changed. The generation stops at
            /// nPredict tokens or 500 ms after a complete line.</summary>
            string Infill(string serverUrl, string serverKey, string before, string after, string other, string types, double temperature, int nPredict)
            {
                var extra = new List<object>();
                if (naming == "plain") extra.Add(new Dictionary<string, object> { ["filename"] = "naming.txt", ["text"] = "naming: plain names without type prefixes, e.g. Speed, MotorFB\n" });
                if (!string.IsNullOrEmpty(types)) extra.Add(new Dictionary<string, object> { ["filename"] = "types.st", ["text"] = types });
                if (!string.IsNullOrEmpty(other)) extra.Add(new Dictionary<string, object> { ["filename"] = "declaration.st", ["text"] = Tail(other, 3000) });
                var body = new Dictionary<string, object>
                {
                    ["input_prefix"] = TailLines(before, 100, 6000),
                    ["input_suffix"] = HeadLines(after, 40, 2000),
                    ["input_extra"] = extra,
                    ["n_predict"] = nPredict, ["temperature"] = temperature, ["top_k"] = 40, ["top_p"] = 0.95,
                    ["t_max_predict_ms"] = 500, ["cache_prompt"] = true, ["stream"] = false,
                    ["samplers"] = new[] { "top_k", "top_p", "infill" },
                };
                var rq = (HttpWebRequest)WebRequest.Create(serverUrl + "/infill");
                rq.Method = "POST"; rq.ContentType = "application/json"; rq.Timeout = 8000; rq.ReadWriteTimeout = 8000; rq.Proxy = null;
                rq.Headers["Authorization"] = "Bearer " + serverKey;
                var bytes = new UTF8Encoding(false).GetBytes(new JavaScriptSerializer().Serialize(body));
                using (var st = rq.GetRequestStream()) st.Write(bytes, 0, bytes.Length);
                using (var rs = (HttpWebResponse)rq.GetResponse())
                using (var rd = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
                {
                    var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(rd.ReadToEnd()) as Dictionary<string, object>;
                    if (js != null && js.TryGetValue("content", out var content)) return content as string;
                    throw new Exception("answer without content");
                }
            }

            static string TailLines(string s, int lines, int maxChars)
            {
                int i = s.Length;
                for (int n = 0; n < lines && i > 0; n++) { i = s.LastIndexOf('\n', i - 1); if (i < 0) { i = 0; break; } }
                var r = s.Substring(i > 0 ? i + 1 : 0);
                return r.Length > maxChars ? r.Substring(r.Length - maxChars) : r;
            }

            static string HeadLines(string s, int lines, int maxChars)
            {
                int i = -1;
                for (int n = 0; n < lines; n++) { i = s.IndexOf('\n', i + 1); if (i < 0) { i = s.Length; break; } }
                var r = s.Substring(0, Math.Min(s.Length, i < 0 ? s.Length : i));
                return r.Length > maxChars ? r.Substring(0, maxChars) : r;
            }

            /// <summary>Fill in the middle over an OpenAI-compatible /v1/completions endpoint (prompt + suffix).</summary>
            string Complete(CompletionSettings c, string before, string after, string other, string types, double temperature)
            {
                var head = string.IsNullOrEmpty(other) ? "" : "(* other part of this object *)\n" + Tail(other, 2000) + "\n(* this part *)\n";
                if (!string.IsNullOrEmpty(types)) head = "(* types of the project used here *)\n" + types + head;
                if (naming == "plain") head = "(* naming: plain names without type prefixes, e.g. Speed, MotorFB *)\n" + head;
                var body = new Dictionary<string, object>
                {
                    ["model"] = c.ApiModel ?? "",
                    ["prompt"] = head + Tail(before, 4000),
                    ["suffix"] = after.Length > 1500 ? after.Substring(0, 1500) : after,
                    ["max_tokens"] = 96,
                    ["temperature"] = temperature,
                    ["stream"] = false,
                };
                var u = c.ApiUrl.TrimEnd('/');
                if (!Regex.IsMatch(u, "^https?://", RegexOptions.IgnoreCase)) u = "http://" + u;
                if (new Uri(u).AbsolutePath.Trim('/').Length == 0) u += "/v1";
                u += "/completions";
                var rq = (HttpWebRequest)WebRequest.Create(u);
                rq.Method = "POST"; rq.ContentType = "application/json"; rq.Timeout = 8000; rq.ReadWriteTimeout = 8000;
                if (rq.RequestUri.IsLoopback) rq.Proxy = null;
                var key = c.ApiKeyVar.Length == 0 ? null : Environment.GetEnvironmentVariable(c.ApiKeyVar);
                if (!string.IsNullOrEmpty(key)) rq.Headers["Authorization"] = "Bearer " + key;
                var bytes = new UTF8Encoding(false).GetBytes(new JavaScriptSerializer().Serialize(body));
                using (var st = rq.GetRequestStream()) st.Write(bytes, 0, bytes.Length);
                using (var rs = (HttpWebResponse)rq.GetResponse())
                using (var rd = new StreamReader(rs.GetResponseStream(), Encoding.UTF8))
                {
                    var js = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(rd.ReadToEnd()) as Dictionary<string, object>;
                    if (js != null && js.TryGetValue("choices", out var choices) && choices is object[] ch && ch.Length > 0 && ch[0] is Dictionary<string, object> first)
                        return first.TryGetValue("text", out var t) ? t as string : null;
                    throw new Exception("answer without choices[0].text");
                }
            }

            // ------------------------------------------------------------ style of the project

            Dictionary<string, string> rules = new Dictionary<string, string>();
            DateTime rulesRead = DateTime.MinValue;
            string rulesSln;
            volatile bool rulesLoading;

            /// <summary>The formatter rules in effect for the open solution (TcAgent.exe format --show-rules: knowledge levels,
            /// formatting.json), read in the background and again after a minute.</summary>
            void RefreshRules()
            {
                var sln = TcUnitControl.SolutionPath() ?? "";
                if (rulesLoading || (sln == rulesSln && DateTime.UtcNow - rulesRead < TimeSpan.FromMinutes(1))) return;
                rulesLoading = true;
                Task.Run(() =>
                {
                    try
                    {
                        var exe = TcUnitControl.TcAgentExe();
                        if (exe == null) { ReadNaming(null, sln); return; }
                        var j = FmtJson(FmtRun(exe, "format --show-rules --json" + (sln.Length == 0 ? "" : " --solution \"" + sln + "\""), null));
                        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        if (j != null && j.TryGetValue("rules", out var r) && r is Dictionary<string, object> rs)
                            foreach (var kv in rs) map[kv.Key] = kv.Value is Dictionary<string, object> d ? FmtStr(d, "value") : kv.Value?.ToString();
                        var changed = !map.TryGetValue("layout.then", out var a) | !rules.TryGetValue("layout.then", out var b) || a != b;
                        rules = map; rulesSln = sln; rulesRead = DateTime.UtcNow;
                        ReadNaming(exe, sln);
                        if (changed) Write($"style: layout.then = {Rule("layout.then") ?? "-"}, indent.size = {Rule("indent.size") ?? "-"}");
                    }
                    catch (Exception ex) { Write("style: reading the rules: " + Inner(ex)); }
                    finally { rulesLoading = false; }
                });
            }

            // naming style (TcAgent-internal#594): TcAgent.exe naming --json where it exists, else the settings themselves:
            // <solution>\.tcagent\config.json "namingStyle" before TCAGENT_NAMING_STYLE; plain | prefixed | auto
            volatile string naming = "auto";

            void ReadNaming(string exe, string sln)
            {
                string style = null;
                try
                {
                    if (exe != null && sln.Length > 0)
                    {
                        var j = FmtJson(FmtRun(exe, "naming --json --solution \"" + sln + "\"", null));
                        style = FmtStr(j, "style");
                    }
                }
                catch { }
                if (style == null)
                {
                    try
                    {
                        var cfg = sln.Length == 0 ? null : Path.Combine(Path.GetDirectoryName(sln) ?? "", ".tcagent", "config.json");
                        if (cfg != null && File.Exists(cfg))
                            style = FmtStr(new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(cfg)), "namingStyle");
                    }
                    catch { }
                    style = style ?? ChatControl.TcSetting("TCAGENT_NAMING_STYLE");
                }
                style = (style ?? "auto").Trim().ToLowerInvariant();
                if (style != naming) Write("naming style: " + style);
                naming = style == "plain" || style == "prefixed" ? style : "auto";
            }

            static bool InDeclaration(string partText) =>
                Regex.IsMatch(StripStringsAndComments(partText ?? ""), @"^\s*(?:\{[^}]*\}\s*)*(FUNCTION_BLOCK|PROGRAM|FUNCTION|METHOD|PROPERTY|INTERFACE|TYPE|VAR_GLOBAL)\b", RegexOptions.IgnoreCase);

            static readonly Regex TypePrefix = new Regex(@"^(?<pre>b|n|i|r|f|s|t|d|e|st|fb|a|p|ref|itf|ws|lr|ui|di|dw|w|by|udi|uli|li|si|usi|tod|dt)(?<name>[A-Z]\w*)$");
            static readonly Regex DeclLine = new Regex(@"^(?<ind>\s*)(?<names>[A-Za-z_]\w*(?:\s*,\s*[A-Za-z_]\w*)*)(?<tail>\s*(?:AT\b|:(?!=)).*)$");

            /// <summary>With naming style "plain", a name the suggestion newly declares (in the declaration part) loses a type
            /// prefix: nCounter : INT -> Counter : INT. Names the user typed and names in the implementation stay as they are.</summary>
            string Naming(string answer, string linePrefix, bool decl, out string renamed)
            {
                renamed = null;
                if (naming != "plain" || !decl) return answer;
                var rows = answer.Replace("\r\n", "\n").Split('\n');
                var done = new List<string>();
                for (int i = 0; i < rows.Length; i++)
                {
                    // the first line counts only when the name starts after the caret (nothing but blanks typed on the line)
                    if (i == 0 && linePrefix.Trim().Length > 0) continue;
                    var m = DeclLine.Match(rows[i]);
                    if (!m.Success) continue;
                    var names = Regex.Replace(m.Groups["names"].Value, @"[A-Za-z_]\w*", n =>
                    {
                        var p = TypePrefix.Match(n.Value);
                        if (!p.Success) return n.Value;
                        done.Add(n.Value + " -> " + p.Groups["name"].Value);
                        return p.Groups["name"].Value;
                    });
                    rows[i] = m.Groups["ind"].Value + names + m.Groups["tail"].Value;
                }
                if (done.Count > 0) renamed = string.Join(", ", done);
                return string.Join("\r\n", rows);
            }

            string Rule(string name) => rules.TryGetValue(name, out var v) ? v : null;

            /// <summary>The suggestion in the style of the project. layout.then = own-line: THEN, DO and OF of an IF, ELSIF, WHILE,
            /// FOR or CASE go on a line of their own, at the indentation of the IF; a statement after them one level deeper.</summary>
            string Style(string answer, string linePrefix)
            {
                if (!string.Equals(Rule("layout.then"), "own-line", StringComparison.OrdinalIgnoreCase)) return answer;
                var unit = new string(' ', int.TryParse(Rule("indent.size"), out var n) && n > 0 && n < 9 ? n : 2);
                var rows = answer.Replace("\r\n", "\n").Split('\n');
                var outRows = new List<string>();
                for (int i = 0; i < rows.Length; i++)
                {
                    var full = i == 0 ? linePrefix + rows[0] : rows[i];
                    var m = Regex.Match(full, @"^(?<ind>\s*)(?<kw>IF|ELSIF|WHILE|FOR|CASE)\b(?<body>.*?)\s+(?<end>THEN|DO|OF)\b\s*(?<rest>.*)$", RegexOptions.IgnoreCase);
                    int cut = m.Success ? m.Groups["end"].Index : -1;
                    // only when the THEN comes from the suggestion, outside a string or comment, and the condition is not empty
                    if (cut < 0 || cut < (i == 0 ? linePrefix.Length : 0) || m.Groups["body"].Value.Trim().Length == 0
                        || StripStringsAndComments(full.Substring(0, cut)).Length != full.Substring(0, cut).Length)
                    { outRows.Add(rows[i]); continue; }
                    var head = full.Substring(0, cut).TrimEnd();
                    outRows.Add(i == 0 ? head.Substring(Math.Min(head.Length, linePrefix.Length)) : head);
                    var ind = m.Groups["ind"].Value;
                    outRows.Add(ind + m.Groups["end"].Value.ToUpperInvariant());
                    var rest = m.Groups["rest"].Value.Trim();
                    if (rest.Length > 0) outRows.Add(ind + unit + rest);
                }
                return string.Join("\r\n", outRows);
            }

            // ------------------------------------------------------------ check before showing

            /// <summary>Cheap checks that catch code which cannot compile, before it is shown:
            ///  - an assignment to a name that is not declared (only in a POU's own implementation, where the declaration lists
            ///    every local name; methods, actions and properties also see the names of their FB, so they are not checked),
            ///  - brackets that do not close.
            /// A bad line is left out; a bad first line drops the suggestion. why says what was cut, for the log.</summary>
            static string Check(string answer, string decl, string linePrefix, out string why)
            {
                why = null;
                var rows = answer.Replace("\r\n", "\n").Split('\n').ToList();
                var names = DeclaredNames(decl, out var pou);
                if (names != null)
                {
                    // inside an open bracket (a call over several lines) "PT := ..." names a parameter, not a variable
                    int inCall = 0;
                    for (int i = 0; i < rows.Count; i++)
                    {
                        // the first line continues the caret line: its target may start before the caret
                        var line = i == 0 ? linePrefix + rows[0] : rows[i];
                        var m = Regex.Match(line, @"^\s*([A-Za-z_][A-Za-z0-9_]*)\s*:=");
                        var depthBefore = inCall;
                        foreach (var ch in StripStringsAndComments(line)) { if (ch == '(') inCall++; else if (ch == ')') inCall--; }
                        if (m.Success && depthBefore <= 0 && !names.Contains(m.Groups[1].Value))
                        {
                            why = (why == null ? "" : why + "; ") + $"'{m.Groups[1].Value}' is not declared in {pou}" + (i == 0 ? " - suggestion dropped" : $" - line {i + 1} left out");
                            if (i == 0) return null;
                            // leave only that line out, so a closing END_IF after it stays
                            rows.RemoveAt(i); i--;
                            inCall = depthBefore;
                        }
                    }
                }
                var r = string.Join("\r\n", rows).TrimEnd();
                int depth = 0, sq = 0;
                foreach (var ch in StripStringsAndComments(r)) { if (ch == '(') depth++; else if (ch == ')') depth--; else if (ch == '[') sq++; else if (ch == ']') sq--; }
                // a suggestion may close a bracket the caret line opened, never open one it does not close
                int open = 0, openSq = 0;
                foreach (var ch in StripStringsAndComments(linePrefix)) { if (ch == '(') open++; else if (ch == ')') open--; else if (ch == '[') openSq++; else if (ch == ']') openSq--; }
                // square brackets: the same - "Values[" typed, "8] := 0;" suggested is fine
                if (depth > 0 || depth < -Math.Max(0, open) || sq > 0 || sq < -Math.Max(0, openSq))
                {
                    why = (why == null ? "" : why + "; ") + $"brackets do not close (round {depth:+0;-0;0}, square {sq:+0;-0;0}) - suggestion dropped";
                    return null;
                }
                return r;
            }

            static string StripStringsAndComments(string s) =>
                Regex.Replace(s, @"'[^']*'|""[^""]*""|\(\*.*?\*\)|//[^\n]*", "", RegexOptions.Singleline);

            static readonly HashSet<string> Implicit = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "THIS", "SUPER" };

            /// <summary>The local names of a FUNCTION_BLOCK, PROGRAM or FUNCTION declaration (and the function's own name), or null
            /// when the declaration is of another kind (METHOD, ACTION, PROPERTY: they also see the FB's names) or missing.</summary>
            static HashSet<string> DeclaredNames(string decl, out string pou)
            {
                pou = null;
                if (string.IsNullOrWhiteSpace(decl)) return null;
                var code = StripStringsAndComments(decl);
                var head = Regex.Match(code, @"^\s*(?:\{[^}]*\}\s*)*(FUNCTION_BLOCK|PROGRAM|FUNCTION)\s+(?:(?:PUBLIC|PRIVATE|INTERNAL|PROTECTED|ABSTRACT|FINAL)\s+)*([A-Za-z_]\w*)", RegexOptions.IgnoreCase);
                if (!head.Success) return null;
                pou = head.Groups[2].Value;
                var names = new HashSet<string>(Implicit, StringComparer.OrdinalIgnoreCase) { pou };
                foreach (Match m in Regex.Matches(code, @"^\s*([A-Za-z_]\w*(?:\s*,\s*[A-Za-z_]\w*)*)\s*(?:AT\s+%\S+\s*)?:(?!=)", RegexOptions.Multiline))
                    foreach (var n in m.Groups[1].Value.Split(',')) names.Add(n.Trim());
                return names;
            }

            static int Indent(string l) { int c = 0; foreach (var ch in l) { if (ch == ' ') c++; else if (ch == '\t') c += 2; else break; } return c; }

            static string Tail(string s, int n) => s.Length > n ? s.Substring(s.Length - n) : s;

            /// <summary>Only the rest of the line when the line already has code before the caret (like VS Code). On an empty line
            /// only the block the caret is in: further lines while they are indented at least like the caret line, plus the
            /// ELSE/ELSIF/END_xx line that closes it; a blank line or a line further left ends it; at most 6 lines.
            /// Nothing that only repeats the rest of the line.</summary>
            static string Trim(string s, string linePrefix, string restOfLine)
            {
                if (s == null) return null;
                var all = s.Replace("\r\n", "\n").Split('\n');
                var lines = new List<string> { all[0] };
                if (linePrefix.Trim().Length == 0)
                {
                    int baseIndent = Indent(linePrefix);
                    for (int i = 1; i < all.Length && lines.Count < 6; i++)
                    {
                        var l = all[i];
                        if (l.Trim().Length == 0) break;
                        var closing = Regex.IsMatch(l, @"^\s*(ELSE|ELSIF|END_\w+|UNTIL)\b", RegexOptions.IgnoreCase);
                        if (Indent(l) < baseIndent && !closing) break;
                        lines.Add(l);
                        if (Indent(l) < baseIndent && Regex.IsMatch(l, @"^\s*(END_\w+|UNTIL)\b", RegexOptions.IgnoreCase)) break;
                    }
                }
                while (lines.Count > 1 && lines[lines.Count - 1].Trim().Length == 0) lines.RemoveAt(lines.Count - 1);
                var r = string.Join("\r\n", lines).TrimEnd();
                if (restOfLine.Trim().Length > 0 && r.Trim() == restOfLine.Trim()) return null;
                return r;
            }

            // ------------------------------------------------------------ show, follow, dismiss

            void Show(System.Windows.Forms.Control s, IntPtr hwnd, int off, string text, POINT pt, string ghost, int id, Stopwatch sw, string source)
            {
                if (id != request) { Write($"#{id} dropped, a newer request exists"); return; }
                // only if the editor still looks the way it did when the request started
                if (FocusedSyn(out var h2) != s || h2 != hwnd || (SafeGet(s, "Text") as string) != text || Caret(s, text) != off)
                { Write($"#{id} dropped after {sw.ElapsedMilliseconds} ms, the text or caret changed"); return; }

                syn = s; focusHwnd = hwnd; offset = off; textAtShow = text; suggestion = ghost; caretAtShow = pt;
                if (off + "|" + text != seenFor) { seen.Clear(); seenFor = off + "|" + text; }
                if (!seen.Any(k => Same(k, ghost))) seen.Add(ghost);
                var area = TextAreaOf(s, hwnd) ?? s;
                var font = area.Font ?? s.Font;
                int lineH = SafeGet(area, "LineHeight") is int lh && lh > 0 ? lh : font.Height;
                // in the editor's own pixels, like the caret and the line height; the editor knows its character width
                float charW = SafeGet(s, "CharWidth") is int cw && cw > 0 ? cw : CharWidth(area, font);
                // TabWidth is in pixels in this editor (18 = 2 characters of 9 px)
                tabWidth = SafeGet(s, "TabWidth") is int tw && tw > 0 ? (tw > 8 && charW > 0 ? Math.Max(1, (int)Math.Round(tw / charW)) : tw) : 4;
                var lineStart = text.LastIndexOf('\n', Math.Max(0, off - 1)) + 1;
                if (off == 0) lineStart = 0;
                var col = Columns(text.Substring(lineStart, off - lineStart));
                var bg = area.BackColor; var fg = area.ForeColor;

                if (win == null)
                {
                    win = new GhostWindow();
                    var k = key == System.Windows.Forms.Keys.OemPeriod ? "." : key == System.Windows.Forms.Keys.Oemcomma ? "," : key.ToString();
                    win.HotkeyText = (mods == 0 ? "" : mods.ToString().Replace(", ", "+") + "+") + k;
                    win.ButtonsFromLines = cfg.Buttons ? cfg.ButtonsFromLines : 0;
                    // the mouse: a click on the suggestion or on its check mark takes it, the cross drops it, the arrows ask for another
                    win.Clicked += what => pkg.ui.BeginInvoke(new Action(() => Guard("click " + what, () =>
                    {
                        Write("click: " + what);
                        if (what == "accept") Accept(false);
                        else if (what == "another") Request(true, true);
                        else Dismiss("click on the cross");
                    })));
                }
                float areaDpi = 96; try { using (var g = area.CreateGraphics()) areaDpi = g.DpiY; } catch { }
                // further lines go where they will be after Tab - unless real code is there: then into a box right of that code
                var rows = ghost.Replace("\r\n", "\n").Split('\n').Length;
                var covered = text.Substring(lineStart).Replace("\r\n", "\n").Split('\n').Take(rows).ToList();     // caret line and the lines below
                int peekCols = rows > 1 && covered.Skip(1).Any(l => l.Trim().Length > 0) ? covered.Max(l => Columns(l)) + 4 : 0;
                // a block of three or more lines gets buttons, and those need a fixed place: always the box, left of it the buttons
                bool buttons = cfg.Buttons && rows >= cfg.ButtonsFromLines, again = off + "|" + text == peekFor;
                if (buttons && peekCols == 0) peekCols = covered.Max(l => Columns(l)) + 4;
                if (buttons) peekCols += 4;                                                       // room for the buttons left of the box
                // layout "column": every suggestion in one column right of the whole code, like a second table column
                if (column) peekCols = text.Replace("\r\n", "\n").Split('\n').Max(l => Columns(l)) + 4;
                // the box must stay inside the editor: for long lines or a narrow window it covers the line ends instead
                if (peekCols > 0 && charW > 0)
                {
                    int areaCols = (int)(area.ClientSize.Width / charW) - 1;
                    int boxCols = ghost.Replace("\r\n", "\n").Split('\n').Select((l, i) => Columns(l) + (i == 0 ? col : 0)).Max() + 2;
                    if (peekCols + boxCols > areaCols) peekCols = Math.Max(col + 2 + (buttons ? 4 : 0), areaCols - boxCols);
                }
                // another suggestion for the same place: the box and its buttons stay where they were, whatever its width,
                // so a second click on the arrows does not land in the new box (Thorsten, 2026-12-18)
                if (again && peekCols > 0 && lastPeek > 0) peekCols = lastPeek;
                lastPeek = peekCols; peekFor = off + "|" + text;
                win.SetContent(ghost, font, font.SizeInPoints * areaDpi / 72.0 * scale, lineH * scale, charW * (float)scale, col, bg, fg, peekCols, EditorColors(s, text));
                win.ShowAt(pt.X + dx, pt.Y + dy);
                follow.Start();
                Write($"#{id} shown after {sw.ElapsedMilliseconds} ms ({source}): caret px {pt.X},{pt.Y} offset {off} column {col}, font {font.Name} {font.SizeInPoints}pt, " +
                      $"line height {lineH}px, char width {charW:0.##}px, dpi {win.DpiScale:0.##}, zoom {Short(SafeGet(s, "ZoomFactor"), 8)}, tab {tabWidth}, {where}, {ghost.Split('\n').Length} line(s){(peekCols > 0 ? $" in a box at column {peekCols} (code below)" : "")}: {Short(ghost.Replace("\r\n", "⏎"), 120)}");
            }

            void Follow()
            {
                if (!Visible) { follow.Stop(); return; }
                if (!IdeInForeground()) { Dismiss("IDE in background"); return; }
                var s = FocusedSyn(out var hwnd);
                if (s != syn || hwnd != focusHwnd) { Dismiss("focus left the editor"); return; }
                var text = SafeGet(s, "Text") as string ?? "";
                if (text != textAtShow) { Dismiss("text changed"); return; }
                if (Caret(s, text) != offset) { Dismiss("caret moved"); return; }
                if (CaretScreen(s, hwnd, out var pt) && (pt.X != caretAtShow.X || pt.Y != caretAtShow.Y))
                {
                    Write($"caret moved on screen {caretAtShow.X},{caretAtShow.Y} -> {pt.X},{pt.Y} (scroll/zoom), window follows");
                    caretAtShow = pt;
                    win.ShowAt(pt.X + dx, pt.Y + dy);
                }
            }

            // ------------------------------------------------------------ the editor's own colours

            bool colorsLogged;

            /// <summary>The colour (and bold) the editor gives a keyword, a literal, a comment and a plain name, read 1:1 from its
            /// own tokens: SynEdControl.GetToken(offset) at the first such word in the editor's text. Empty when the editor does
            /// not tell; the suggestion then uses TwinCAT's default colours. The first time, the tokens are written to the log.</summary>
            Dictionary<char, (System.Drawing.Color, bool)> EditorColors(System.Windows.Forms.Control s, string text)
            {
                var res = new Dictionary<char, (System.Drawing.Color, bool)>();
                var log = colorsLogged ? null : new StringBuilder();
                try
                {
                    var getTok = AllMethods(s.GetType()).FirstOrDefault(m => m.Name == "GetToken" && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(int));
                    if (getTok == null) { log?.Append("no GetToken(int)"); return res; }
                    // the first offset of each kind of word in the editor's text
                    var at = new Dictionary<char, int>();
                    int pos = 0; bool inC = false;
                    foreach (var raw in text.Split('\n'))
                    {
                        int o = pos;
                        foreach (var (part, kind) in GhostWindow.Tokens(raw.TrimEnd('\r'), ref inC))
                        {
                            if (!at.ContainsKey(kind))
                            {
                                var m = kind == '-' ? Regex.Match(part, @"[A-Za-z_]\w*") : Regex.Match(part, @"\S");
                                if (m.Success) at[kind] = o + m.Index;
                            }
                            o += part.Length;
                        }
                        pos += raw.Length + 1;
                        if (at.Count == 4) break;
                    }
                    foreach (var kv in at)
                    {
                        object tok = null;
                        foreach (var off in new[] { kv.Value, kv.Value + 1 })
                        {
                            try { tok = getTok.Invoke(s, new object[] { off }); } catch (Exception ex) { log?.Append($" {kv.Key}: GetToken({off}) {Inner(ex)};"); }
                            if (tok != null) break;
                        }
                        if (tok == null) continue;
                        log?.Append($"\n  {kv.Key} at {kv.Value} \"{Short(text.Substring(kv.Value, Math.Min(12, text.Length - kv.Value)).Replace("\r\n", "⏎"), 12)}\": {tok.GetType().FullName} {{{Members(tok, 2)}}}");
                        if (TokenColor(tok, out var c, out var bold)) res[kv.Key] = (c, bold);
                    }
                }
                catch (Exception ex) { log?.Append(" " + Inner(ex)); }
                finally
                {
                    if (log != null)
                    {
                        colorsLogged = true;
                        Write("editor colours: " + (res.Count == 0 ? "none found, defaults" : string.Join(", ", res.Select(r => $"{r.Key}={r.Value.Item1.R:X2}{r.Value.Item1.G:X2}{r.Value.Item1.B:X2}{(r.Value.Item2 ? " bold" : "")}"))) + log);
                    }
                }
                return res;
            }

            /// <summary>A token's text colour: a Color member whose name is not about the background, directly on the token
            /// or one level down (a colour/style object of the token); bold from a Bold member or a Font.</summary>
            static bool TokenColor(object tok, out System.Drawing.Color color, out bool bold)
            {
                color = default; bold = false;
                bool found = false;
                foreach (var o in new[] { tok }.Concat(Children(tok)))
                {
                    foreach (var (name, v) in Values(o))
                    {
                        if (!found && v is System.Drawing.Color c && c.A > 0 && name.IndexOf("Back", StringComparison.OrdinalIgnoreCase) < 0) { color = c; found = true; }
                        else if (v is bool b && name.IndexOf("Bold", StringComparison.OrdinalIgnoreCase) >= 0) bold |= b;
                        else if (v is System.Drawing.Font f) bold |= f.Bold;
                        else if (v is System.Drawing.FontStyle fs) bold |= (fs & System.Drawing.FontStyle.Bold) != 0;
                    }
                    if (found) return true;
                }
                return false;
            }

            static IEnumerable<object> Children(object o) =>
                Values(o).Select(x => x.Item2).Where(v => v != null && !v.GetType().IsPrimitive && !(v is string) && !(v is System.Drawing.Color) && !v.GetType().IsEnum
                                                          && (v.GetType().Namespace ?? "").StartsWith("_3S", StringComparison.Ordinal));

            static IEnumerable<(string, object)> Values(object o)
            {
                const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                var list = new List<(string, object)>();
                if (o == null) return list;
                foreach (var p in o.GetType().GetProperties(all))
                    if (p.GetIndexParameters().Length == 0) try { list.Add((p.Name, p.GetValue(o, null))); } catch { }
                foreach (var f in o.GetType().GetFields(all))
                    try { list.Add((f.Name, f.GetValue(o))); } catch { }
                return list;
            }

            static string Members(object o, int depth)
            {
                if (o == null) return "null";
                return string.Join(", ", Values(o).Take(30).Select(x =>
                {
                    var v = x.Item2;
                    var inner = depth > 1 && v != null && (v.GetType().Namespace ?? "").StartsWith("_3S", StringComparison.Ordinal) && !v.GetType().IsEnum
                        ? v.GetType().Name + " {" + Members(v, depth - 1) + "}" : Short(v, 40);
                    return x.Item1 + "=" + inner;
                }));
            }

            void Dismiss(string why)
            {
                if (!Visible) return;
                follow.Stop();
                win.Hide();
                if (why != null) Write("dismissed: " + why);
            }

            static string FocusName(IntPtr hwnd)
            {
                try { return System.Windows.Forms.Control.FromChildHandle(hwnd)?.GetType().FullName ?? "no WinForms control"; } catch { return "?"; }
            }

            static float CharWidth(System.Windows.Forms.Control area, System.Drawing.Font font)
            {
                var flags = System.Windows.Forms.TextFormatFlags.NoPadding | System.Windows.Forms.TextFormatFlags.NoPrefix;
                // measured on the editor's own device context, so it is in the editor's pixels
                using (var g = area.CreateGraphics())
                {
                    var w = System.Windows.Forms.TextRenderer.MeasureText(g, "MMMMMMMMMMMMMMMMMMMM", font, new System.Drawing.Size(int.MaxValue, int.MaxValue), flags).Width;
                    return w / 20f;
                }
            }

            /// <summary>Screen columns of the text before the caret (tabs to the next multiple of the editor's TabWidth).</summary>
            int tabWidth = 4;
            int Columns(string s)
            {
                int c = 0;
                foreach (var ch in s) c = ch == '\t' ? (c / tabWidth + 1) * tabWidth : c + 1;
                return c;
            }

            // ------------------------------------------------------------ accept

            void Accept(bool word)
            {
                if (!Visible) return;
                // never change the text while the mouse button is down in the editor: its selection drag keeps a mark in the
                // text that the insert takes away, and the next move throws in SynEdControl.DoSingleDrag (Thorsten, 2026-12-19:
                // clicked on the suggestion, then quickly somewhere in the editor)
                if (pressedOn != IntPtr.Zero || System.Windows.Forms.Control.MouseButtons != System.Windows.Forms.MouseButtons.None)
                {
                    Write("accept refused: a mouse button is down in the editor");
                    Dismiss("click in the editor");
                    return;
                }
                var s = syn; var all = suggestion;
                var part = word ? Regex.Match(all, @"^(\s*\w+|\s*\S)").Value : all;
                if (part.Length == 0) part = all;
                follow.Stop(); win.Hide();
                var sw = Stopwatch.StartNew();
                var before = SafeGet(s, "Text") as string ?? "";
                if (before != textAtShow || Caret(s, before) != offset) { Write("accept refused: the editor changed"); return; }
                var nl = before.Contains("\r\n") ? "\r\n" : "\n";
                var ins = part.Replace("\r\n", "\n").Replace("\n", nl);
                var expected = before.Insert(offset, ins);

                var way = Insert(s, ins, before, expected);
                var after = SafeGet(s, "Text") as string ?? "";
                var caret = Caret(s, after);
                // repaint: the editor showed the inserted text only after the next Enter (0.63.225, with SelectNone + CaretPosition
                // after the insert - dropped again, the crash was a click during the insert, see OnMouse)
                Flush(s);
                Write($"accepted {(word ? "word" : "all")} via {way} in {sw.ElapsedMilliseconds} ms: text {(after == expected ? "as expected" : after == before ? "UNCHANGED" : "DIFFERENT (auto-indent?) " + Diff(expected, after))}, " +
                      $"caret {caret} (expected {offset + ins.Length})");

                // Ctrl+Right: the rest stays on screen at the new caret, like VS Code
                if (word && after == expected && part.Length < all.Length && caret == offset + ins.Length)
                {
                    var rest = all.Substring(part.Length);
                    var id = ++request;
                    if (CaretScreen(s, focusHwnd, out var pt)) Show(s, focusHwnd, caret, after, pt, rest, id, Stopwatch.StartNew(), "rest");
                }
            }

            /// <summary>After an insert from outside its key handling the editor keeps its delayed updates (line table, last
            /// physical line, queued jobs): the new lines were painted only at the next Enter, and a click-and-drag then threw
            /// in SynEdControl.DoSingleDrag (Thorsten, 2026-12-19). This runs what the editor runs after a key: the queued
            /// jobs, the line recalculation, the scroll bars, the caret update, a repaint. The editor's state before/after is logged.</summary>
            void Flush(System.Windows.Forms.Control s)
            {
                string State()
                {
                    string F(string n) { try { var v = s.GetType().GetField(n, BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(s); return n.TrimStart('_') + "=" + (v == null ? "null" : v is System.Collections.ICollection c ? "[" + c.Count + "]" : Short(v.ToString(), 30)); } catch { return n + "=?"; } }
                    return string.Join(" ", new[] { "_bDelayedUpdate", "_bDelayedMultilineUpdate", "_bDelayedRecalculateLastPhysicalLine", "_bQueuedScrollTo", "_bQueuedFireCaretEvent", "_queuedJobs", "_nLastPhysicalLine", "_nCaretLine", "_holdPosition" }.Select(F));
                }
                var was = State();
                var tried = new List<string>();
                void Call(string name, params object[] args)
                {
                    try
                    {
                        var m = AllMethods(s.GetType()).FirstOrDefault(x => x.Name == name && x.GetParameters().Length == args.Length);
                        if (m == null) { tried.Add(name + " missing"); return; }
                        m.Invoke(s, args); tried.Add(name);
                    }
                    catch (Exception ex) { tried.Add(name + " " + Inner(ex)); }
                }
                Call("QueuedJobMethod");
                Call("RecalculateLastPhysicalLine");
                Call("RecalculateVisibleLines");
                Call("UpdateScrollBars");
                Call("FinishCaretUpdate", true, true);
                try { (SafeGet(s, "TextArea") as System.Windows.Forms.Control)?.Invalidate(); s.Invalidate(true); } catch { }
                Write($"editor after insert: {was} -> {State()} ({string.Join(", ", tried)})");
            }

            /// <summary>Inserts at the caret as one undo step. Tries the ways in order and stops at the first that changed the text.</summary>
            string Insert(System.Windows.Forms.Control s, string ins, string before, string expected)
            {
                var undo = UndoManager(s);
                bool compound = false;
                try { undo?.GetType().GetMethod("BeginCompoundAction", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(undo, null); compound = undo != null; }
                catch (Exception ex) { Write("BeginCompoundAction: " + Inner(ex)); }
                var tried = new List<string>();
                try
                {
                    bool Changed() => (SafeGet(s, "Text") as string) != before;

                    if (forceInsert == null || forceInsert == "method")
                    {
                        foreach (var name in new[] { "InsertText", "InsertString", "Insert", "ReplaceSelection", "TypeText" })
                        {
                            var m = AllMethods(s.GetType()).FirstOrDefault(x => x.Name == name && x.GetParameters().Length == 1 && x.GetParameters()[0].ParameterType == typeof(string));
                            if (m == null) continue;
                            try { m.Invoke(s, new object[] { ins }); tried.Add(name + "()"); }
                            catch (Exception ex) { tried.Add(name + "() " + Inner(ex)); continue; }
                            if (Changed()) return "method " + name;
                        }
                    }
                    if (forceInsert == null || forceInsert == "selectedtext")
                    {
                        var p = s.GetType().GetProperty("SelectedText", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (p != null && p.CanWrite && string.IsNullOrEmpty(p.GetValue(s, null) as string))
                        {
                            try { p.SetValue(s, ins, null); tried.Add("SelectedText"); }
                            catch (Exception ex) { tried.Add("SelectedText " + Inner(ex)); }
                            if (Changed()) return "SelectedText";
                        }
                    }
                    if (forceInsert == null || forceInsert == "paste")
                    {
                        string clip = null; bool had = false;
                        try { had = System.Windows.Forms.Clipboard.ContainsText(); if (had) clip = System.Windows.Forms.Clipboard.GetText(); } catch { }
                        try
                        {
                            System.Windows.Forms.Clipboard.SetDataObject(ins, true, 10, 100);
                            var paste = AllMethods(s.GetType()).FirstOrDefault(m => m.Name == "Paste" && m.GetParameters().Length == 0);
                            if (paste != null) { paste.Invoke(s, null); tried.Add("Paste()"); }
                            if (Changed()) return "paste";
                        }
                        catch (Exception ex) { tried.Add("Paste " + Inner(ex)); }
                        finally
                        {
                            try { if (had && clip != null) System.Windows.Forms.Clipboard.SetText(clip); else System.Windows.Forms.Clipboard.Clear(); } catch { }
                        }
                    }
                    return "NOTHING (" + string.Join(", ", tried) + ")";
                }
                finally
                {
                    if (compound)
                        try { undo.GetType().GetMethod("EndCompoundAction", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)?.Invoke(undo, null); }
                        catch (Exception ex) { Write("EndCompoundAction: " + Inner(ex)); }
                    if (tried.Count > 1) Write("insert attempts: " + string.Join(", ", tried));
                }
            }

            static string Diff(string a, string b)
            {
                int i = 0; while (i < a.Length && i < b.Length && a[i] == b[i]) i++;
                return $"from offset {i}: expected \"{Short(a.Substring(i).Replace("\r\n", "⏎"), 40)}\", got \"{Short(b.Substring(i).Replace("\r\n", "⏎"), 40)}\"";
            }

            // ------------------------------------------------------------ what the editor offers

            void Probe(System.Windows.Forms.Control s)
            {
                try
                {
                    var sb = new StringBuilder();
                    sb.AppendLine($"Ghost text probe {DateTime.Now:yyyy-MM-dd HH:mm:ss}, bridge {BridgePackage.BridgeVersion}, process {Process.GetCurrentProcess().ProcessName}, 64-bit {Environment.Is64BitProcess}");
                    var chain = new List<string>();
                    for (var c = System.Windows.Forms.Control.FromChildHandle(GetFocus()); c != null; c = c.Parent) chain.Add(c.GetType().FullName);
                    sb.AppendLine("Focus chain: " + string.Join(" < ", chain));
                    Dump(sb, s.GetType());
                    var area = Descendants(s).FirstOrDefault(c => c.GetType().Name == "TextArea");
                    if (area != null) Dump(sb, area.GetType());
                    var undo = UndoManager(s);
                    if (undo != null) Dump(sb, undo.GetType());
                    // how the editor paints into its lines (for real inline ghost text): its extensions and the types around them
                    if (area != null && SafeGet(area, "Extensions") is System.Collections.IEnumerable exts)
                        foreach (var x in exts) if (x != null) { sb.AppendLine(); sb.AppendLine("TextArea extension: " + x.GetType().FullName); }
                    foreach (var t in SafeTypes(s.GetType().Assembly))
                        if (Regex.IsMatch(t.Name, "^(TextAreaExtension|ExtensionManager|LineInfo|Buffer|LineBackground|WrapGuide|Mark|IndentationGuideExtension)$")) Dump(sb, t);
                    var seen = new HashSet<Type>();
                    foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                    {
                        var an = a.GetName().Name ?? "";
                        if (an.StartsWith("System", StringComparison.Ordinal) || an.StartsWith("Microsoft", StringComparison.Ordinal) || an.StartsWith("mscorlib", StringComparison.Ordinal)) continue;
                        foreach (var t in SafeTypes(a))
                            if (Regex.IsMatch(t.Name, "InlineTextBox|Ghost|InlineHint|Adornment|TextDecorat|Overlay", RegexOptions.IgnoreCase) && seen.Add(t)) Dump(sb, t);
                    }
                    File.WriteAllText(probeFile, sb.ToString(), new UTF8Encoding(false));
                    Write("probe written: " + probeFile);
                }
                catch (Exception ex) { Write("probe: " + Inner(ex)); }
            }

            static void Dump(StringBuilder sb, Type t)
            {
                const BindingFlags all = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;
                sb.AppendLine();
                sb.AppendLine($"== {t.FullName}  [{t.Assembly.GetName().Name}]  base: {t.BaseType?.FullName}");
                sb.AppendLine("   interfaces: " + string.Join(", ", t.GetInterfaces().Select(i => i.Name)));
                for (var x = t; x != null && x != typeof(System.Windows.Forms.Control) && x != typeof(object); x = x.BaseType)
                {
                    try
                    {
                        foreach (var p in x.GetProperties(all)) sb.AppendLine($"   P {x.Name}.{p.Name} : {p.PropertyType.Name}{(p.CanWrite ? " (set)" : "")}");
                        foreach (var f in x.GetFields(all)) sb.AppendLine($"   F {x.Name}.{f.Name} : {f.FieldType.Name}");
                        foreach (var e in x.GetEvents(all)) sb.AppendLine($"   E {x.Name}.{e.Name} : {e.EventHandlerType?.Name}");
                        foreach (var m in x.GetMethods(all).Where(m => !m.IsSpecialName)) sb.AppendLine($"   M {x.Name}.{Sig(m)}");
                    }
                    catch (Exception ex) { sb.AppendLine("   (" + Inner(ex) + ")"); }
                }
            }
        }

        /// <summary>Borderless window that never takes the focus: the suggestion at the caret. Its empty parts let clicks through to
        /// the editor (fully transparent pixels of a layered window); a click on the suggestion takes it, and three small buttons
        /// beside its first line take it, ask for another one or drop it. The editor keeps the keyboard focus throughout.</summary>
        sealed class GhostWindow : Window
        {
            [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
            [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
            [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
            const int GWL_EXSTYLE = -20, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_NOACTIVATE = 0x08000000;
            const uint SWP_NOSIZE = 0x1, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10;
            const int WM_MOUSEACTIVATE = 0x21, MA_NOACTIVATE = 3;

            /// <summary>"accept", "another" or "dismiss".</summary>
            internal event Action<string> Clicked;
            internal string HotkeyText = "Alt+.";
            /// <summary>From how many lines the buttons show; 0 = never (Settings > Inline completion).</summary>
            internal int ButtonsFromLines = 3;
            Border anotherButton;
            bool hideLater;

            /// <summary>Hides the window - after the button is released when it is pressed on it, so the editor never sees half a click.</summary>
            internal new void Hide()
            {
                if (System.Windows.Input.Mouse.Captured == root && System.Windows.Input.Mouse.LeftButton == System.Windows.Input.MouseButtonState.Pressed && IsVisible) { hideLater = true; return; }
                hideLater = false; base.Hide();
            }

            void Release()
            {
                try { if (System.Windows.Input.Mouse.Captured == root) System.Windows.Input.Mouse.Capture(null); } catch { }
                if (hideLater) { hideLater = false; base.Hide(); }
            }

            readonly StackPanel lines = new StackPanel();
            readonly Grid root = new Grid();
            IntPtr hwnd;
            internal double DpiScale = 1;

            public GhostWindow()
            {
                WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; AllowsTransparency = true;
                Background = Brushes.Transparent; ShowInTaskbar = false; ShowActivated = false; Focusable = false;
                SizeToContent = SizeToContent.WidthAndHeight;
                try { Owner = Application.Current?.MainWindow; } catch { }
                root.Children.Add(lines);
                Content = root;
                // a press on the suggestion keeps the mouse until it is released: else a move with the button down over the
                // editor reaches it without its mouse-down, and the TwinCAT editor throws in SynEdControl.DoSingleDrag (2026-12-19)
                PreviewMouseLeftButtonDown += (s, e) => { try { System.Windows.Input.Mouse.Capture(root, System.Windows.Input.CaptureMode.SubTree); } catch { } };
                AddHandler(UIElement.MouseLeftButtonUpEvent, new System.Windows.Input.MouseButtonEventHandler((s, e) => Release()), true);
                LostMouseCapture += (s, e) => { if (hideLater && System.Windows.Input.Mouse.Captured == null) { hideLater = false; base.Hide(); } };
                SourceInitialized += (s, e) =>
                {
                    hwnd = new WindowInteropHelper(this).Handle;
                    SetWindowLong(hwnd, GWL_EXSTYLE, (GetWindowLong(hwnd, GWL_EXSTYLE) | WS_EX_TOOLWINDOW | WS_EX_NOACTIVATE) & ~WS_EX_TRANSPARENT);
                    // a click must not activate this window: the IDE and the editor keep the focus, the caret stays
                    HwndSource.FromHwnd(hwnd)?.AddHook((IntPtr h, int msg, IntPtr w, IntPtr l, ref bool handled) =>
                    {
                        if (msg == WM_MOUSEACTIVATE) { handled = true; return (IntPtr)MA_NOACTIVATE; }
                        return IntPtr.Zero;
                    });
                };
            }

            /// <summary>First line starts at the caret. The following lines start at column 0 where they would land after Tab,
            /// or - with peekCols > 0, when real code is below - in a framed box from that column on, right of the code, so nothing
            /// is hidden. fontPx, lineH and charW in device pixels of the screen.</summary>
            internal void SetContent(string ghost, System.Drawing.Font font, double fontPx, double lineH, float charW, int col, System.Drawing.Color bg, System.Drawing.Color fg, int peekCols,
                                     Dictionary<char, (System.Drawing.Color color, bool bold)> editorColors = null)
            {
                if (hwnd == IntPtr.Zero) new WindowInteropHelper(this).EnsureHandle();   // SourceInitialized sets hwnd and the styles
                try { DpiScale = VisualTreeHelper.GetDpi(this).DpiScaleX; } catch { DpiScale = 1; }
                double px = 1 / DpiScale;                                        // one device pixel in WPF units
                var family = new FontFamily(font.Name);
                double size = fontPx * px;                                       // the editor's font in WPF units
                // default: green text on a light green tint of the editor background (Thorsten, 2026-12-18), so a suggestion
                // stands out from real code; TCAGENT_GHOST_COLOR=grey gives VS Code's grey, #RRGGBB any text colour
                var spec = (ChatControl.TcSetting("TCAGENT_GHOST_COLOR") ?? "green").Trim();
                Color Mix(System.Drawing.Color a, Color b, double t) => Color.FromRgb((byte)(a.R + (b.R - a.R) * t), (byte)(a.G + (b.G - a.G) * t), (byte)(a.B + (b.B - a.B) * t));
                Color textColor; Color backColor;
                bool isGrey = spec.Equals("grey", StringComparison.OrdinalIgnoreCase) || spec.Equals("gray", StringComparison.OrdinalIgnoreCase);
                if (isGrey)
                { textColor = Mix(bg, Color.FromRgb(fg.R, fg.G, fg.B), 0.33); backColor = Color.FromRgb(bg.R, bg.G, bg.B); }
                else
                {
                    // dark green on light editors, light green on dark ones; contrast about 6:1 (light) and 8:1 (dark) against the tinted background
                    bool light = bg.R * 0.299 + bg.G * 0.587 + bg.B * 0.114 > 128;
                    textColor = light ? Color.FromRgb(0x1B, 0x6B, 0x2A) : Color.FromRgb(0x9B, 0xE8, 0xA6);
                    try { if (spec.StartsWith("#")) textColor = (Color)ColorConverter.ConvertFromString(spec); } catch { }
                    backColor = Mix(bg, Color.FromRgb(0x4C, 0xC0, 0x5A), light ? 0.12 : 0.18);
                }
                var back = new SolidColorBrush(backColor);
                var grey = new SolidColorBrush(textColor);
                var rows = ghost.Replace("\r\n", "\n").Split('\n');
                lines.Children.Clear();
                while (root.Children.Count > 1) root.Children.RemoveAt(1);
                // the code in the editor's colours (keywords blue, literals, comments) on the green tint (Thorsten, 2026-12-18);
                // TCAGENT_GHOST_SYNTAX=off or the grey look give plain one-colour text
                bool syntax = !isGrey && !string.Equals(ChatControl.TcSetting("TCAGENT_GHOST_SYNTAX"), "off", StringComparison.OrdinalIgnoreCase);
                bool lightSyn = bg.R * 0.299 + bg.G * 0.587 + bg.B * 0.114 > 128;
                var cKey = new SolidColorBrush(lightSyn ? Color.FromRgb(0x00, 0x00, 0xFF) : Color.FromRgb(0x56, 0x9C, 0xD6));
                var cLit = new SolidColorBrush(lightSyn ? Color.FromRgb(0x80, 0x80, 0x00) : Color.FromRgb(0xB5, 0xCE, 0xA8));
                var cCom = new SolidColorBrush(lightSyn ? Color.FromRgb(0x00, 0x80, 0x00) : Color.FromRgb(0x57, 0xA6, 0x4A));
                var cIdent = new SolidColorBrush(Color.FromRgb(fg.R, fg.G, fg.B));
                bool inComment = false;                                                        // a (* comment *) over several rows
                TextBlock Row(string t, double left)
                {
                    var tb = new TextBlock
                    {
                        FontFamily = family, FontSize = size, Foreground = syntax ? cIdent : grey, Background = back,
                        FontStyle = FontStyles.Normal, Height = lineH * px, LineHeight = lineH * px, LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
                        HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(left, 0, 0, 0),
                    };
                    t = t.Replace("\t", "    ");
                    if (!syntax) { tb.Text = t; return tb; }
                    foreach (var (part, kind) in Tokens(t, ref inComment))
                    {
                        var run = new System.Windows.Documents.Run(part);
                        // the colours the editor itself uses for this kind of text, read from its own tokens (1:1), else the defaults
                        if (editorColors != null && editorColors.TryGetValue(kind, out var ec))
                        {
                            run.Foreground = new SolidColorBrush(Color.FromRgb(ec.color.R, ec.color.G, ec.color.B));
                            if (ec.bold) run.FontWeight = FontWeights.Bold;
                        }
                        else if (kind == 'k') { run.Foreground = cKey; run.FontWeight = FontWeights.Bold; }
                        else if (kind == 'l') run.Foreground = cLit;
                        else if (kind == 'c') run.Foreground = cCom;
                        tb.Inlines.Add(run);
                    }
                    return tb;
                }
                // the buttons for a block of three or more lines: take it, another one, drop it. They stand outside the
                // suggestion, left of its box, one above the other, in the editor's normal colours (Thorsten, 2026-12-18)
                var fgB = new SolidColorBrush(Color.FromRgb(fg.R, fg.G, fg.B));
                var bgB = new SolidColorBrush(Color.FromRgb(bg.R, bg.G, bg.B));
                bool lightBg = bg.R * 0.299 + bg.G * 0.587 + bg.B * 0.114 > 128;
                var edge = new SolidColorBrush(lightBg ? Color.FromRgb(0xA0, 0xA0, 0xA0) : Color.FromRgb(0x70, 0x70, 0x70));
                var hoverBg = new SolidColorBrush(lightBg ? Color.FromRgb(0xE5, 0xF1, 0xFB) : Color.FromRgb(0x3E, 0x3E, 0x40));
                var hoverEdge = new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD7));
                bool mdl2 = Fonts.SystemFontFamilies.Any(f => f.Source == "Segoe MDL2 Assets");
                Border Button(string glyph, string fallback, Color? tint, string tip, string what)
                {
                    var b = new Border
                    {
                        Child = new TextBlock
                        {
                            Text = mdl2 ? glyph : fallback, FontFamily = new FontFamily(mdl2 ? "Segoe MDL2 Assets" : "Segoe UI Symbol"),
                            FontSize = Math.Max(9, lineH * px * 0.6), Foreground = tint.HasValue ? new SolidColorBrush(tint.Value) : fgB,
                            HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                        },
                        Background = bgB, BorderBrush = edge, BorderThickness = new Thickness(px), CornerRadius = new CornerRadius(2 * px),
                        Width = lineH * px * 1.3, Height = lineH * px - 2 * px, Margin = new Thickness(0, px, 0, px),
                        Cursor = System.Windows.Input.Cursors.Hand, ToolTip = tip, Focusable = false,
                    };
                    b.MouseEnter += (s, e) => { b.Background = hoverBg; b.BorderBrush = hoverEdge; };
                    b.MouseLeave += (s, e) => { b.Background = bgB; b.BorderBrush = edge; };
                    b.MouseLeftButtonDown += (s, e) => e.Handled = true;
                    b.MouseLeftButtonUp += (s, e) => { e.Handled = true; Clicked?.Invoke(what); };
                    return b;
                }
                StackPanel Toolbar()
                {
                    var bar = new StackPanel { Orientation = Orientation.Vertical, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
                    bar.Children.Add(Button("\uE8FB", "✓", lightBg ? Color.FromRgb(0x10, 0x7C, 0x10) : Color.FromRgb(0x6C, 0xCB, 0x5F), "Accept (Tab)", "accept"));
                    bar.Children.Add(anotherButton = Button("\uE72C", "↻", null, "Another suggestion (" + HotkeyText + ")", "another"));
                    bar.Children.Add(Button("\uE711", "✕", lightBg ? Color.FromRgb(0xC4, 0x2B, 0x1C) : Color.FromRgb(0xF1, 0x70, 0x7A), "Dismiss (Esc)", "dismiss"));
                    return bar;
                }
                bool buttons = ButtonsFromLines > 0 && rows.Length >= ButtonsFromLines;
                anotherButton = null;
                // a click on the suggestion itself takes it, too
                TextBlock Clickable(TextBlock t)
                {
                    t.Cursor = System.Windows.Input.Cursors.Hand; t.ToolTip = "Click or Tab to accept";
                    t.MouseLeftButtonDown += (s, e) => e.Handled = true;
                    t.MouseLeftButtonUp += (s, e) => { e.Handled = true; Clicked?.Invoke("accept"); };
                    return t;
                }

                // first line at the caret, where Tab puts it; with the box only an arrow there, the box holds the whole block
                lines.Children.Add(Clickable(Row(peekCols == 0 ? rows[0] : "→", col * charW * px)));
                if (peekCols == 0)
                {
                    // following lines from column 0, where they land - only when the lines there are empty
                    for (int i = 1; i < rows.Length; i++) lines.Children.Add(Clickable(Row(rows[i], 0)));
                }   // (three or more lines always come in the box, with the buttons)
                else
                {
                    // real code below: the whole block, as it will read after Tab (the caret line's columns as blanks), in a
                    // framed box right of that code, its top on the caret line - so the indentation of every line is visible
                    var peek = new StackPanel();
                    inComment = false;
                    // without the indentation all its lines share: a single line starts at the box's edge, not at the caret's
                    // column inside the box (Thorsten 2026-12-19: "warum so weit rechts")
                    int shift = col;
                    for (int i = 1; i < rows.Length; i++) if (rows[i].Trim().Length > 0) shift = Math.Min(shift, rows[i].Length - rows[i].TrimStart(' ').Length);
                    peek.Children.Add(Clickable(Row(new string(' ', col - shift) + rows[0], 0)));
                    for (int i = 1; i < rows.Length; i++) peek.Children.Add(Clickable(Row(rows[i].Length >= shift && rows[i].Substring(0, shift).Trim().Length == 0 ? rows[i].Substring(shift) : rows[i].TrimStart(' '), 0)));
                    // the buttons left of the box, at a place that does not depend on the suggestion's width
                    double barW = buttons ? lineH * px * 1.3 + 4 * px : 0;
                    var box = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(Math.Max(0, peekCols * charW * px - barW), 0, 0, 0) };
                    if (buttons) { var bar = Toolbar(); bar.Margin = new Thickness(0, 0, 4 * px, 0); box.Children.Add(bar); }
                    box.Children.Add(new Border
                    {
                        Child = peek, Background = back, BorderBrush = grey, BorderThickness = new Thickness(1, 0, 0, 0),
                        Padding = new Thickness(4 * px, 0, 4 * px, 0), VerticalAlignment = VerticalAlignment.Top,
                    });
                    root.Children.Add(box);
                }
                // the first line starts at the caret, the window starts at column 0
                lines.Tag = col * charW;
            }

            internal static readonly HashSet<string> Keywords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "IF","THEN","ELSIF","ELSE","END_IF","CASE","OF","END_CASE","FOR","TO","BY","DO","END_FOR","WHILE","END_WHILE","REPEAT","UNTIL","END_REPEAT",
                "EXIT","CONTINUE","RETURN","JMP","AND","OR","XOR","NOT","MOD","AND_THEN","OR_ELSE","VAR","VAR_INPUT","VAR_OUTPUT","VAR_IN_OUT","VAR_GLOBAL",
                "VAR_TEMP","VAR_STAT","VAR_INST","VAR_EXTERNAL","VAR_CONFIG","END_VAR","CONSTANT","RETAIN","PERSISTENT","AT","FUNCTION","END_FUNCTION",
                "FUNCTION_BLOCK","END_FUNCTION_BLOCK","PROGRAM","END_PROGRAM","METHOD","END_METHOD","PROPERTY","END_PROPERTY","INTERFACE","END_INTERFACE",
                "ACTION","END_ACTION","TYPE","END_TYPE","STRUCT","END_STRUCT","UNION","END_UNION","EXTENDS","IMPLEMENTS","ABSTRACT","FINAL","PUBLIC",
                "PRIVATE","PROTECTED","INTERNAL","THIS","SUPER","ARRAY","POINTER","REFERENCE","REF","REF=","ADR","SIZEOF","NEW","__NEW","__DELETE","__QUERYINTERFACE",
                "BOOL","BYTE","WORD","DWORD","LWORD","SINT","USINT","INT","UINT","DINT","UDINT","LINT","ULINT","REAL","LREAL","TIME","LTIME","DATE","LDATE",
                "TIME_OF_DAY","TOD","LTOD","DATE_AND_TIME","DT","LDT","STRING","WSTRING","ANY","ANY_NUM","ANY_INT","ANY_REAL","BIT",
            };

            /// <summary>Splits one row of ST into keywords (k), literals (l), comments (c) and the rest (-). A (* comment *)
            /// may go on in the next row.</summary>
            internal static List<(string, char)> Tokens(string t, ref bool inComment)
            {
                var list = new List<(string, char)>();
                int i = 0;
                if (inComment)
                {
                    int e = t.IndexOf("*)", StringComparison.Ordinal);
                    if (e < 0) { list.Add((t, 'c')); return list; }
                    list.Add((t.Substring(0, e + 2), 'c')); i = e + 2; inComment = false;
                }
                var rx = new Regex(@"\G(?:(?<c>//.*|\(\*.*?(\*\)|$))|(?<l>'(?:\$.|[^'])*'?|""(?:\$.|[^""])*""?|\b[A-Za-z_]+#[\w.#:\-+]+|\b\d+#[\w.]+|\b\d[\d_]*(?:\.\d+)?(?:[eE][-+]?\d+)?\b|\b(?:TRUE|FALSE)\b)|(?<w>[A-Za-z_]\w*)|(?<o>[\s\S]))", RegexOptions.IgnoreCase);
                var sb = new StringBuilder();
                void Flush() { if (sb.Length > 0) { list.Add((sb.ToString(), '-')); sb.Clear(); } }
                while (i < t.Length)
                {
                    var m = rx.Match(t, i);
                    if (!m.Success || m.Length == 0) { sb.Append(t[i++]); continue; }
                    if (m.Groups["c"].Success) { Flush(); list.Add((m.Value, 'c')); if (m.Value.StartsWith("(*") && !m.Value.EndsWith("*)")) inComment = true; }
                    else if (m.Groups["l"].Success) { Flush(); list.Add((m.Value, 'l')); }
                    else if (m.Groups["w"].Success && Keywords.Contains(m.Value)) { Flush(); list.Add((m.Value, 'k')); }
                    else sb.Append(m.Value);
                    i += m.Length;
                }
                Flush();
                return list;
            }

            /// <summary>While another suggestion is on its way the arrows button shows dots.</summary>
            internal void Busy(bool on)
            {
                if (anotherButton?.Child is TextBlock t)
                {
                    bool mdl2 = t.FontFamily.Source == "Segoe MDL2 Assets";
                    t.Text = on ? (mdl2 ? "\uE712" : "…") : (mdl2 ? "\uE72C" : "↻");
                }
            }

            internal void ShowAt(int caretX, int caretY)
            {
                double colPx = lines.Tag is float f ? f : 0;
                hideLater = false;
                if (!IsVisible) Show();
                SetWindowPos(hwnd, IntPtr.Zero, (int)Math.Round(caretX - colPx), caretY, 0, 0, SWP_NOSIZE | SWP_NOZORDER | SWP_NOACTIVATE);
            }
        }
    }
}
