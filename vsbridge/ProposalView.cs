// A refactoring proposal on the card in the chat and in the dialog: what changes, reason, affected objects, warnings and the
// comparison in the colors of TcAgent Changes (TcAgent-internal#698). The text is taken apart in ProposalText.cs.
//
// SPDX-License-Identifier: MIT
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    internal static class ProposalView
    {
        static readonly Brush Added = Frozen(40, 60, 180, 75), Removed = Frozen(40, 230, 60, 50), Pale = Frozen(24, 128, 128, 128), Hover = Frozen(60, 128, 128, 128), Edge = Frozen(70, 128, 128, 128),
                              Warn = Frozen(255, 0xE8, 0x8A, 0x1A), WarnBack = Frozen(30, 0xE8, 0x8A, 0x1A);
        static readonly FontFamily Mono = new FontFamily("Consolas");

        static Brush Frozen(byte a, byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromArgb(a, r, g, b)); x.Freeze(); return x; }

        /// <summary>The proposal, or null when the text has another form (the caller shows it as it is).
        /// text = the resource key of the text color; open = opens an object (path, part, line), null = not possible here.</summary>
        internal static FrameworkElement Build(string proposal, object text, object back, double maxHeight, Action<string, string, int> open)
        {
            var p = ProposalText.Parse(proposal);
            if (p == null) return null;
            var root = new StackPanel();
            TextBlock Text(string s, double size = 12.5, double opacity = 1)
            {
                var t = new TextBlock { Text = s ?? "", FontSize = size, Opacity = opacity, TextWrapping = TextWrapping.Wrap };
                t.SetResourceReference(TextBlock.ForegroundProperty, text);
                return t;
            }
            // an object as a pill; with a place it is a link to it
            Border Pill(string name, string tip, ProposalText.Part at, bool strong)
            {
                var t = Text(name, 11.5);
                if (strong) t.FontWeight = FontWeights.SemiBold;
                var pill = new Border { Child = t, CornerRadius = new CornerRadius(9), Background = Pale, Padding = new Thickness(8, 1, 8, 2), ToolTip = tip };
                if (open == null || at == null) return pill;
                t.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ControlLinkTextBrushKey);
                var line = at.Lines.FirstOrDefault(l => (l.Sign == '-' || l.Sign == '+') && l.No > 0)?.No ?? 1;
                pill.ToolTip = (tip == null ? "" : tip + "\n") + "Click: open in the editor" + (at.Name == "sfc" ? "" : $" at line {line} of the {at.Name}");
                pill.Cursor = System.Windows.Input.Cursors.Hand;
                pill.MouseEnter += (s, e) => pill.Background = Hover;
                pill.MouseLeave += (s, e) => pill.Background = Pale;
                pill.MouseLeftButtonUp += (s, e) => { e.Handled = true; open(at.Path, at.Name == "sfc" ? null : at.Name, line); };
                return pill;
            }
            void Add(FrameworkElement e, double top) { e.Margin = new Thickness(0, top, 0, 0); root.Children.Add(e); }

            // what changes: the old and the new name
            Add(Text(p.What, p.To == null ? 13.5 : 11.5, p.To == null ? 1 : 0.7), 0);
            if (p.To != null)
            {
                var names = Text("", 13.5);
                names.Inlines.Add(new Run(p.From));
                names.Inlines.Add(new Run("  →  ") { FontWeight = FontWeights.Bold });
                names.Inlines.Add(new Run(p.To) { FontWeight = FontWeights.SemiBold });
                Add(names, 1);
            }
            foreach (var n in p.Notes) Add(Text(n), 3);
            if (!string.IsNullOrWhiteSpace(p.Reason)) Add(Text(p.Reason), 6);
            if (p.Affected.Count > 0)
            {
                var chips = new WrapPanel();
                foreach (var a in p.Affected.GroupBy(x => x.Split(' ')[0]))
                {
                    var parts = string.Join(", ", a.Select(x => x.EndsWith("(decl)") ? "declaration" : x.EndsWith("(impl)") ? "implementation" : x.EndsWith("(sfc)") ? "SFC" : "").Where(x => x.Length > 0));
                    // the place of an object the comparison shows; the names of a method have a dot, the paths a ^
                    var place = p.Parts.FirstOrDefault(x => x.Path.EndsWith("^" + a.Key.Replace('.', '^'), StringComparison.OrdinalIgnoreCase));
                    var chip = Pill(a.Key, parts.Length > 0 ? a.Key + ": " + parts : null, place, false);
                    chip.Margin = new Thickness(0, 3, 5, 0);
                    chips.Children.Add(chip);
                }
                Add(Text(p.Affected.GroupBy(x => x.Split(' ')[0]).Count() == 1 ? "1 object changes" : p.Affected.GroupBy(x => x.Split(' ')[0]).Count() + " objects change", 11.5, 0.7), 8);
                Add(chips, 0);
            }
            if (p.Warnings.Count > 0)
            {
                var lines = new StackPanel();
                foreach (var w in p.Warnings) lines.Children.Add(new CardLine(Text("⚠ " + char.ToUpperInvariant(w[0]) + w.Substring(1), 12), 16, 6));
                Add(new Border { Child = lines, Background = WarnBack, BorderBrush = Warn, BorderThickness = new Thickness(3, 0, 0, 0), Padding = new Thickness(8, 4, 8, 5) }, 8);
            }
            if (p.Parts.Count == 0) return root;

            // the comparison, one block per object
            var list = new StackPanel();
            foreach (var part in p.Parts)
            {
                var at = part.Path.LastIndexOf('^');
                var head = new StackPanel { Background = Pale };
                var title = new WrapPanel { Margin = new Thickness(6, 4, 8, at > 0 ? 2 : 4) };
                title.Children.Add(Pill(part.Path.Substring(at + 1), null, part, true));
                var kind = Text(part.Name == "sfc" ? "SFC" : part.Name, 11.5);
                kind.Margin = new Thickness(7, 1, 0, 0);
                title.Children.Add(kind);
                head.Children.Add(title);
                if (at > 0)
                {
                    // the folder in one line, the end of it is what tells the objects apart
                    var folder = Text(Folder(part.Path.Substring(0, at)), 11, 0.65);
                    folder.TextWrapping = TextWrapping.NoWrap; folder.TextTrimming = TextTrimming.CharacterEllipsis; folder.Margin = new Thickness(8, 0, 8, 4);
                    head.Children.Add(folder);
                }
                head.ToolTip = TcAgent.TreePaths.Readable(part.Path);
                list.Children.Add(head);
                foreach (var l in part.Lines) list.Children.Add(Row(l, text, back));
            }
            if (p.Cut)
            {
                var more = Text("The comparison goes on, only its beginning is shown here.", 11.5, 0.8);
                more.Margin = new Thickness(8, 4, 8, 4);
                list.Children.Add(more);
            }
            var scroll = new ScrollViewer { Content = list, MaxHeight = maxHeight, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            // at the end of the comparison the wheel moves the chat on
            scroll.PreviewMouseWheel += (s, e) =>
            {
                if (e.Delta > 0 ? scroll.VerticalOffset > 0 : scroll.VerticalOffset < scroll.ScrollableHeight) return;
                e.Handled = true;
                (VisualTreeHelper.GetParent(scroll) as UIElement)?.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent });
            };
            var frame = Frame(scroll, back, default);
            var copy = new MenuItem { Header = "Copy text" };
            copy.Click += (s, e) => { try { Clipboard.SetText(proposal); } catch { } };
            var menu = new ContextMenu();
            menu.Items.Add(copy);
            frame.ContextMenu = MenuIcons.On(menu);
            Add(frame, 8);
            return root;
        }

        /// <summary>The frame around a comparison, in the background of the window.</summary>
        internal static Border Frame(UIElement child, object back, Thickness margin)
        {
            var frame = new Border { Child = child, BorderThickness = new Thickness(1), BorderBrush = Edge, CornerRadius = new CornerRadius(6), Padding = new Thickness(1), Margin = margin };
            frame.SetResourceReference(Border.BackgroundProperty, back);
            return frame;
        }

        /// <summary>Code with its own line breaks only: a horizontal scroll bar when a line is longer than the chat is wide.
        /// The wheel moves the chat, with Shift the code.</summary>
        internal static ScrollViewer Wide(UIElement code)
        {
            var scroll = new ScrollViewer { Content = code, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
            scroll.PreviewMouseWheel += (s, e) =>
            {
                e.Handled = true;
                if ((System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Shift) != 0) { scroll.ScrollToHorizontalOffset(scroll.HorizontalOffset - e.Delta / 2.0); return; }
                (VisualTreeHelper.GetParent(scroll) as UIElement)?.RaiseEvent(new System.Windows.Input.MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = scroll });
            };
            return scroll;
        }

        // the last three steps of the path are enough to tell where an object is; the whole path is in the tooltip
        static string Folder(string raw)
        {
            var steps = TcAgent.TreePaths.Split(raw);
            return (steps.Count > 3 ? "… " + TcAgent.TreePaths.Separator.Trim() + " " : "") + string.Join(TcAgent.TreePaths.Separator, steps.Skip(Math.Max(0, steps.Count - 3)).Select(s => s.Text));
        }

        internal static FrameworkElement Row(ProposalText.Line l, object text, object back, bool wrap = true)
        {
            var g = new Grid { Background = l.Sign == '+' ? Added : l.Sign == '-' ? Removed : null };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(l.No > 0 || l.Sign == '~' ? 34 : 4) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(16) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            TextBlock Cell(int col, string s, double opacity = 1)
            {
                var t = new TextBlock { Text = s, FontFamily = Mono, FontSize = 12, LineHeight = 18, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, Opacity = opacity };
                t.SetResourceReference(TextBlock.ForegroundProperty, text);
                Grid.SetColumn(t, col); g.Children.Add(t);
                return t;
            }
            if (l.Sign == '~') { Cell(0, "⋯", 0.5).TextAlignment = TextAlignment.Right; return g; }
            if (l.Sign == '!') { var n = Cell(0, l.Text, 0.8); Grid.SetColumnSpan(n, 3); n.TextWrapping = TextWrapping.Wrap; n.Margin = new Thickness(8, 0, 8, 0); return g; }
            if (l.No > 0) Cell(0, l.No.ToString(), 0.5).TextAlignment = TextAlignment.Right;
            Cell(1, l.Sign == '-' ? "−" : l.Sign == '+' ? "+" : "").TextAlignment = TextAlignment.Center;
            var code = Cell(2, "");
            code.TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap; code.Margin = new Thickness(2, 0, 6, 0);
            void Paint()
            {
                var c = (code.TryFindResource(back) as SolidColorBrush)?.Color ?? Colors.White;
                bool comment = false;
                code.Inlines.Clear();
                ChangesControl.Highlight(code, l.Text.Replace("\t", "  "), c.R * 0.299 + c.G * 0.587 + c.B * 0.114 < 128, ref comment);
            }
            Paint();
            code.Loaded += (s, e) => Paint();          // the theme is known once the line is in a window
            return g;
        }
    }
}
