// TcAgent Knowledge - the list of knowledge items with kind tiles and kind groups, shared by two dialogs:
//
//   Install plugin           (KnowledgePackages.cs) the kinds a platform brings as expanders: KindHeader + KindNames.
//   Browse and install       (KnowledgeWindow.cs, InstallDialog of a source) the offered items in a list: KindLines gives
//                            every line the tile of its kind, GroupByKind shows a KindHeader per kind above its lines.
//
// One look for both: the tile of the kind from TcAgent.KnowledgeIconCatalog (glyph and colour, an outline in High Contrast),
// the name of the kind, the count quieter beside it. The tiles follow the theme (Tile in KnowledgeIcons.cs).
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    public sealed partial class KnowledgeControl
    {
        /// <summary>The order of the kinds in both dialogs: rules first, then what the agent loads for a task, then the rest.</summary>
        static readonly string[] KindOrder = { "coding-rules", "risk-rules", "rules", "skills", "workflows", "knowledge", "docs", "prompts", "lessons", "doc-templates" };

        static int KindRank(string kind) { var i = Array.IndexOf(KindOrder, kind ?? ""); return i < 0 ? KindOrder.Length : i; }

        /// <summary>The head of a kind: its tile, its name, the count quieter beside it.</summary>
        static FrameworkElement KindHeader(TcAgent.KnowledgeIconCatalog.Category c, string label, int count, double size = 20)
        {
            var p = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 1, 0, 1) };
            var tile = Tile(Cat(c), size);
            tile.Margin = new Thickness(0, 0, 8, 0);
            p.Children.Add(tile);
            p.Children.Add(new TextBlock { Text = label, FontWeight = FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center });
            p.Children.Add(new TextBlock { Text = "  " + count, Opacity = 0.65, VerticalAlignment = VerticalAlignment.Center });
            return p;
        }

        /// <summary>The names of the items of one kind, in two columns below its head.</summary>
        static FrameworkElement KindItemNames(IList<string> names, int count)
        {
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, Margin = new Thickness(28, 2, 0, 6) };
            foreach (var n in names) grid.Children.Add(new TextBlock { Text = n, TextTrimming = TextTrimming.CharacterEllipsis, ToolTip = n, Margin = new Thickness(0, 1, 10, 1) });
            if (names.Count == 0) grid.Children.Add(new TextBlock { Text = $"{count} file(s)", Opacity = 0.7 });
            return grid;
        }

        /// <summary>Every line gets the tile of its kind (the key "kind" of its entry); the lines in the order of the kinds.</summary>
        static List<Line> KindLines(IEnumerable<Line> lines)
        {
            var l = lines.ToList();
            foreach (var x in l) x.Icon = Cat(TcAgent.KnowledgeIconCatalog.Kind(S(x.D, "kind")));
            return l.OrderBy(x => KindRank(S(x.D, "kind"))).ThenBy(x => x.C1, StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Groups the lines of a list by their kind, a KindHeader above each group; off = one plain list.
        /// Call it again after a new ItemsSource (the grouping belongs to the view of the items).</summary>
        static void GroupByKind(ListView l, bool on)
        {
            if (l.GroupStyle.Count == 0)
            {
                var head = new FrameworkElementFactory(typeof(KindGroupHead));
                l.GroupStyle.Add(new GroupStyle { HeaderTemplate = new DataTemplate { VisualTree = head } });
            }
            if (l.ItemsSource == null) return;
            var view = CollectionViewSource.GetDefaultView(l.ItemsSource);
            using (view.DeferRefresh())
            {
                view.GroupDescriptions.Clear();
                if (on) view.GroupDescriptions.Add(new PropertyGroupDescription(nameof(Line.C2)));
            }
        }

        /// <summary>The details of an offered item (Browse and install): its tile and name, kind · state · license, the
        /// description, then path, files, scripts and requirements in one compact line (selectable); why it is not installable.</summary>
        static FrameworkElement BrowseDetails(Line l)
        {
            var i = l.D;
            var p = new DockPanel();
            p.SetResourceReference(TextElement.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            var tile = Tile(l.Icon as IconTile ?? Cat(TcAgent.KnowledgeIconCatalog.Kind(S(i, "kind"))), 40);
            tile.Margin = new Thickness(0, 0, 12, 0);
            tile.VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(tile, Dock.Left);
            p.Children.Add(tile);
            var text = new StackPanel();
            text.Children.Add(new TextBlock { Text = S(i, "name"), FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            var cls = S(i, "licenseClass");
            var state = new TextBlock { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 1, 0, 0) };
            state.Inlines.Add(new Run(KindName(S(i, "kind")) + "  ·  "));
            state.Inlines.Add(new Run(l.C4) { Foreground = l.Mark });
            state.Inlines.Add(new Run($"  ·  License {S(i, "license")}" + (cls == "accepted" ? "" : $" ({cls})")));
            text.Children.Add(state);
            if (S(i, "refusal") is string rf)
                text.Children.Add(new TextBlock { Text = "⊘ Not installable: " + rf, Foreground = Red, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3, 0, 0) });
            if (!string.IsNullOrWhiteSpace(S(i, "description")))
                text.Children.Add(new TextBlock { Text = S(i, "description"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 0) });
            var files = Strings(i, "files"); var scripts = Strings(i, "scripts");
            var needs = new[] { S(i, "requiresPlugin") is string rp && rp.Trim().Length > 0 ? "plugin " + rp : null,
                                S(i, "requiresTcAgent") is string rt && rt.Trim().Length > 0 ? "TcAgent " + rt : null }.Where(x => x != null).ToList();
            var compact = $"{S(i, "source")} @{Short(S(i, "commit"))} · {S(i, "path")} · {files.Count} file(s)" +
                          (scripts.Count > 0 ? $" · ⚠ scripts: {string.Join(", ", scripts)} (never run by TcAgent)" : "") +
                          (needs.Count > 0 ? " · requires " + string.Join(", ", needs) : "");
            var line = new TextBox { Text = compact, IsReadOnly = true, BorderThickness = new Thickness(0), Background = System.Windows.Media.Brushes.Transparent, Padding = new Thickness(0),
                                     TextWrapping = TextWrapping.Wrap, FontSize = 11, Opacity = 0.75, Margin = new Thickness(-2, 4, 0, 0),
                                     ToolTip = files.Count > 0 ? string.Join("\n", files.Take(40)) + (files.Count > 40 ? "\n…" : "") : null };
            line.SetResourceReference(Control.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            text.Children.Add(line);
            p.Children.Add(text);
            return p;
        }

        /// <summary>The head of a group of GroupByKind: the kind of its first line, the number of its lines.</summary>
        public sealed class KindGroupHead : ContentControl
        {
            public KindGroupHead()
            {
                Focusable = false;
                Margin = new Thickness(2, 8, 0, 3);
                SetResourceReference(TextElement.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                DataContextChanged += (s, e) =>
                {
                    if (!(DataContext is CollectionViewGroup g)) { Content = null; return; }
                    var first = g.Items.OfType<Line>().FirstOrDefault();
                    Content = KindHeader(TcAgent.KnowledgeIconCatalog.Kind(S(first?.D, "kind")), g.Name?.ToString() ?? "", g.ItemCount, 18);
                };
            }
        }
    }
}
