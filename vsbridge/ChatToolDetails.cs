// TcAgent Chat - the "details" of a tool call: the parameters, the old and the new text as a colored comparison, the result
// (TcAgent-internal#590, #698).
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;
using TcAgent;

namespace TcAgentBridge
{
    public sealed partial class ChatControl
    {
        const int DetailLines = 80;

        Block DetailsBlock(ToolCall c)
        {
            var body = new StackPanel();
            TextBlock Label(string text, double top)
            {
                var l = CardText("", 11, 0.65);
                l.Text = text; l.Margin = new Thickness(0, top, 0, 2);
                body.Children.Add(l);
                return l;
            }
            // text over several lines: selectable, in the font of the code
            TextBox Code(string text)
            {
                var box = new TextBox
                {
                    Text = text, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent,
                    // code keeps its lines; a parameter with whole paragraphs (a prompt) wraps
                    TextWrapping = text.Split('\n').Any(l => l.Length > 300) ? TextWrapping.Wrap : TextWrapping.NoWrap,
                    FontFamily = new FontFamily("Consolas"), FontSize = 12, Padding = new Thickness(0), Margin = new Thickness(-2, 0, 0, 0), MinHeight = 0
                };
                box.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                return box;
            }

            var used = new HashSet<string>();
            if (c.Compared == null)
            {
                // the whole object when the call writes one (as in "diff"), else the passages of the parameters
                c.Compared = new List<List<ProposalText.Line>>();
                try
                {
                    if (c.Before != null && c.After != null) c.Compared.Add(ToolDetails.Compare(c.Before, c.After, false));
                    else c.Compared.AddRange(ToolDetails.Passages(c.Input, null).Select(x => ToolDetails.Compare(x.Old, x.New, false)));
                }
                catch { }
            }
            if (c.Compared.Count > 0)
            {
                if (c.Before != null && c.After != null) foreach (var k in new[] { "declaration", "implementation", "edits" }) used.Add(k);
                else ToolDetails.Passages(c.Input, used);
            }

            var rows = (c.Input ?? new Dictionary<string, object>()).Where(kv => !used.Contains(kv.Key)).ToList();
            if (rows.Count > 0)
            {
                var g = new Grid { Margin = new Thickness(0, 0, 26, 0) };      // the copy button is on the right
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MaxWidth = 150 });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                foreach (var kv in rows)
                {
                    var r = g.RowDefinitions.Count;
                    g.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                    var k = CardText("", 11.5, 0.65);
                    k.Text = kv.Key; k.TextWrapping = TextWrapping.NoWrap; k.TextTrimming = TextTrimming.CharacterEllipsis; k.ToolTip = kv.Key; k.Margin = new Thickness(0, 1, 12, 1);
                    var text = ArgFull(kv.Value).Replace("\r\n", "\n").Trim('\n');
                    if (text.Length > 1500) text = text.Substring(0, 1500) + " …";
                    var v = text.Contains("\n") ? ProposalView.Wide(Code(text)) : ValueText(text);
                    Grid.SetRow(k, r); Grid.SetRow(v, r); Grid.SetColumn(v, 1);
                    g.Children.Add(k); g.Children.Add(v);
                }
                body.Children.Add(g);
            }
            foreach (var lines in c.Compared)
            {
                var list = new StackPanel();
                foreach (var l in lines.Take(DetailLines)) list.Children.Add(ProposalView.Row(l, EnvironmentColors.ToolWindowTextBrushKey, EnvironmentColors.ToolWindowBackgroundBrushKey, false));
                if (lines.Count > DetailLines)
                {
                    var more = CardText("", 11.5, 0.7);
                    more.Text = $"… {lines.Count - DetailLines} more lines" + (c.Before != null ? " - \"diff\" shows all of them" : ""); more.Margin = new Thickness(8, 2, 8, 2);
                    list.Children.Add(more);
                }
                body.Children.Add(ProposalView.Frame(ProposalView.Wide(list), EnvironmentColors.ToolWindowBackgroundBrushKey, new Thickness(0, body.Children.Count == 0 ? 0 : 6, body.Children.Count == 0 ? 26 : 0, 0)));
            }
            if (c.Ok != null)
            {
                var l = Label(c.Ok == true ? "Result" : "Failed", body.Children.Count > 0 ? 8 : 0);
                if (c.Ok == false) { l.Foreground = ErrorBrush; l.Opacity = 1; }
                if (string.IsNullOrEmpty(c.Full)) body.Children.Add(CardText("(empty)", 12, 0.65));
                else body.Children.Add(ResultView(c.Name, c.Full, Code));
            }

            var grid = new Grid();
            grid.Children.Add(body);
            grid.Children.Add(CopyButton(Details(c), "Copy the parameters and the result", "Details copied."));
            var border = TaStyle.Part(new Border { Background = CodeBack, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6, 6, 8), Child = grid });
            return new BlockUIContainer(border) { Margin = new Thickness(0, 4, 0, 4) };
        }

        // a value in one line: tree paths as breadcrumbs, file paths as links, a long file path shortened in the middle
        FrameworkElement ValueText(string text)
        {
            var file = FilePaths.Find(text);
            if (file.Count == 1 && file[0].Index == 0 && file[0].Length == text.Length)
            {
                var t = CardText("", 12);
                t.Inlines.Add(FileLink(text, false, ResultText.ShortFile(text)));
                return t;
            }
            return file.Count > 0 || TreePaths.Find(text).Count > 0 ? CardText(text, 12) : (FrameworkElement)PlainText(text);
        }

        // text that can be selected
        static TextBox PlainText(string text)
        {
            var box = new TextBox
            {
                Text = text, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, TextWrapping = TextWrapping.Wrap,
                FontSize = 12, Padding = new Thickness(0), Margin = new Thickness(-2, 1, 0, 1), MinHeight = 0
            };
            box.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            return box;
        }

        /// <summary>The result with its parts set apart (ResultText.cs, #699).</summary>
        FrameworkElement ResultView(string tool, string result, Func<string, TextBox> code)
        {
            List<ResultText.Part> parts;
            var cut = result.StartsWith("...");
            try { parts = ResultText.Split(ShortToolName(tool), cut ? result.Substring(3) : result); }
            catch { return code(result); }
            var root = new StackPanel();
            if (cut) root.Children.Add(CardText("… the beginning is left out here", 11.5, 0.65));
            Grid facts = null;
            foreach (var p in parts)
            {
                if (p.Kind != ResultText.Kind.Fact) facts = null;
                var top = root.Children.Count == 0 ? 0 : 6;
                switch (p.Kind)
                {
                    case ResultText.Kind.Head:
                    {
                        var h = CardText("", 12);
                        h.Margin = new Thickness(0, top, 0, 2);
                        if (p.Path != null && p.Path.EndsWith("^" + p.Key, StringComparison.Ordinal)) h.Inlines.Add(NodeLink(p.Path, p.Key));
                        else { h.Inlines.Add(new Run(p.Key)); if (p.Path != null) { h.Inlines.Add(new Run("  ")); AddPathText(h.Inlines, p.Path); } }
                        h.FontWeight = FontWeights.SemiBold;
                        if (p.Note.Length > 0) h.ToolTip = p.Note;
                        root.Children.Add(h);
                        break;
                    }
                    case ResultText.Kind.Fact:
                    {
                        if (facts == null)
                        {
                            facts = new Grid { Margin = new Thickness(0, 0, 0, 0) };
                            facts.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto, MaxWidth = 150 });
                            facts.ColumnDefinitions.Add(new ColumnDefinition());
                            root.Children.Add(facts);
                        }
                        var r = facts.RowDefinitions.Count;
                        facts.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                        var k = CardText(p.Key, 11.5, 0.65);
                        k.Margin = new Thickness(0, 1, 12, 1); k.MaxWidth = 130;      // a long label wraps
                        var v = ValueText(p.Text);
                        Grid.SetRow(k, r); Grid.SetRow(v, r); Grid.SetColumn(v, 1);
                        facts.Children.Add(k); facts.Children.Add(v);
                        break;
                    }
                    case ResultText.Kind.Path:
                    {
                        var t = CardText("", 12);
                        t.Margin = new Thickness(p.Indent * 10, 1, 0, 1);
                        // a node of a tree: its name is enough, the path is in the tooltip
                        if (p.Key.Length > 0 && p.Path.EndsWith("^" + p.Key, StringComparison.Ordinal)) t.Inlines.Add(NodeLink(p.Path, p.Key));
                        else { if (p.Key.Length > 0) t.Inlines.Add(new Run(p.Key + "  ")); AddPathText(t.Inlines, p.Path); }
                        if (p.Note.Length > 0) t.Inlines.Add(new Run("   " + p.Note) { FontSize = 11, Foreground = DimBrush });
                        if (p.Text.Length > 0) { t.Inlines.Add(new Run("   ")); t.Inlines.Add(new Run(p.Text) { FontFamily = new FontFamily("Consolas") }); }
                        root.Children.Add(t);
                        break;
                    }
                    case ResultText.Kind.Code:
                    {
                        UIElement view;
                        if (p.St)
                        {
                            var list = new StackPanel { Margin = new Thickness(0, 2, 0, 2) };
                            foreach (var l in p.Text.Split('\n'))
                                list.Children.Add(ProposalView.Row(new ProposalText.Line { Sign = ' ', Text = l }, EnvironmentColors.ToolWindowTextBrushKey, EnvironmentColors.ToolWindowBackgroundBrushKey, false));
                            view = ProposalView.Wide(list);
                        }
                        else { var box = code(p.Text); box.TextWrapping = TextWrapping.NoWrap; box.Margin = new Thickness(6, 4, 6, 4); view = ProposalView.Wide(box); }
                        var frame = ProposalView.Frame(view, EnvironmentColors.ToolWindowBackgroundBrushKey, new Thickness(0, root.Children.Count == 0 ? 6 : 4, 4, 4));
                        var copied = p.Text;
                        if (p.St)
                        {
                            var copy = new MenuItem { Header = "Copy text" };
                            copy.Click += (s, e) => { try { Clipboard.SetText(copied); } catch { } };
                            var menu = new ContextMenu();
                            menu.Items.Add(copy);
                            frame.ContextMenu = MenuIcons.On(menu);
                        }
                        root.Children.Add(frame);
                        break;
                    }
                    default:
                    {
                        var t = FilePaths.Find(p.Text).Count > 0 || TreePaths.Find(p.Text).Count > 0 ? CardText(p.Text, 12) : (FrameworkElement)PlainText(p.Text);
                        t.Margin = new Thickness(t.Margin.Left + p.Indent * 10, 1, 0, 1);
                        root.Children.Add(t);
                        break;
                    }
                }
            }
            return root;
        }

        static string ShortToolName(string name)
        {
            var at = (name ?? "").LastIndexOf("__", StringComparison.Ordinal);
            return at < 0 ? name : name.Substring(at + 2);
        }

        // the name of a tree node as a link, the whole path in the tooltip
        Hyperlink NodeLink(string raw, string name)
        {
            var link = new Hyperlink(new Run(name)) { TextDecorations = null, Cursor = System.Windows.Input.Cursors.Hand, ToolTip = TreePaths.Readable(raw) + "\nClick: show in the Solution Explorer · Ctrl+click: open in the editor" };
            link.SetResourceReference(TextElement.ForegroundProperty, EnvironmentColors.ControlLinkTextBrushKey);
            link.MouseEnter += (s, e) => link.TextDecorations = TextDecorations.Underline;
            link.MouseLeave += (s, e) => link.TextDecorations = null;
            link.Click += (s, e) => Reveal(raw, (System.Windows.Input.Keyboard.Modifiers & System.Windows.Input.ModifierKeys.Control) != 0);
            return link;
        }
    }
}
