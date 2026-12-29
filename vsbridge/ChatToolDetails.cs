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
                    Text = text, IsReadOnly = true, BorderThickness = new Thickness(0), Background = Brushes.Transparent, TextWrapping = TextWrapping.Wrap,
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
                    var v = text.Contains("\n") ? (FrameworkElement)Code(text) : CardText(text, 12);      // paths in one line are links
                    Grid.SetRow(k, r); Grid.SetRow(v, r); Grid.SetColumn(v, 1);
                    g.Children.Add(k); g.Children.Add(v);
                }
                body.Children.Add(g);
            }
            foreach (var lines in c.Compared)
            {
                var list = new StackPanel();
                foreach (var l in lines.Take(DetailLines)) list.Children.Add(ProposalView.Row(l, EnvironmentColors.ToolWindowTextBrushKey, EnvironmentColors.ToolWindowBackgroundBrushKey));
                if (lines.Count > DetailLines)
                {
                    var more = CardText("", 11.5, 0.7);
                    more.Text = $"… {lines.Count - DetailLines} more lines" + (c.Before != null ? " - \"diff\" shows all of them" : ""); more.Margin = new Thickness(8, 2, 8, 2);
                    list.Children.Add(more);
                }
                body.Children.Add(ProposalView.Frame(list, EnvironmentColors.ToolWindowBackgroundBrushKey, new Thickness(0, body.Children.Count == 0 ? 0 : 6, body.Children.Count == 0 ? 26 : 0, 0)));
            }
            if (c.Ok != null)
            {
                var l = Label(c.Ok == true ? "Result" : "Failed", body.Children.Count > 0 ? 8 : 0);
                if (c.Ok == false) { l.Foreground = ErrorBrush; l.Opacity = 1; }
                body.Children.Add(string.IsNullOrEmpty(c.Full) ? CardText("(empty)", 12, 0.65) : (FrameworkElement)Code(c.Full));
            }

            var grid = new Grid();
            grid.Children.Add(body);
            grid.Children.Add(CopyButton(Details(c), "Copy the parameters and the result", "Details copied."));
            var border = TaStyle.Part(new Border { Background = CodeBack, CornerRadius = new CornerRadius(6), Padding = new Thickness(10, 6, 6, 8), Child = grid });
            return new BlockUIContainer(border) { Margin = new Thickness(0, 4, 0, 4) };
        }
    }
}
