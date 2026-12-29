// TcAgentBridge - new versions and About in the TcAgent Chat: the notices above the conversation, What's new and About TcAgent.
// The work is done by TcAgent.exe update / about (src/Updates.cs) in the background, after the IDE has loaded; a request that
// fails shows nothing. Downloading and installing start only on a click; the XAE Shell installs from the ZIP as documented.
// SPDX-License-Identifier: MIT
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    public sealed partial class ChatControl
    {
        const string ReleasesUrl = "https://github.com/ThorstenBrach/TcAgent/releases/latest";
        const string RepoUrl = "https://github.com/ThorstenBrach/TcAgent";

        readonly StackPanel notices = new StackPanel();
        readonly Ellipse updateDot = new Ellipse { Width = 6, Height = 6, Fill = AccentBrush, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 1, 2, 0), Visibility = Visibility.Collapsed };
        Dictionary<string, object> update;       // the last answer of TcAgent.exe update check
        Border updateStrip, sourcesStrip, builtinStrip;
        Dictionary<string, object> builtin;      // the last answer of TcAgent.exe update builtin
        bool checksStarted;

        static string S(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) ? v as string : null;
        static bool B(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) && v is bool b && b;
        static IEnumerable<Dictionary<string, object>> List(Dictionary<string, object> d, string k) =>
            (d != null && d.TryGetValue(k, out var v) ? v as IEnumerable : null)?.OfType<Dictionary<string, object>>() ?? Enumerable.Empty<Dictionary<string, object>>();

        static bool InXaeShell
        {
            get { try { return Process.GetCurrentProcess().ProcessName.IndexOf("TcXaeShell", StringComparison.OrdinalIgnoreCase) >= 0; } catch { return false; } }
        }

        // TcAgent.exe answers in JSON; an older server without these commands gives nothing usable - then there is simply no notice
        static async Task<Dictionary<string, object>> Ask(string args, string sln = null)
        {
            var exe = TcUnitControl.TcAgentExe();
            if (exe == null) return null;
            return await Task.Run(() =>
            {
                try { return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(PromptsCli(exe, args, sln) ?? ""); }
                catch { return null; }
            });
        }

        // once per window, when the IDE has loaded and the agent had its start
        async void StartChecks()
        {
            if (checksStarted) return;
            checksStarted = true;
            try
            {
                await (ideLoaded = ideLoaded ?? WaitForIde());
                await Task.Delay(15000);
                ShowUpdate(await Ask("update check --json --current " + BridgePackage.BridgeVersion));
                var src = await Ask("update sources --json", TcUnitControl.SolutionPath());
                var items = src != null && src.TryGetValue("items", out var o) ? (o as IEnumerable)?.OfType<object>().Count() ?? 0 : 0;
                if (items > 0) ShowSourcesNotice(items);
                ShowBuiltin(await Ask("update builtin --json"));
                await CheckLocalBuild(false);       // a test build in TCAGENT_UPDATE_FOLDER (ChatInstall.cs)
            }
            catch (Exception ex) { BridgePackage.Instance?.LogLine("Update check: " + ex.Message); }
        }

        void ShowUpdate(Dictionary<string, object> r)
        {
            if (r == null) return;
            update = r;
            updateDot.Visibility = B(r, "available") ? Visibility.Visible : Visibility.Collapsed;
            if (updateStrip != null) { notices.Children.Remove(updateStrip); updateStrip = null; }
            if (!B(r, "notify")) return;
            updateStrip = Strip(AccentBrush, new[] { new Run("TcAgent " + S(r, "latest")) { FontWeight = FontWeights.SemiBold }, new Run($" is available (you have {S(r, "current")})") },
                                "What's new …", true, ShowWhatsNew, () => { notices.Children.Remove(updateStrip); updateStrip = null; });
            notices.Children.Insert(0, updateStrip);
        }

        void ShowSourcesNotice(int items)
        {
            if (sourcesStrip != null) notices.Children.Remove(sourcesStrip);
            var text = items == 1 ? "1 installed item has a newer version in its source" : $"{items} installed items have newer versions in their sources";
            sourcesStrip = Strip(WarnBrush, new[] { new Run(text) }, "Show", false, () =>
            {
                try { BridgePackage.Instance?.ShowKnowledge(true); KnowledgeControl.Instance?.ShowSources(); } catch (Exception ex) { status.Text = "Knowledge window: " + ex.Message; }
            }, () => { notices.Children.Remove(sourcesStrip); sourcesStrip = null; });
            notices.Children.Add(sourcesStrip);
        }

        // ------------------------------------------------------------------ newer built-in knowledge (src/BuiltInKnowledge.cs)
        void ShowBuiltin(Dictionary<string, object> r)
        {
            if (r == null) return;
            builtin = r;
            if (builtinStrip != null) { notices.Children.Remove(builtinStrip); builtinStrip = null; }
            if (!B(r, "notify")) return;
            builtinStrip = Strip(AccentBrush, new[] { new Run("TcAgent knowledge " + S(r, "latest")) { FontWeight = FontWeights.SemiBold },
                                                      new Run($" is available - newer skills, workflows and prompts (you have {S(r, "version") ?? "?"})") },
                                 "What's new …", true, ShowBuiltinNews, () => { notices.Children.Remove(builtinStrip); builtinStrip = null; });
            notices.Children.Add(builtinStrip);
        }

        // what changed, then the user takes it over, skips it or decides later - nothing changes by itself
        void ShowBuiltinNews()
        {
            var r = builtin;
            var offer = r != null && r.TryGetValue("offer", out var o) ? o as Dictionary<string, object> : null;
            var version = S(offer, "version");
            if (version == null) return;
            var w = Dialog("TcAgent knowledge", 560, 520);
            var head = new StackPanel { Margin = new Thickness(12, 10, 12, 6) };
            head.Children.Add(new TextBlock { Text = "TcAgent knowledge " + version, FontSize = 15, FontWeight = FontWeights.SemiBold });
            head.Children.Add(new TextBlock { Text = $"you have {S(r, "version") ?? "?"} ({S(r, "why")})" + (S(offer, "needs") is string n ? $" · needs TcAgent {n}" : ""), Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
            var doc = new FlowDocument { PagePadding = new Thickness(0), FontFamily = new FontFamily("Segoe UI"), FontSize = 12.5 };
            doc.SetResourceReference(FlowDocument.ForegroundProperty, ThemedDialogColors.WindowPanelTextBrushKey);
            foreach (var rel in List(offer, "releases")) AddNotes(doc, S(rel, "version"), S(rel, "notes"));
            var notes = new FlowDocumentScrollViewer { Document = doc, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(12, 0, 12, 6) };
            var state = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 0, 12, 2) };
            var blocked = offer.TryGetValue("blocked", out var bo) ? bo as Dictionary<string, object> : null;
            var hint = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.7, Margin = new Thickness(12, 0, 12, 8),
                                       Text = "Skills and workflows are instructions to the agent - read what changed before you take it over. Your own copies stay as they are; " +
                                              "the Knowledge window shows where the original changed. About TcAgent goes back to the version before." +
                                              (blocked != null ? $"\nKnowledge {S(blocked, "version")} needs TcAgent {S(blocked, "needs")} - update TcAgent for it." : "") };
            var use = CardButton("Use " + version, true);
            use.Click += async (s, e) =>
            {
                use.IsEnabled = false; state.ClearValue(TextBlock.ForegroundProperty); state.Text = "Taking it over …";
                var res = await Ask($"update builtin apply {version} --json");
                use.IsEnabled = true;
                if (res == null || S(res, "error") is string err && S(res, "version") == null) { state.Foreground = ErrorBrush; state.Text = S(res, "error") ?? "Could not take it over."; return; }
                ShowBuiltin(res);
                if (S(res, "version") != version) { state.Foreground = ErrorBrush; state.Text = S(res, "error") ?? $"Still {S(res, "version")}: {S(res, "why")}"; return; }
                state.Foreground = OkBrush; state.Text = $"✓ Knowledge {version} is the built-in level now - the agent uses it from its next request.";
                use.Visibility = Visibility.Collapsed;
            };
            var skip = CardButton("Skip this version");
            skip.ToolTip = "No notice for this version; a newer one is shown again";
            skip.Click += async (s, e) => { await Ask("update builtin skip " + version); r["notify"] = false; ShowBuiltin(r); w.Close(); };
            var later = CardButton("Later");
            later.IsCancel = true;
            later.Click += (s, e) => w.Close();
            var bar = new DockPanel { Margin = new Thickness(12, 4, 12, 10), LastChildFill = false };
            DockPanel.SetDock(use, Dock.Left); bar.Children.Add(use);
            DockPanel.SetDock(later, Dock.Right); bar.Children.Add(later);
            DockPanel.SetDock(skip, Dock.Right); bar.Children.Add(skip);
            var root = new DockPanel();
            DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(bar, Dock.Bottom); DockPanel.SetDock(hint, Dock.Bottom); DockPanel.SetDock(state, Dock.Bottom);
            root.Children.Add(head); root.Children.Add(bar); root.Children.Add(hint); root.Children.Add(state); root.Children.Add(notes);
            w.Content = root;
            w.ShowDialog();
        }

        // a card above the conversation: a colored mark, the text, one button, ✕ (for this session); look: TaStyle.cs (#686)
        Border Strip(Brush edge, Run[] text, string button, bool primary, Action act, Action close)
        {
            var line = new DockPanel();
            var x = new Button { Content = "✕", Width = 26, MinHeight = 26, Padding = new Thickness(0), Margin = new Thickness(4, 0, 0, 0), BorderThickness = new Thickness(0), Background = Brushes.Transparent, ToolTip = "Close" };
            x.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            x.Click += (s, e) => close();
            var b = CardButton(button, primary);
            b.Margin = new Thickness(10, 0, 0, 0); b.MinHeight = 26; b.VerticalAlignment = x.VerticalAlignment = VerticalAlignment.Center;
            b.Click += (s, e) => act();
            var mark = new Border { Width = 4, CornerRadius = new CornerRadius(2), Background = edge, Margin = new Thickness(0, 3, 10, 3) };
            DockPanel.SetDock(mark, Dock.Left); line.Children.Add(mark);
            DockPanel.SetDock(x, Dock.Right); line.Children.Add(x);
            DockPanel.SetDock(b, Dock.Right); line.Children.Add(b);
            var t = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
            t.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            t.Inlines.AddRange(text);
            line.Children.Add(t);
            var card = new Border { Child = line, Background = AgentBubble, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(8, 5, 6, 5), Margin = new Thickness(8, 4, 8, 2) };
            card.SetResourceReference(Border.BorderBrushProperty, SystemParameters.HighContrast ? (object)EnvironmentColors.ToolWindowBorderBrushKey : "Ta.Line");
            return card;
        }

        // asked by the user, so the answer is a dialog in any case - never only the small status line
        async Task CheckNow()
        {
            status.Text = "Looking for a new version …";
            var r = await Ask("update check --json --force --current " + BridgePackage.BridgeVersion);
            status.Text = "";
            if (r == null) { Message("TcAgent update", "Could not check for updates: this TcAgent.exe has no update command."); return; }
            r["notify"] = B(r, "available");         // asked for it: a skipped version counts again
            ShowUpdate(r);
            await CheckLocalBuild(true);
            if (S(r, "error") is string e) Message("TcAgent update", "Could not check for updates:\n" + e);
            else if (B(r, "available")) ShowWhatsNew();
            else if (localBuild != null)
                Message("TcAgent update", $"TcAgent {BridgePackage.BridgeVersion} is up to date on GitHub. " + "\n" + $"{S(localBuild, "label")}" +
                        (B(localBuild, "rebuilt") ? " is the same version built again." : " is newer.") + " Install it now, or later with Install … above the conversation.",
                        "Install test build …", InstallLocalBuild);
            else Message("TcAgent update", $"TcAgent {BridgePackage.BridgeVersion} is up to date.");
        }

        // above the dialog that is open (About), otherwise above the IDE
        static Window ActiveOwner => Application.Current?.Windows.OfType<Window>().FirstOrDefault(x => x.IsActive) ?? Application.Current?.MainWindow;

        static Window Dialog(string title, double width, double height)
        {
            var w = new Window { Title = title, Icon = BridgePackage.AppIcon, Width = width, Height = height, MinWidth = 380, MinHeight = 300, ShowInTaskbar = false, Owner = ActiveOwner,
                                 WindowStartupLocation = WindowStartupLocation.CenterOwner, ResizeMode = ResizeMode.CanResizeWithGrip };
            if (Application.Current != null) ThemedDialogStyleLoader.SetUseDefaultThemedDialogStyles(w, true);
            w.SetResourceReference(BackgroundProperty, ThemedDialogColors.WindowPanelBrushKey);
            w.SetResourceReference(ForegroundProperty, ThemedDialogColors.WindowPanelTextBrushKey);
            TaStyle.Apply(w);
            return w;
        }

        static Button OkButton(Window w)
        {
            var ok = CardButton("OK", true);
            ok.IsCancel = true; ok.IsDefault = true; ok.Margin = new Thickness(0); ok.MinWidth = 76;
            ok.Click += (s, e) => w.Close();
            return ok;
        }

        // a short answer with OK
        // action: a button before OK (e.g. "Install …") that closes the dialog and then runs act
        static void Message(string title, string text, string action = null, Action act = null)
        {
            var w = Dialog(title, action == null ? 380 : 440, 160);
            w.MinHeight = 0; w.SizeToContent = SizeToContent.Height; w.ResizeMode = ResizeMode.NoResize;
            var sp = new StackPanel { Margin = new Thickness(14, 12, 14, 10) };
            sp.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap });
            var run = false;
            var bar = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            Button ok;
            if (action != null && act != null)
            {
                var go = CardButton(action, true);
                go.Margin = new Thickness(0, 0, 6, 0); go.MinWidth = 0; go.IsDefault = true;
                go.Click += (s, e) => { run = true; w.Close(); };
                bar.Children.Add(go);
                ok = CardButton("Close");
                ok.IsCancel = true; ok.Margin = new Thickness(0); ok.MinWidth = 76;
                ok.Click += (s, e) => w.Close();
            }
            else ok = OkButton(w);
            bar.Children.Add(ok);
            sp.Children.Add(bar);
            w.Content = sp;
            w.ShowDialog();
            if (run) act();
        }

        // a long text to read and copy, with OK
        internal static void TextDialog(string title, string text)
        {
            var w = Dialog(title, 720, 560);
            var box = new TextBox { Text = text, IsReadOnly = true, TextWrapping = TextWrapping.Wrap, FontFamily = new FontFamily("Consolas"), FontSize = 12, BorderThickness = new Thickness(0),
                                    Background = Brushes.Transparent, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(12, 10, 12, 6) };
            box.SetResourceReference(ForegroundProperty, ThemedDialogColors.WindowPanelTextBrushKey);
            var ok = OkButton(w);
            ok.HorizontalAlignment = HorizontalAlignment.Right; ok.Margin = new Thickness(12, 4, 12, 10);
            var root = new DockPanel();
            DockPanel.SetDock(ok, Dock.Bottom); root.Children.Add(ok); root.Children.Add(box);
            w.Content = root;
            w.ShowDialog();
        }

        static void Open(string target, Action<string> fail)
        {
            try { Process.Start(new ProcessStartInfo(target) { UseShellExecute = true }); } catch (Exception ex) { fail("Could not open it: " + ex.Message); }
        }

        // ------------------------------------------------------------------ What's new
        void ShowWhatsNew()
        {
            var r = update;
            var releases = List(r, "releases").ToList();
            if (releases.Count == 0) return;
            var latest = releases[0];
            var w = Dialog("TcAgent update", 560, 520);
            var head = new StackPanel { Margin = new Thickness(12, 10, 12, 6) };
            head.Children.Add(new TextBlock { Text = "TcAgent " + S(latest, "version"), FontSize = 15, FontWeight = FontWeights.SemiBold });
            var host = InXaeShell ? "TwinCAT XAE Shell" : "Visual Studio 2022";
            var when = DateTime.TryParse(S(latest, "published"), out var d) ? "Published " + d.ToString("d MMM yyyy", System.Globalization.CultureInfo.InvariantCulture) + " · " : "";
            head.Children.Add(new TextBlock { Text = $"{when}you have {S(r, "current")} · {host}", Opacity = 0.7 });

            var doc = new FlowDocument { PagePadding = new Thickness(0), FontFamily = new FontFamily("Segoe UI"), FontSize = 12.5 };
            doc.SetResourceReference(FlowDocument.ForegroundProperty, ThemedDialogColors.WindowPanelTextBrushKey);
            foreach (var rel in releases) AddNotes(doc, S(rel, "version"), S(rel, "notes"));
            var notes = new FlowDocumentScrollViewer { Document = doc, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(12, 0, 12, 6) };

            var state = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(12, 0, 12, 2) };
            var hint = new TextBlock { TextWrapping = TextWrapping.Wrap, Opacity = 0.7, Margin = new Thickness(12, 0, 12, 8) };
            var github = CardButton("Open on GitHub");
            github.Click += (s, e) => Open(S(latest, "url") ?? ReleasesUrl, t => state.Text = t);
            var skip = CardButton("Skip this version");
            skip.ToolTip = "No notice for this version; a newer one is shown again";
            skip.Click += async (s, e) =>
            {
                await Ask("update skip " + S(latest, "version"));
                r["notify"] = false; ShowUpdate(r); w.Close();
            };
            var later = CardButton("Later");
            later.IsCancel = true;
            later.Click += (s, e) => w.Close();
            var bar = new DockPanel { Margin = new Thickness(12, 4, 12, 10), LastChildFill = false };
            string file = null;
            // Visual Studio: the .vsix; the XAE Shell: the package ZIP (install-xaeshell.ps1) - both installed after the IDE has
            // closed and started again (ChatInstall.cs)
            var install = CardButton("Download and install …", true);
            hint.Text = InXaeShell ? "Installing closes the XAE Shell, asks for administrator rights and starts it again. Save your work first."
                                   : "Installing closes Visual Studio and starts it again. Save your work first.";
            install.Click += async (s, e) =>
            {
                if (file != null)
                {
                    w.Close();
                    InstallPackage(file, "TcAgent " + S(latest, "version"));
                    return;
                }
                install.IsEnabled = false; state.ClearValue(TextBlock.ForegroundProperty);
                state.Text = "Downloading …";
                var res = await Ask($"update download --json --kind {(InXaeShell ? "xaeshell" : "vsix")} --current " + BridgePackage.BridgeVersion);
                install.IsEnabled = true;
                file = S(res, "file");
                if (file == null) { state.Foreground = ErrorBrush; state.Text = S(res, "error") ?? "The download failed. Open the release on GitHub instead."; return; }
                state.Foreground = OkBrush;
                state.Text = $"✓ {System.IO.Path.GetFileName(file)} downloaded, checksum matches SHA256SUMS.txt";
                install.Content = "Install …";
                w.Close();
                // straight on to the installation: it asks before it closes the IDE (cancelled: What's new … downloads again)
                InstallPackage(file, "TcAgent " + S(latest, "version"));
            };
            DockPanel.SetDock(install, Dock.Left); bar.Children.Add(install);
            DockPanel.SetDock(github, Dock.Left); bar.Children.Add(github);
            DockPanel.SetDock(later, Dock.Right); bar.Children.Add(later);
            DockPanel.SetDock(skip, Dock.Right); bar.Children.Add(skip);
            var root = new DockPanel();
            DockPanel.SetDock(head, Dock.Top); DockPanel.SetDock(bar, Dock.Bottom); DockPanel.SetDock(hint, Dock.Bottom); DockPanel.SetDock(state, Dock.Bottom);
            root.Children.Add(head); root.Children.Add(bar); root.Children.Add(hint); root.Children.Add(state); root.Children.Add(notes);
            w.Content = root;
            w.ShowDialog();
        }

        // the release notes: headings, bullets (with their continuation lines), **bold** and `code` - the rest as plain text
        internal static void AddNotes(FlowDocument doc, string version, string markdown)
        {
            doc.Blocks.Add(new Paragraph(new Run(version)) { FontSize = 14, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, doc.Blocks.Count == 0 ? 0 : 12, 0, 2) });
            List bullets = null;
            Paragraph last = null;
            foreach (var raw in (markdown ?? "").Replace("\r", "").Split('\n'))
            {
                var line = raw.TrimEnd();
                if (line.Length == 0) { bullets = null; last = null; continue; }
                if (Regex.IsMatch(line, @"^## \[?\d")) continue;                    // the version again
                var h = Regex.Match(line, @"^#+\s+(.*)$");
                if (h.Success)
                {
                    bullets = null; last = null;
                    doc.Blocks.Add(new Paragraph(new Run(h.Groups[1].Value)) { FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 6, 0, 1) });
                    continue;
                }
                if (Regex.IsMatch(line, @"^\s*[-*]\s+"))
                {
                    if (bullets == null) { bullets = new List { Margin = new Thickness(0), Padding = new Thickness(14, 0, 0, 0) }; doc.Blocks.Add(bullets); }
                    last = new Paragraph { Margin = new Thickness(0, 0, 0, 2) };
                    Inline(last, Regex.Replace(line, @"^\s*[-*]\s+", ""));
                    bullets.ListItems.Add(new ListItem(last));
                    continue;
                }
                if (last != null) { Inline(last, " " + line.Trim()); continue; }
                last = new Paragraph { Margin = new Thickness(0, 0, 0, 2) };
                Inline(last, line);
                doc.Blocks.Add(last);
            }
        }

        static void Inline(Paragraph p, string text)
        {
            foreach (var part in Regex.Split(text, @"(\*\*[^*]+\*\*|`[^`]+`)"))
            {
                if (part.Length == 0) continue;
                if (part.StartsWith("**")) p.Inlines.Add(new Run(part.Trim('*')) { FontWeight = FontWeights.SemiBold });
                else if (part.StartsWith("`")) p.Inlines.Add(new Run(part.Trim('`')) { FontFamily = new FontFamily("Consolas") });
                else p.Inlines.Add(new Run(Regex.Replace(part, @"\[([^\]]+)\]\([^)]+\)", "$1")));
            }
        }

        // ------------------------------------------------------------------ About
        /// <summary>The TcAgent logo (docs/img/logo.png, embedded in the DLL as TcAgent.logo.png); null if missing.</summary>
        static ImageSource Logo()
        {
            try
            {
                using (var s = typeof(ChatControl).Assembly.GetManifestResourceStream("TcAgent.logo.png"))
                {
                    if (s == null) return null;
                    var bmp = new System.Windows.Media.Imaging.BitmapImage();
                    bmp.BeginInit(); bmp.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bmp.StreamSource = s; bmp.EndInit();
                    bmp.Freeze();
                    return bmp;
                }
            }
            catch { return null; }
        }

        async void ShowAbout()
        {
            var w = Dialog("About TcAgent", 520, 610);
            var body = new StackPanel { Margin = new Thickness(12, 10, 12, 6) };
            // the logo left of the name; the text beside it
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 2) };
            var headText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            if (Logo() is ImageSource logo)
            {
                var img = new Image { Source = logo, Width = 96, Height = 96, Stretch = Stretch.Uniform };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                // the logo is cut out along its ring (transparent around it): it stands on light and dark themes alike
                var tile = new Border { Width = 96, Height = 96, Margin = new Thickness(0, 0, 14, 0), Child = img, ToolTip = "TcAgent" };
                DockPanel.SetDock(tile, Dock.Left); head.Children.Add(tile);
            }
            head.Children.Add(headText);
            body.Children.Add(head);
            headText.Children.Add(new TextBlock { Text = "TcAgent " + BridgePackage.BridgeVersion, FontSize = 15, FontWeight = FontWeights.SemiBold });
            headText.Children.Add(new TextBlock { Text = "Agent access to TwinCAT 3: code, build, load and test", TextWrapping = TextWrapping.Wrap });
            var who = new TextBlock { Opacity = 0.85, TextWrapping = TextWrapping.Wrap };
            who.Inlines.Add(new Run("Author: Thorsten Brach · MIT License · "));
            var link = new Hyperlink(new Run("github.com/ThorstenBrach/TcAgent")) { Foreground = AccentBrush };
            link.Click += (s, e) => Open(RepoUrl, t => status.Text = t);
            who.Inlines.Add(link);
            headText.Children.Add(who);
            TextBlock Head(string t) { var b = new TextBlock { Text = t, FontSize = 11, Opacity = 0.7, Margin = new Thickness(0, 10, 0, 2) }; body.Children.Add(b); return b; }
            var install = new Grid(); var comps = new Grid();
            void Rows(Grid g, IEnumerable<string[]> rows)
            {
                g.Children.Clear(); g.RowDefinitions.Clear(); g.ColumnDefinitions.Clear();
                int cols = 0, y = 0;
                foreach (var r in rows)
                {
                    while (cols < r.Length) { g.ColumnDefinitions.Add(new ColumnDefinition { Width = cols == 0 ? new GridLength(1, GridUnitType.Star) : r.Length == 2 ? new GridLength(1.4, GridUnitType.Star) : new GridLength(cols == 1 ? 120 : 90) }); cols++; }
                    g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    for (int x = 0; x < r.Length; x++)
                    {
                        var c = new TextBlock { Text = r[x], Margin = new Thickness(0, 1, 8, 1), TextTrimming = TextTrimming.CharacterEllipsis };
                        Grid.SetRow(c, y); Grid.SetColumn(c, x); g.Children.Add(c);
                    }
                    y++;
                }
            }
            string ide = Regex.Match(KnowledgeControl.BridgeLines(), @"IDE \(this window\):\*\* (.*)").Groups[1].Value.Trim();
            var installed = new List<string[]> { new[] { "Extension", BridgePackage.BridgeVersion }, new[] { "Server (TcAgent.exe)", Installer.RegistrationInfo() ?? Installer.RegisteredServerVersion() ?? "not set up" }, new[] { "IDE", ide }, new[] { "TwinCAT", "…" } };
            var components = new List<string[]> { new[] { "Component", "Version", "License" } };
            Head("THIS INSTALLATION"); Rows(install, installed); body.Children.Add(install);
            Head("COMPONENTS"); Rows(comps, components); body.Children.Add(comps);
            Head("UPDATES");
            var check = new CheckBox { Content = "Look for new TcAgent versions once a day", IsChecked = true };
            var sources = new CheckBox { Content = "Look for newer versions in the repo sources once a day", IsChecked = true, Margin = new Thickness(0, 3, 0, 0) };
            var last = new TextBlock { Opacity = 0.7, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap };
            var known = new CheckBox { Content = "Offer the TcAgent knowledge repository in the tab Sources", IsChecked = true, Margin = new Thickness(0, 3, 0, 0),
                                       ToolTip = "Newer skills, prompts and rules between two versions of TcAgent. Nothing is read from it until you browse it" };
            var builtinBox = new CheckBox { Content = "Look for new built-in knowledge (skills, workflows, prompts) once a day", IsChecked = true, Margin = new Thickness(0, 3, 0, 0),
                                            ToolTip = "Offered with what changed; nothing is taken over without you. Pipelines always keep the knowledge of the package" };
            var builtinLine = new TextBlock { Opacity = 0.85, Margin = new Thickness(0, 6, 0, 0), TextWrapping = TextWrapping.Wrap };
            var builtinBack = CardButton("Back");
            builtinBack.MinWidth = 0; builtinBack.Margin = new Thickness(0, 3, 6, 0); builtinBack.Visibility = Visibility.Collapsed;
            var builtinNews = CardButton("What's new …");
            builtinNews.MinWidth = 0; builtinNews.Margin = new Thickness(0, 3, 6, 0); builtinNews.Visibility = Visibility.Collapsed;
            var builtinRow = new WrapPanel();
            builtinRow.Children.Add(builtinNews); builtinRow.Children.Add(builtinBack);
            void ShowKnowledge(Dictionary<string, object> k)
            {
                if (k == null) { builtinLine.Text = "Built-in knowledge: this TcAgent.exe cannot update it yet."; return; }
                ShowBuiltin(k);
                builtinBox.IsChecked = B(k, "builtinUpdates");
                if (S(k, "lockedBy") is string by) { builtinBox.IsEnabled = false; builtinBox.ToolTip = $"Set on the {by} level (updates.json)"; }
                builtinLine.Text = $"Built-in knowledge {S(k, "version") ?? "?"} - {S(k, "why")}" + (S(k, "pinned") is string p ? $" · fixed to {p} on the {S(k, "pinnedBy")} level" : "") +
                                   (B(k, "available") ? $" · {S(k, "latest")} is available" : "") + (S(k, "error") is string er ? " · last check failed: " + er : "");
                var prev = S(k, "previous");
                builtinBack.Visibility = prev != null ? Visibility.Visible : Visibility.Collapsed;
                builtinBack.Content = prev == "package" ? "Back to the package" : "Back to " + prev;
                builtinNews.Visibility = B(k, "available") ? Visibility.Visible : Visibility.Collapsed;
            }
            builtinBack.Click += async (s, e) =>
            {
                if (MessageBox.Show("Use the built-in knowledge from before again?", "TcAgent knowledge", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                ShowKnowledge(await Ask("update builtin back --json"));
            };
            builtinNews.Click += (s, e) => ShowBuiltinNews();
            body.Children.Add(check); body.Children.Add(sources); body.Children.Add(known); body.Children.Add(builtinBox); body.Children.Add(last);
            body.Children.Add(builtinLine); body.Children.Add(builtinRow);
            void Switch(CheckBox box, string key)
            {
                RoutedEventHandler h = async (s, e) => await Ask($"update set {key} {(box.IsChecked == true ? "on" : "off")}");
                box.Checked += h; box.Unchecked += h;
            }
            void Show(Dictionary<string, object> r)
            {
                if (r == null) return;
                void One(CheckBox box, string key, string lockKey)
                {
                    box.IsChecked = B(r, key);
                    if (S(r, lockKey) is string by) { box.IsEnabled = false; box.ToolTip = $"Set on the {by} level (updates.json)"; }
                }
                One(check, "check", "checkLockedBy"); One(sources, "sources", "sourcesLockedBy"); One(known, "knowledgeSource", "knowledgeSourceLockedBy");
                last.Text = (DateTime.TryParse(S(r, "lastCheck"), out var t) ? "Last checked " + t.ToString("g") + " · " : "") + "nothing but the request itself is sent";
            }

            var now = CardButton("Check now");
            now.Click += async (s, e) =>
            {
                now.IsEnabled = false;
                await CheckNow();
                Show(await Ask("update check --json --current " + BridgePackage.BridgeVersion));    // the time of the last check
                ShowKnowledge(await Ask("update builtin --force --json"));
                now.IsEnabled = true;
            };
            var license = CardButton("License");
            license.Click += (s, e) => ShowPackaged("TcAgent license", "LICENSE");
            var notices3 = CardButton("Third-party notices");
            notices3.Click += (s, e) => ShowPackaged("Third-party notices", "THIRD-PARTY-NOTICES.md", "THIRD-PARTY-NOTICES-DOTNET.TXT");
            var copy = CardButton("Copy");
            copy.Click += (s, e) =>
            {
                try
                {
                    var t = new StringBuilder($"TcAgent {BridgePackage.BridgeVersion} - Thorsten Brach - MIT License - {RepoUrl}\n");
                    foreach (var r in installed.Concat(components.Skip(1))) t.AppendLine(string.Join("  ", r));
                    Clipboard.SetText(t.ToString());
                }
                catch (Exception ex) { status.Text = "Could not copy: " + ex.Message; }
            };
            var close = OkButton(w);
            var bar = new DockPanel { Margin = new Thickness(12, 4, 12, 10), LastChildFill = false };
            foreach (var b in new[] { now, license, notices3, copy }) { b.MinWidth = 0; DockPanel.SetDock(b, Dock.Left); bar.Children.Add(b); }
            DockPanel.SetDock(close, Dock.Right); bar.Children.Add(close);
            var root = new DockPanel();
            DockPanel.SetDock(bar, Dock.Bottom); root.Children.Add(bar);
            root.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            w.Content = root;
            w.Loaded += async (s, e) =>
            {
                try
                {
                    var about = await Ask("about --json");
                    if (about != null)
                    {
                        installed[3][1] = S(about, "twincat") ?? "?";
                        components.AddRange(List(about, "components").Select(c => new[] { S(c, "name"), S(c, "version"), S(c, "license") }));
                        Rows(install, installed); Rows(comps, components);
                    }
                    Show(await Ask("update check --json --current " + BridgePackage.BridgeVersion));
                    ShowKnowledge(await Ask("update builtin --json"));
                    Switch(check, "check"); Switch(sources, "sources"); Switch(known, "knowledge"); Switch(builtinBox, "builtin");
                }
                catch (Exception ex) { BridgePackage.Instance?.LogLine("About: " + ex.Message); }
            };
            w.ShowDialog();
            await Task.CompletedTask;
        }

        // the texts that came with the package, next to the TcAgent.exe that runs
        static void ShowPackaged(string title, params string[] names)
        {
            var dir = System.IO.Path.GetDirectoryName(TcUnitControl.TcAgentExe() ?? Installer.Exe);
            var parts = names.Select(n => System.IO.Path.Combine(dir, n)).Where(File.Exists).Select(f => File.ReadAllText(f, Encoding.UTF8).Replace("\r\n", "\n").Replace("\n", "\r\n")).ToList();
            if (parts.Count == 0) Message(title, $"{names[0]} was not found in {dir}.\nIt is also in the repository: {RepoUrl}");
            else TextDialog(title, string.Join("\r\n\r\n", parts));
        }
    }
}
