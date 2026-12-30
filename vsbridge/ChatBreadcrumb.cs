// TcAgent Chat - readable TwinCAT tree paths (TcAgent-internal#575). The chat shows TIPC^Machine^Machine Project^POUs^FB as
// PLC › Machine › POUs › FB (src/TreePaths.cs): on cards as a breadcrumb, in tool lines as text. Tools and Copy keep the raw path.
//   click on a segment        selects that node in the Solution Explorer
//   Ctrl+click                opens the object in its editor (POUs, DUTs, GVLs)
//   …                         the hidden middle segments, as a menu
//   context menu / Ctrl+C     Copy readable path / Copy raw path (^) / Reveal in Solution Explorer / Open
//   Tab and arrow keys        move between the segments, Enter or Space activates
// Settings > General "Tree paths shown as" (TCAGENT_PATHS = readable | raw); raw shows the old ^ form everywhere.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;
using TcAgent;

namespace TcAgentBridge
{
    public sealed partial class BridgePackage
    {
        /// <summary>Selects the node of a raw tree path in the Solution Explorer (UI thread). Throws if it is not found.</summary>
        internal static void RevealInTree(string raw)
        {
            var dte = Microsoft.VisualStudio.Shell.Package.GetGlobalService(typeof(EnvDTE.DTE)) as EnvDTE80.DTE2 ?? throw new Exception("DTE not available");
            var r = new Dictionary<string, object>();
            var item = FindUiItem(dte, raw.Split('^'), r) ?? throw new Exception("not found in the Solution Explorer: " + TreePaths.Readable(raw));
            try { dte.ToolWindows.SolutionExplorer.Parent.Activate(); } catch { }
            item.Select(EnvDTE.vsUISelectionType.vsUISelectionTypeSelect);
        }

        /// <summary>Opens the object of a raw tree path in its editor (UI thread).</summary>
        internal static void OpenInEditor(string raw)
        {
            if (Instance == null) throw new Exception("TcAgent is not loaded in this IDE");
            Instance.Open(raw, null, 0, 0);
        }
    }

    public sealed partial class ChatControl
    {
        static DateTime pathsRead = DateTime.MinValue;
        static bool rawPaths;

        /// <summary>Whether paths are shown raw (Settings > General, TCAGENT_PATHS = raw); read again after 5 s.</summary>
        static bool RawPaths
        {
            get
            {
                if (DateTime.UtcNow - pathsRead > TimeSpan.FromSeconds(5))
                {
                    try { rawPaths = TreePaths.WantsRaw(TcSetting("TCAGENT_PATHS")); } catch { rawPaths = false; }
                    pathsRead = DateTime.UtcNow;
                }
                return rawPaths;
            }
        }

        /// <summary>The text with its tree paths in the readable form (unchanged with the raw setting); long paths shortened.</summary>
        static string ShowPaths(string text) => string.IsNullOrEmpty(text) || RawPaths ? text : TreePaths.ReplaceAll(text, 6);

        /// <summary>Adds the text to the inlines, every tree path in it as a breadcrumb (or the raw text with the raw setting)
        /// and every file path as a link (#596). mono: Consolas on a code background, tree paths left as text.</summary>
        void AddPathText(InlineCollection inlines, string text, bool mono = false)
        {
            if (string.IsNullOrEmpty(text)) return;
            var hits = (RawPaths || mono ? new List<(int Index, int Length)>() : TreePaths.Find(text)).Select(h => (h.Index, h.Length, Tree: true)).ToList();
            foreach (var f in FilePaths.Find(text, p => !IsRemotePath(p) && PathExists(p)))
                if (!hits.Any(h => f.Index < h.Index + h.Length && h.Index < f.Index + f.Length)) hits.Add((f.Index, f.Length, false));
            Run Plain(string t) { var r = new Run(t); if (mono) { r.FontFamily = new FontFamily("Consolas"); r.Background = CodeBack; } return r; }
            var at = 0;
            foreach (var (i, n, tree) in hits.OrderBy(h => h.Index))
            {
                if (i > at) inlines.Add(Plain(text.Substring(at, i - at)));
                if (tree) inlines.Add(new InlineUIContainer(Breadcrumb(text.Substring(i, n))) { BaselineAlignment = BaselineAlignment.Center });
                else inlines.Add(FileLink(text.Substring(i, n), mono));
                at = i + n;
            }
            if (at < text.Length) inlines.Add(Plain(text.Substring(at)));
        }

        // ------------------------------------------------------------------ file paths (#596)
        // the same scheme as the breadcrumbs: click = show in Explorer (the file selected), Ctrl+click = open with its app
        // (programs and scripts are never started: their folder is shown), right-click = copy / show / open.
        // A path that does not exist can only be copied.
        static readonly System.Collections.Concurrent.ConcurrentDictionary<string, (bool Ok, DateTime At)> existsCache =
            new System.Collections.Concurrent.ConcurrentDictionary<string, (bool, DateTime)>(StringComparer.OrdinalIgnoreCase);

        // D:/a/b as D:\a\b: explorer.exe /select does not take slashes
        static string ExpandPath(string p) => Environment.ExpandEnvironmentVariables(p ?? "").Replace('/', '\\');

        /// <summary>A network path (\\server\share or a mapped network drive): never touched while the text is drawn - the check
        /// could hang the IDE and makes Windows sign in to the server named in the text (NTLM); it runs only on a click.</summary>
        static bool IsRemotePath(string p)
        {
            try
            {
                var x = ExpandPath(p);
                if (x.StartsWith(@"\\", StringComparison.Ordinal) || x.StartsWith("//", StringComparison.Ordinal)) return true;
                return x.Length >= 2 && x[1] == ':' && new System.IO.DriveInfo(x.Substring(0, 1)).DriveType == System.IO.DriveType.Network;
            }
            catch { return true; }
        }

        /// <summary>Whether the file or folder exists (remembered 30 s; the text is drawn again while an answer streams).</summary>
        static bool PathExists(string p)
        {
            if (existsCache.TryGetValue(p, out var c) && DateTime.UtcNow - c.At < TimeSpan.FromSeconds(30)) return c.Ok;
            bool ok;
            try { var x = ExpandPath(p); ok = System.IO.File.Exists(x) || System.IO.Directory.Exists(x); } catch { ok = false; }
            if (existsCache.Count > 2000) existsCache.Clear();
            existsCache[p] = (ok, DateTime.UtcNow);
            return ok;
        }

        static string FolderOf(string p) { try { return FilePaths.NearestFolder(ExpandPath(p), System.IO.Directory.Exists); } catch { return null; } }

        Hyperlink FileLink(string path, bool mono, string shown = null)
        {
            var link = new Hyperlink(new Run(shown ?? path)) { TextDecorations = null, Cursor = Cursors.Hand };
            if (mono) { link.FontFamily = new FontFamily("Consolas"); link.Background = CodeBack; }
            link.SetResourceReference(TextElement.ForegroundProperty, EnvironmentColors.ControlLinkTextBrushKey);
            link.MouseEnter += (s, e) => link.TextDecorations = TextDecorations.Underline;
            link.MouseLeave += (s, e) => link.TextDecorations = null;
            var remote = IsRemotePath(path);
            var exists = remote || PathExists(path);
            link.ToolTip = remote
                ? path + "\nNetwork path - click: show in Explorer · Ctrl+click: open · right-click: copy"
                : exists
                ? path + "\nClick: show in Explorer · Ctrl+click: open" + (FilePaths.IsRunnable(path) ? " (a program: only its folder is shown)" : "") + " · right-click: copy"
                : path + "\n(not found on this PC) click: copy the path · right-click: show its folder";
            void Go(bool open)
            {
                void Act(bool ok) { if (!ok) CopyFilePath(path); else if (open) OpenFilePath(path); else RevealFilePath(path); }
                if (!remote) { Act(PathExists(path)); return; }
                // a network path is checked only now, off the UI thread (an unreachable server must not hang the IDE)
                status.Text = "Looking for " + path + " …";
                System.Threading.Tasks.Task.Run(() => PathExists(path)).ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => Act(!t.IsFaulted && t.Result))));
            }
            void ShowOrFolder()
            {
                void Act(bool ok, string folder) { if (ok) RevealFilePath(path); else if (folder != null) RevealFilePath(folder); else CopyFilePath(path); }
                if (!remote) { var ok = PathExists(path); Act(ok, ok ? null : FolderOf(path)); return; }
                status.Text = "Looking for " + path + " …";
                System.Threading.Tasks.Task.Run(() => { var ok = PathExists(path); return (ok, ok ? null : FolderOf(path)); })
                    .ContinueWith(t => Dispatcher.BeginInvoke(new Action(() => { if (t.IsFaulted) CopyFilePath(path); else Act(t.Result.Item1, t.Result.Item2); })));
            }
            link.Click += (s, e) => Go((Keyboard.Modifiers & ModifierKeys.Control) != 0);
            var menu = new ContextMenu();
            MenuItem Item(string header, Action act, bool on = true)
            {
                var mi = new MenuItem { Header = header, IsEnabled = on };
                mi.Click += (s, e) => act();
                menu.Items.Add(mi);
                return mi;
            }
            Item("Copy path", () => CopyFilePath(path));
            var show = Item("Show in Explorer", ShowOrFolder, exists);
            var openIt = Item(FilePaths.IsRunnable(path) ? "Open (a program: shows its folder)" : "Open", () => Go(true), exists);
            // a file that is not there (yet): its nearest existing folder; looked up when the menu opens, a network path only on the click
            if (!remote) menu.Opened += (s, e) =>
            {
                var here = PathExists(path);
                var folder = here ? null : FolderOf(path);
                show.Header = here ? "Show in Explorer" : "Show folder in Explorer";
                show.ToolTip = folder;
                show.IsEnabled = here || folder != null;
                openIt.IsEnabled = here;
            };
            link.ContextMenu = MenuIcons.On(menu);
            return link;
        }

        void CopyFilePath(string path)
        {
            try { Clipboard.SetText(path); status.Text = "Path copied: " + path; }
            catch (Exception ex) { status.Text = "Could not copy: " + ex.Message; }
        }

        void RevealFilePath(string path)
        {
            try
            {
                var x = ExpandPath(path);
                if (System.IO.Directory.Exists(x)) System.Diagnostics.Process.Start(SystemPrograms.Explorer, "\"" + x + "\"");
                else if (System.IO.File.Exists(x)) System.Diagnostics.Process.Start(SystemPrograms.Explorer, "/select,\"" + x + "\"");
                else { CopyFilePath(path); return; }
                status.Text = "Shown in Explorer: " + path;
            }
            catch (Exception ex) { status.Text = "Could not show it: " + ex.Message; }
        }

        /// <summary>A link in an answer: a web page in the browser, a file by the same rules as every other path in the chat.
        /// The text of an answer can repeat what stood in a file or on a web page, so a click never starts a program.</summary>
        void OpenLink(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u)) return;
            try
            {
                if (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps) System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true });
                else if (u.IsFile && !u.IsUnc) OpenFilePath(u.LocalPath);
                else if (u.IsFile) { CopyFilePath(u.LocalPath); }     // another computer: Windows would sign in there
            }
            catch (Exception ex) { status.Text = "Could not open it: " + ex.Message; }
        }

        void OpenFilePath(string path)
        {
            var x = ExpandPath(path);
            // never start a program or script from a link in the chat
            if (System.IO.Directory.Exists(x) || FilePaths.IsRunnable(x)) { RevealFilePath(path); return; }
            try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(x) { UseShellExecute = true }); status.Text = "Opened: " + path; }
            catch (Exception ex) { status.Text = "Could not open it: " + ex.Message; }
        }

        /// <summary>A breadcrumb for a raw tree path: clickable segments, "…" for the hidden middle, a context menu.</summary>
        internal FrameworkElement Breadcrumb(string raw)
        {
            var segs = TreePaths.Split(raw);
            var shown = TreePaths.Shorten(segs, 6, out var hidden);
            var readable = string.Join(TreePaths.Separator, segs.Select(s => s.Text));
            var panel = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, ToolTip = readable + "\n" + raw };
            KeyboardNavigation.SetDirectionalNavigation(panel, KeyboardNavigationMode.Cycle);
            AutomationName(panel, readable);

            for (var i = 0; i < shown.Count; i++)
            {
                var seg = shown[i];
                if (i > 0)
                {
                    var sep = new TextBlock { Text = "\u203A", Margin = new Thickness(4, 0, 4, 1), Opacity = 0.55, VerticalAlignment = VerticalAlignment.Center };
                    sep.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                    panel.Children.Add(sep);
                }
                var last = i == shown.Count - 1;
                var b = SegmentButton(seg.Text, last);
                if (seg.Raw == null)
                {
                    b.ToolTip = string.Join(TreePaths.Separator, hidden.Select(h => h.Text));
                    b.Click += (s, e) =>
                    {
                        var menu = new ContextMenu { PlacementTarget = b, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
                        foreach (var h in hidden)
                        {
                            var mi = new MenuItem { Header = h.Text, ToolTip = "Show in Solution Explorer (Ctrl+click: open)" };
                            var hr = h.Raw;
                            mi.Click += (s2, e2) => Reveal(hr, (Keyboard.Modifiers & ModifierKeys.Control) != 0);
                            menu.Items.Add(mi);
                        }
                        menu.IsOpen = true;
                    };
                }
                else
                {
                    var r = seg.Raw;
                    b.ToolTip = "Show in Solution Explorer · Ctrl+click: open in the editor\n" + TreePaths.Readable(r);
                    b.Click += (s, e) => Reveal(r, (Keyboard.Modifiers & ModifierKeys.Control) != 0);
                }
                b.PreviewKeyDown += (s, e) =>
                {
                    if (e.Key == Key.C && (Keyboard.Modifiers & ModifierKeys.Control) != 0) { CopyPath(raw, false); e.Handled = true; }
                };
                panel.Children.Add(b);
            }

            var cm = new ContextMenu();
            void Item(string header, Action act) { var mi = new MenuItem { Header = header }; mi.Click += (s, e) => act(); cm.Items.Add(mi); }
            Item("Copy readable path", () => CopyPath(readable, true));
            Item("Copy raw path (^)", () => CopyPath(raw, false));
            cm.Items.Add(new Separator());
            Item("Reveal in Solution Explorer", () => Reveal(raw, false));
            Item("Open in the editor", () => Reveal(raw, true));
            panel.ContextMenu = MenuIcons.On(cm);
            return panel;
        }

        // the pills (variant A of the mockup, Thorsten 2026-12-18): a rounded chip per segment, the last one stronger;
        // half-transparent so they fit the light and the dark theme
        static readonly Brush PillBack = Freeze(new SolidColorBrush(Color.FromArgb(0x22, 0x80, 0x80, 0x80)));
        static readonly Brush PillHover = Freeze(new SolidColorBrush(Color.FromArgb(0x44, 0x80, 0x80, 0x80)));
        static readonly Brush PillLast = Freeze(new SolidColorBrush(Color.FromArgb(0x38, 0x3A, 0x86, 0xD8)));
        static readonly Brush PillLastHover = Freeze(new SolidColorBrush(Color.FromArgb(0x60, 0x3A, 0x86, 0xD8)));
        static ControlTemplate pillTemplate;

        static ControlTemplate PillTemplate()
        {
            if (pillTemplate != null) return pillTemplate;
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(9));
            border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            border.SetBinding(Border.PaddingProperty, new System.Windows.Data.Binding("Padding") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            var content = new FrameworkElementFactory(typeof(ContentPresenter));
            content.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(content);
            pillTemplate = new ControlTemplate(typeof(Button)) { VisualTree = border };
            pillTemplate.Seal();
            return pillTemplate;
        }

        static Button SegmentButton(string text, bool last)
        {
            var t = new TextBlock { Text = text, FontWeight = last ? FontWeights.SemiBold : FontWeights.Normal, FontSize = 12 };
            var normal = last ? PillLast : PillBack;
            var hover = last ? PillLastHover : PillHover;
            var b = new Button
            {
                Content = t, Template = PillTemplate(), MinHeight = 0, Padding = new Thickness(7, 0, 7, 1), Margin = new Thickness(0, 1, 0, 1), Background = normal,
                BorderThickness = new Thickness(0), Cursor = Cursors.Hand, Focusable = true, VerticalAlignment = VerticalAlignment.Center
            };
            b.SetResourceReference(ForegroundProperty, EnvironmentColors.ControlLinkTextBrushKey);
            b.MouseEnter += (s, e) => b.Background = hover;
            b.MouseLeave += (s, e) => b.Background = normal;
            b.GotKeyboardFocus += (s, e) => t.TextDecorations = TextDecorations.Underline;
            b.LostKeyboardFocus += (s, e) => t.TextDecorations = null;
            AutomationName(b, text);
            return b;
        }

        static void AutomationName(DependencyObject o, string name) => System.Windows.Automation.AutomationProperties.SetName(o, name);

        void Reveal(string raw, bool open)
        {
            try
            {
                // the agent left out the middle of the path (#643): look the object up in the open solution
                if (TreePaths.IsAbbreviated(raw))
                {
                    var hits = TreePaths.Complete(raw, BridgePackage.TreeIndex().Select(n => n.Raw));
                    if (hits.Count != 1)
                    {
                        status.Text = "The answer shortened this path with \u2026 - " + (hits.Count == 0 ? "no object found that fits" : hits.Count + " objects fit") + ": " + TreePaths.Readable(raw);
                        return;
                    }
                    raw = hits[0];
                }
                if (open) BridgePackage.OpenInEditor(raw); else BridgePackage.RevealInTree(raw);
                status.Text = (open ? "Opened " : "Shown in the Solution Explorer: ") + TreePaths.Readable(raw);
            }
            catch (Exception ex) { status.Text = (open ? "Could not open " : "Could not show ") + TreePaths.Readable(raw) + " - " + ex.Message; }
        }

        void CopyPath(string text, bool readable)
        {
            try { Clipboard.SetText(text); status.Text = readable ? "Readable path copied." : "Raw path copied: " + text; }
            catch (Exception ex) { status.Text = "Could not copy: " + ex.Message; }
        }
    }
}
