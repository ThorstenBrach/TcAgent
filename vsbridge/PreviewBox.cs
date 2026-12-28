// A readable preview in the TcAgent Knowledge window (TcAgent-internal#683): formatted text in Segoe UI 13 like the chat, the
// code font only for code. The text can be selected and copied. PreviewText.cs splits the Markdown.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    sealed class PreviewBox : RichTextBox
    {
        static readonly FontFamily TextFont = new FontFamily("Segoe UI"), CodeFont = new FontFamily("Consolas");
        static readonly Brush CodeBack = Frozen(0x24), Line = Frozen(0x80);

        static Brush Frozen(byte alpha)
        {
            var b = new SolidColorBrush(Color.FromArgb(alpha, 0x80, 0x80, 0x80));
            b.Freeze();
            return b;
        }

        public PreviewBox()
        {
            IsReadOnly = true;
            IsDocumentEnabled = true;       // links can be clicked
            BorderThickness = new Thickness(0);
            Background = Brushes.Transparent;
            Padding = new Thickness(8, 6, 8, 6);
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            Show(new List<PreviewPart>());
        }

        public void Show(List<PreviewPart> parts)
        {
            var doc = new FlowDocument { PagePadding = new Thickness(0), FontFamily = TextFont, FontSize = 13 };
            foreach (var p in parts) doc.Blocks.Add(BlockOf(p));
            if (doc.Blocks.FirstBlock is Block first) first.Margin = new Thickness(first.Margin.Left, 0, first.Margin.Right, first.Margin.Bottom);
            Document = doc;
            ScrollToHome();
        }

        static Block BlockOf(PreviewPart p)
        {
            switch (p.Kind)
            {
                case PreviewKind.Heading:
                    return With(new Paragraph { Margin = new Thickness(0, 10, 0, 3), FontWeight = FontWeights.SemiBold, FontSize = p.Level == 1 ? 16 : p.Level == 2 ? 15 : 13.5 }, p.Text);
                case PreviewKind.Item:
                    var item = new Paragraph { Margin = new Thickness(14 + p.Level * 12, 1, 0, 1), TextIndent = -12 };
                    item.Inlines.Add(new Run(p.Mark + " "));
                    return With(item, p.Text);
                case PreviewKind.Code:
                    return new Paragraph(new Run(p.Text)) { FontFamily = CodeFont, FontSize = 12, Background = CodeBack, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 4, 0, 6) };
                case PreviewKind.Prose:
                    return new Paragraph(new Run(p.Text)) { Background = CodeBack, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 4, 0, 6) };
                case PreviewKind.Quote:
                    return With(new Paragraph { BorderBrush = Line, BorderThickness = new Thickness(3, 0, 0, 0), Background = CodeBack, Padding = new Thickness(10, 4, 8, 4), Margin = new Thickness(0, 4, 0, 6) }, p.Text);
                case PreviewKind.Rule:
                    return new Paragraph { Margin = new Thickness(0, 6, 0, 6), BorderThickness = new Thickness(0, 0, 0, 1), BorderBrush = Line, FontSize = 2 };
                case PreviewKind.Table:
                    return TableOf(p.Rows);
                case PreviewKind.Facts:
                    var facts = new Paragraph { Background = CodeBack, Padding = new Thickness(8, 5, 8, 5), Margin = new Thickness(0, 0, 0, 8) };
                    foreach (var f in p.Facts)
                    {
                        if (facts.Inlines.Count > 0) facts.Inlines.Add(new LineBreak());
                        facts.Inlines.Add(new Run(f.Key + ": ") { FontWeight = FontWeights.SemiBold });
                        facts.Inlines.Add(new Run(f.Value));
                    }
                    return facts;
                default:
                    return With(new Paragraph { Margin = new Thickness(0, 3, 0, 5) }, p.Text);
            }
        }

        static Table TableOf(List<string[]> rows)
        {
            var cols = Math.Max(1, rows.Max(r => r.Length));
            var t = new Table { CellSpacing = 0, Margin = new Thickness(0, 4, 0, 6), BorderBrush = Line, BorderThickness = new Thickness(0.5) };
            // widths by content (a short column next to a long one), at least 8 %
            var len = Enumerable.Range(0, cols).Select(c => (double)Math.Max(4, rows.Max(r => c < r.Length ? Math.Min(r[c].Length, 80) : 0))).ToArray();
            foreach (var l in len) t.Columns.Add(new TableColumn { Width = new GridLength(Math.Max(0.08, l / len.Sum()), GridUnitType.Star) });
            var group = new TableRowGroup();
            for (int r = 0; r < rows.Count; r++)
            {
                var row = new TableRow();
                if (r == 0) row.Background = CodeBack;
                for (int c = 0; c < cols; c++)
                {
                    var p = With(new Paragraph { Margin = new Thickness(0), FontSize = 12.5 }, c < rows[r].Length ? rows[r][c] : "");
                    if (r == 0) p.FontWeight = FontWeights.SemiBold;
                    row.Cells.Add(new TableCell(p) { Padding = new Thickness(5, 2, 5, 2), BorderBrush = Line, BorderThickness = new Thickness(0.5) });
                }
                group.Rows.Add(row);
            }
            t.RowGroups.Add(group);
            return t;
        }

        // **bold**, *italic*, `code`, [text](url); a line break in the text is one in the preview
        static Paragraph With(Paragraph p, string text)
        {
            void Plain(string s)
            {
                var lines = s.Split('\n');
                for (int n = 0; n < lines.Length; n++)
                {
                    if (n > 0) p.Inlines.Add(new LineBreak());
                    if (lines[n].Length > 0) p.Inlines.Add(new Run(lines[n]));
                }
            }
            var i = 0;
            foreach (Match m in Regex.Matches(text ?? "", @"`([^`\n]+)`|\*\*(.+?)\*\*|\[([^\]\n]+)\]\(([^)\s]+)\)|(?<![\w*])\*(?![\s*])([^*\n]+?)(?<!\s)\*(?![\w*])"))
            {
                Plain(text.Substring(i, m.Index - i));
                if (m.Groups[1].Success) p.Inlines.Add(new Run(m.Groups[1].Value) { FontFamily = CodeFont, Background = CodeBack });
                else if (m.Groups[2].Success) p.Inlines.Add(new Bold(new Run(m.Groups[2].Value.Replace("`", ""))));
                else if (m.Groups[3].Success) p.Inlines.Add(LinkOf(m.Groups[3].Value, m.Groups[4].Value));
                else p.Inlines.Add(new Italic(new Run(m.Groups[5].Value)));
                i = m.Index + m.Length;
            }
            Plain((text ?? "").Substring(i));
            return p;
        }

        // only web links are opened; a link to a file of the knowledge is text with its target as tooltip
        static Inline LinkOf(string text, string url)
        {
            if (!Regex.IsMatch(url, "^https?://", RegexOptions.IgnoreCase)) return new Run(text) { ToolTip = url };
            var link = new Hyperlink(new Run(text)) { ToolTip = url };
            link.Click += (s, e) => { try { System.Diagnostics.Process.Start(url); } catch { } };
            return link;
        }
    }
}
