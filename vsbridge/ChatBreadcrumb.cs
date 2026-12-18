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

        /// <summary>Adds the text to the inlines, every tree path in it as a breadcrumb (or the raw text with the raw setting).</summary>
        void AddPathText(InlineCollection inlines, string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            var hits = RawPaths ? new List<(int Index, int Length)>() : TreePaths.Find(text);
            var at = 0;
            foreach (var (i, n) in hits)
            {
                if (i > at) inlines.Add(new Run(text.Substring(at, i - at)));
                inlines.Add(new InlineUIContainer(Breadcrumb(text.Substring(i, n))) { BaselineAlignment = BaselineAlignment.Center });
                at = i + n;
            }
            if (at < text.Length) inlines.Add(new Run(text.Substring(at)));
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
            panel.ContextMenu = cm;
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
                Content = t, Template = PillTemplate(), Padding = new Thickness(7, 0, 7, 1), Margin = new Thickness(0, 1, 0, 1), Background = normal,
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
