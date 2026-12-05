// TcAgent Knowledge - the icons of the Modules tab (internal#491): every module and plugin as an app icon - a rounded tile
// like on a phone, 32x32 DIP in the lists and 64x64 DIP in the details of the selected one.
//
//   Built-in modules  a white glyph (Segoe Fluent Icons / Segoe MDL2 Assets, vector: sharp at every DPI) on a tile of the
//                     module's colour (Modules.cs: Icon key and Color). A module without them gets the default tile.
//   Plugins           "icon" / "iconDark" of the plugin.json (Plugins.cs checks them: inside the plugin folder, SVG or PNG,
//                     at most 64 KB), drawn for the current DPI. An image that fills the square (an app icon of its own) is
//                     clipped to the rounded tile; a transparent or monochrome one is drawn smaller on a tile of the colour
//                     "iconBackground" (neutral without it) and themed against it by the VS image service, so a dark glyph
//                     turns light. iconDark is used on dark themes. Without an icon: a puzzle piece on the neutral tile.
//   Off / locked      the tile is grey and half transparent.
//   High Contrast     no colours: the tile is an outline and the glyph in the text colour of the theme.
//
//   Other tabs        (internal#496) one catalog, src\KnowledgeIconCatalog.cs: every category a tab shows (file kind, source
//                     type, reference type, level, feedback type, advice kind, storage area) → glyph + colour; the same
//                     category is the same tile in every tab. A platform may name its own icon in platform.md ("icon",
//                     "iconDark", "iconBackground" - checked like a plugin's). The detail panes show the tile 64x64 with the
//                     name and the description (DetailHead); Files, Sources and Reference filter with TcAgent.ModuleSearch.
//
// The lists are filled again when the VS theme, High Contrast or the DPI changes, so the tiles follow without reopening.
// SVG: a simple subset is drawn (path, rect, circle, ellipse, line, polyline, polygon, g with transform, fill, stroke,
// opacity, viewBox, currentColor); gradients, text, filters and <use> are not - use PNG for such icons.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    public sealed partial class KnowledgeControl
    {
        /// <summary>What a tile shows: a glyph or an image on a coloured rounded square.</summary>
        public sealed class IconTile
        {
            public string Glyph;          // a character of the icon font (built-in modules, defaults)
            public ImageSource Image;     // a plugin's own image
            public bool Full;             // the image fills the square (an app icon): clipped to the tile, no colour behind it
            public Color Back;            // the tile colour
            public bool Grey, HighContrast;
        }

        // the icon keys of Modules.cs → glyphs of Segoe Fluent Icons (Windows 11) / Segoe MDL2 Assets (Windows 10)
        static readonly Dictionary<string, string> Glyphs = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["core"] = "\uE950", ["code"] = "\uE943", ["test"] = "\uE9D5", ["runtime"] = "\uE768", ["io"] = "\uE839", ["motion"] = "\uE7AD",
            ["hmi"] = "\uE7F4", ["scope"] = "\uE9D2", ["safety"] = "\uEA18", ["docs"] = "\uE8A5", ["knowledge"] = "\uE736",
            ["packages"] = "\uE7B8", ["system"] = "\uE713", ["module"] = "\uECAA", ["plugin"] = "\uEA86",
        };
        static readonly FontFamily GlyphFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly Color DefaultModuleColor = Hex("#5F6B78").Value, DefaultPluginColor = Hex("#5D6B7A").Value;

        static Color? Hex(string s)
        {
            if (s == null || !Regex.IsMatch(s, "^#[0-9A-Fa-f]{6}$")) return null;
            return Color.FromRgb(Convert.ToByte(s.Substring(1, 2), 16), Convert.ToByte(s.Substring(3, 2), 16), Convert.ToByte(s.Substring(5, 2), 16));
        }

        bool iconsWatched;

        /// <summary>Fills the lists again when the theme, High Contrast or the DPI changes.</summary>
        void WatchIconTheme()
        {
            if (iconsWatched) return;
            iconsWatched = true;
            void Again() => Dispatcher.BeginInvoke(new Action(RedrawTiles));
            VSColorTheme.ThemeChanged += e => Again();
            SystemParameters.StaticPropertyChanged += (s, e) => { if (e.PropertyName == nameof(SystemParameters.HighContrast)) Again(); };
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            RedrawTiles();
        }

        /// <summary>Every list of the window from the data it already has (no new reading): the tiles follow the theme, High
        /// Contrast and the DPI (internal#491, #496).</summary>
        void RedrawTiles()
        {
            try
            {
                pluginIcons.Clear();
                if (modData != null) FillModules();
                if (data != null) { FillOverview(); FillEntries(); FillSources(); FillPlatforms(); FillHistory(); }
                FillDocs();
                FillBackups();
                if (storageData != null) FillStorage();
                // the lists with an editable text below them keep their selection: only their tiles are drawn again
                Retile(feedbackList); Retile(adviceList);
                ShowFeedbackHead(); ShowAdviceHead();
            }
            catch (Exception ex) { BridgePackage.Instance?.LogLine("Knowledge window, redraw of the tiles: " + ex.Message); }
        }

        /// <summary>The glyph tiles of a list for the current High Contrast setting, drawn again without filling the list.</summary>
        static void Retile(ListView l)
        {
            if (l.ItemsSource == null) return;
            foreach (var t in l.Items.OfType<Line>().Select(x => x.Icon).OfType<IconTile>()) t.HighContrast = SystemParameters.HighContrast;
            CollectionViewSource.GetDefaultView(l.ItemsSource).Refresh();
        }

        /// <summary>The tile of a category of the catalog for the current theme (High Contrast: outline).</summary>
        static IconTile Cat(TcAgent.KnowledgeIconCatalog.Category c, bool grey = false) => CatalogTile(c, grey, SystemParameters.HighContrast);

        /// <summary>The head of a detail pane (internal#496): the tile 64x64, the name as a heading, a quieter line below it and
        /// the description. Empty when nothing is selected.</summary>
        FrameworkElement DetailHead(object icon, string title, string sub, string description)
        {
            var head = new DockPanel { Margin = new Thickness(0, 2, 0, 6) };
            head.SetResourceReference(TextElement.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);   // the outline in High Contrast
            var tile = Tile(icon as IconTile, 64);
            tile.Margin = new Thickness(0, 0, 12, 0);
            DockPanel.SetDock(tile, Dock.Left);
            head.Children.Add(tile);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var t = Words(title ?? "", true);
            t.FontSize = 16;
            text.Children.Add(t);
            if (!string.IsNullOrEmpty(sub)) { var s = Words(sub); s.Opacity = 0.7; text.Children.Add(s); }
            if (!string.IsNullOrEmpty(description)) { var d = Words(description); d.Margin = new Thickness(0, 3, 0, 0); text.Children.Add(d); }
            head.Children.Add(text);
            return head;
        }

        /// <summary>Shows only the lines of a list that match the search (TcAgent.ModuleSearch: every word must occur in one of
        /// the texts). Hiding changes nothing; a hidden selected line is unselected.</summary>
        static void FilterList(ListView l, string q, Func<Line, IEnumerable<string>> texts)
        {
            if (l.ItemsSource == null) return;
            var view = CollectionViewSource.GetDefaultView(l.ItemsSource);
            view.Filter = string.IsNullOrWhiteSpace(q) ? null : new Predicate<object>(o => o is Line line && TcAgent.ModuleSearch.Matches(q, texts(line)));
            if (l.SelectedItem != null && !view.Contains(l.SelectedItem)) l.SelectedItem = null;
        }

        /// <summary>The texts of a line for the search: every column, the description and the sub line.</summary>
        static IEnumerable<string> LineTexts(Line l) => new[] { l.C1, l.C2, l.C3, l.C4, l.C5, l.C6, l.C7, l.Sub, S(l.D, "description"), S(l.D, "name") };

        /// <summary>The search box of a tab with Esc to clear it.</summary>
        static Grid TabSearch(TextBox box, string hint, double width, Action changed)
        {
            box.TextChanged += (s, e) => changed();
            box.PreviewKeyDown += (s, e) => { if (e.Key == System.Windows.Input.Key.Escape && box.Text.Length > 0) { box.Clear(); e.Handled = true; } };
            return SearchBox(box, hint, width);
        }

        /// <summary>The tile of a built-in module: its glyph on its colour (the defaults for an unknown key or colour).</summary>
        public static IconTile ModuleTile(string key, string color, bool grey, bool highContrast) => new IconTile
        {
            Glyph = key != null && Glyphs.TryGetValue(key, out var g) ? g : Glyphs["module"],
            Back = Hex(color) ?? DefaultModuleColor, Grey = grey, HighContrast = highContrast
        };

        /// <summary>The tile of a category of the catalog (TcAgent.KnowledgeIconCatalog, internal#496): its glyph on its colour.</summary>
        public static IconTile CatalogTile(TcAgent.KnowledgeIconCatalog.Category c, bool grey, bool highContrast) => new IconTile
        {
            Glyph = c?.Glyph ?? Glyphs["module"], Back = Hex(c?.Color) ?? DefaultModuleColor, Grey = grey, HighContrast = highContrast
        };

        readonly Dictionary<string, IconTile> pluginIcons = new Dictionary<string, IconTile>();

        /// <summary>The tile of a plugin of the list (cached per file, theme, DPI and state). why: why its image is not shown.</summary>
        IconTile PluginIconOf(Dictionary<string, object> p, bool grey, out string why)
        {
            why = S(p, "iconWarning");
            var bg = ThemeBackground();
            var scale = DpiScaleOf(moduleList);
            string light = S(p, "icon"), dark = S(p, "iconDark"), back = S(p, "iconBackground");
            var key = string.Join("|", light, dark, back, Stamp(light), Stamp(dark), bg, grey, scale, SystemParameters.HighContrast);
            if (pluginIcons.TryGetValue(key, out var cached) && cached.Image != null) return cached;
            var t = PluginTile(light, dark, back, grey, bg, SystemParameters.HighContrast, scale, out var drawWhy);
            if (drawWhy != null) why = drawWhy;
            else pluginIcons[key] = t;
            return t;
        }

        /// <summary>The tile of a platform (internal#496): its own icon of platform.md, otherwise the default platform tile of the
        /// catalog; grey when it is not active in this project. why: why its own icon is not shown.</summary>
        IconTile PlatformIconOf(Dictionary<string, object> p, bool grey, out string why)
        {
            why = S(p, "iconWarning");
            var fallback = Cat(TcAgent.KnowledgeIconCatalog.Find("platform:default"), grey);
            string light = S(p, "icon"), dark = S(p, "iconDark"), back = S(p, "iconBackground");
            if (light == null && dark == null) { if (back != null) fallback.Back = Hex(back) ?? fallback.Back; return fallback; }
            var bg = ThemeBackground();
            var scale = DpiScaleOf(platformList);
            var key = string.Join("|", "platform", light, dark, back, Stamp(light), Stamp(dark), bg, grey, scale, SystemParameters.HighContrast);
            if (pluginIcons.TryGetValue(key, out var cached) && cached.Image != null) return cached;
            var t = ImageTile(light, dark, back, fallback, bg, scale, out var drawWhy);
            if (drawWhy != null) why = drawWhy;
            else pluginIcons[key] = t;
            return t;
        }

        static long Stamp(string f) { try { return f == null ? 0 : File.GetLastWriteTimeUtc(f).Ticks; } catch { return 0; } }

        /// <summary>The tile of a plugin: its image for the theme (iconDark on a dark window) and DPI, or the puzzle piece.
        /// why: why the image cannot be drawn (then the puzzle piece).</summary>
        public static IconTile PluginTile(string light, string dark, string background, bool grey, Color window, bool highContrast, double scale, out string why) =>
            ImageTile(light, dark, background, new IconTile { Glyph = Glyphs["plugin"], Back = DefaultPluginColor, Grey = grey, HighContrast = highContrast }, window, scale, out why);

        /// <summary>The tile of an own icon file (a plugin, a platform - internal#496) on the colour background (the colour of the
        /// fallback without it); the fallback tile when there is no file or it cannot be drawn (why says why).</summary>
        public static IconTile ImageTile(string light, string dark, string background, IconTile fallback, Color window, double scale, out string why)
        {
            why = null;
            bool grey = fallback.Grey, highContrast = fallback.HighContrast;
            var t = new IconTile { Glyph = fallback.Glyph, Back = Hex(background) ?? fallback.Back, Grey = grey, HighContrast = highContrast };
            if (light == null && dark == null) return t;
            try
            {
                var darkWindow = ImageThemingUtilities.IsDark(window);
                var file = darkWindow && dark != null ? dark : light ?? dark;
                var px = Math.Max(32, (int)Math.Ceiling(64 * scale));          // enough for the 64 DIP tile of the details
                var raw = LoadIcon(file, px);
                var grayBias = Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF);
                t.Full = !highContrast && Covers(raw);
                // an app icon keeps its colours (only greyed); a glyph is themed against what is behind it: the tile, or in
                // High Contrast the window
                var behind = t.Full ? Colors.White : highContrast ? window : t.Back;
                var img = ImageThemingUtilities.GetOrCreateThemedBitmapSource(raw, behind, !grey, grayBias, highContrast);
                img.Freeze();
                t.Image = img;
                t.Glyph = null;
            }
            catch (Exception ex) { why = "the icon cannot be drawn: " + ex.Message; }
            return t;
        }

        /// <summary>Does the image fill its square (an app icon of its own)? 80 % of its pixels nearly opaque.</summary>
        static bool Covers(BitmapSource b)
        {
            int w = b.PixelWidth, h = b.PixelHeight, stride = w * 4;
            var px = new byte[stride * h];
            b.CopyPixels(px, stride, 0);
            int opaque = 0;
            for (int i = 3; i < px.Length; i += 4) if (px[i] >= 230) opaque++;
            return opaque >= 0.8 * w * h;
        }

        static Color ThemeBackground()
        {
            try { var c = VSColorTheme.GetThemedColor(EnvironmentColors.ToolWindowBackgroundColorKey); return Color.FromArgb(0xFF, c.R, c.G, c.B); }
            catch { return Colors.White; }
        }

        static double DpiScaleOf(Visual v)
        {
            try { var d = VisualTreeHelper.GetDpi(v); return d.DpiScaleX > 0 ? d.DpiScaleX : 1; } catch { return 1; }
        }

        static Color Lighter(Color c, double k) =>
            Color.FromRgb((byte)(c.R + (255 - c.R) * k), (byte)(c.G + (255 - c.G) * k), (byte)(c.B + (255 - c.B) * k));

        static Color Grey(Color c)
        {
            var l = (byte)(0.2126 * c.R + 0.7152 * c.G + 0.0722 * c.B);
            return Color.FromRgb(l, l, l);
        }

        /// <summary>A tile of size x size DIP (32 in the lists, 64 in the details).</summary>
        public static FrameworkElement Tile(IconTile t, double size)
        {
            var b = new Border
            {
                Width = size, Height = size, CornerRadius = new CornerRadius(size * 0.22), SnapsToDevicePixels = true,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left
            };
            if (t == null) return b;
            RenderOptions.SetBitmapScalingMode(b, BitmapScalingMode.HighQuality);
            if (t.HighContrast)
            {
                // no colours: an outline in the text colour (inherited from the list or the details)
                b.Background = Brushes.Transparent;
                b.BorderThickness = new Thickness(Math.Max(1, size / 32));
                b.SetBinding(Border.BorderBrushProperty, new Binding("(" + nameof(TextElement) + "." + nameof(TextElement.Foreground) + ")") { RelativeSource = RelativeSource.Self });
            }
            else if (t.Image != null && t.Full)
            {
                b.Background = new ImageBrush(t.Image) { Stretch = Stretch.UniformToFill };
            }
            else
            {
                var c = t.Grey ? Grey(t.Back) : t.Back;
                // a light top edge, like the gloss of an app icon
                b.Background = new LinearGradientBrush(Lighter(c, 0.12), c, 90);
                b.BorderBrush = new SolidColorBrush(Color.FromArgb(0x30, 0x00, 0x00, 0x00));
                b.BorderThickness = new Thickness(size >= 48 ? 1 : 0.5);
            }
            if (t.Grey) b.Opacity = 0.5;
            if (t.Image != null && !(t.Full && !t.HighContrast))
            {
                var img = new Image { Source = t.Image, Width = size * 0.625, Height = size * 0.625, Stretch = Stretch.Uniform,
                                      HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                b.Child = img;
            }
            else if (t.Image == null)
            {
                var g = new TextBlock
                {
                    Text = t.Glyph, FontFamily = GlyphFont, FontSize = size * 0.56, HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Center, TextAlignment = TextAlignment.Center
                };
                if (!t.HighContrast) g.Foreground = Brushes.White;
                TextOptions.SetTextRenderingMode(g, TextRenderingMode.Grayscale);
                b.Child = g;
            }
            return b;
        }

        /// <summary>An icon file as a px x px Bgra32 bitmap (aspect ratio kept, centered).</summary>
        internal static BitmapSource LoadIcon(string file, int px)
        {
            var info = new FileInfo(file);
            if (!info.Exists) throw new Exception("file not found");
            if (info.Length > 64 * 1024) throw new Exception("larger than 64 KB");
            Drawing drawing;
            Rect box;
            if (file.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)) drawing = Svg.Read(File.ReadAllBytes(file), out box);
            else
            {
                var bmp = new BitmapImage();
                using (var s = new MemoryStream(File.ReadAllBytes(file)))
                {
                    bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.StreamSource = s; bmp.EndInit();
                }
                bmp.Freeze();
                box = new Rect(0, 0, bmp.PixelWidth, bmp.PixelHeight);
                drawing = new ImageDrawing(bmp, box);
            }
            if (box.Width <= 0 || box.Height <= 0) throw new Exception("the image has no size");
            var dv = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(dv, BitmapScalingMode.HighQuality);
            using (var dc = dv.RenderOpen())
            {
                var k = px / Math.Max(box.Width, box.Height);
                dc.PushTransform(new TranslateTransform((px - box.Width * k) / 2, (px - box.Height * k) / 2));
                dc.PushTransform(new ScaleTransform(k, k));
                dc.PushTransform(new TranslateTransform(-box.X, -box.Y));
                dc.PushClip(new RectangleGeometry(box));
                dc.DrawDrawing(drawing);
            }
            var rtb = new RenderTargetBitmap(px, px, 96, 96, PixelFormats.Pbgra32);
            rtb.Render(dv);
            var bgra = new FormatConvertedBitmap(rtb, PixelFormats.Bgra32, null, 0);
            var copy = new WriteableBitmap(bgra);
            copy.Freeze();
            return copy;
        }

        /// <summary>A cell of the name column: the tile (32x32), the text of the column (Tag: C1 … C7, C1 by default) and below
        /// it the sub line of the line or its description.</summary>
        public sealed class IconCell : DockPanel
        {
            public IconCell()
            {
                DataContextChanged += (s, e) => Build();
                Loaded += (s, e) => { if (builtFor != iconSize) Build(); };     // the icon size changed on the Overview while it was not shown
                Margin = new Thickness(0, 3, 0, 3);
            }

            string builtFor;
            internal void Rebuild() => Build();

            protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
            {
                base.OnPropertyChanged(e);
                if (e.Property == TagProperty) Build();
            }

            static string Text(Line l, string prop)
            {
                switch (prop)
                {
                    case nameof(Line.C2): return l.C2;
                    case nameof(Line.C3): return l.C3;
                    case nameof(Line.C4): return l.C4;
                    case nameof(Line.C5): return l.C5;
                    case nameof(Line.C6): return l.C6;
                    case nameof(Line.C7): return l.C7;
                    default: return l.C1;
                }
            }

            void Build()
            {
                Children.Clear();
                builtFor = iconSize;
                if (!(DataContext is Line l)) return;
                // Tag: the property, optionally "@size" (a smaller tile in a dense list, e.g. "C1@20"); "@16!" = always this size
                var tag = (Tag as string ?? "").Split('@');
                var fixedSize = tag.Length > 1 && tag[1].EndsWith("!");
                var own = tag.Length > 1 && double.TryParse(tag[1].TrimEnd('!'), NumberStyles.Float, CultureInfo.InvariantCulture, out var sz) ? sz : 32;
                var size = fixedSize ? own : IconPx(own);     // the size chosen on the Overview
                var tile = Tile(l.Icon as IconTile, size);
                tile.Margin = new Thickness(0, 0, 8, 0);
                SetDock(tile, Dock.Left);
                Children.Add(tile);
                var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                text.Children.Add(new TextBlock { Text = Text(l, tag[0]), FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis });
                var d = l.Sub ?? S(l.D, "description");
                if (!string.IsNullOrWhiteSpace(d))
                    text.Children.Add(new TextBlock { Text = d, Opacity = 0.7, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis });
                Children.Add(text);
            }
        }

        /// <summary>The name column of a list (index col) shows the tile, the text of prop and the description of the line.</summary>
        static void IconColumn(ListView l, int col, string prop = nameof(Line.C1), double size = 32, bool fixedSize = false)
        {
            if (size != 32 || fixedSize) prop += "@" + size.ToString(CultureInfo.InvariantCulture) + (fixedSize ? "!" : "");
            if (!(l.View is GridView g) || col >= g.Columns.Count) return;
            var c = g.Columns[col];
            c.DisplayMemberBinding = null;
            var cell = new FrameworkElementFactory(typeof(IconCell));
            cell.SetValue(TagProperty, prop);
            c.CellTemplate = new DataTemplate { VisualTree = cell };
        }

        /// <summary>A small SVG reader: the shapes of a monochrome or flat icon as a WPF drawing (see the header).</summary>
        internal static class Svg
        {
            static readonly Regex Number = new Regex(@"[-+]?(?:\d*\.\d+|\d+\.?)(?:[eE][-+]?\d+)?", RegexOptions.Compiled);

            public static Drawing Read(byte[] bytes, out Rect box)
            {
                var doc = new XmlDocument { XmlResolver = null };
                var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
                using (var r = XmlReader.Create(new MemoryStream(bytes), settings)) doc.Load(r);
                var root = doc.DocumentElement;
                if (root == null || root.LocalName != "svg") throw new Exception("not an SVG file");
                var vb = Numbers(root.GetAttribute("viewBox"));
                box = vb.Count == 4 ? new Rect(vb[0], vb[1], vb[2], vb[3])
                                    : new Rect(0, 0, Length(root.GetAttribute("width")) ?? 16, Length(root.GetAttribute("height")) ?? 16);
                var group = new DrawingGroup();
                Walk(root, new Style(), group);
                if (group.Children.Count == 0) throw new Exception("the SVG draws nothing this reader knows (path, rect, circle, ellipse, line, polyline, polygon)");
                group.Freeze();
                return group;
            }

            sealed class Style
            {
                public string Fill = "black", Stroke = "none", FillRule = "nonzero", Cap = "butt", Join = "miter", Color = "black";
                public double StrokeWidth = 1, FillOpacity = 1, StrokeOpacity = 1;
                public Style Copy() => (Style)MemberwiseClone();
            }

            static void Walk(XmlElement e, Style parent, DrawingGroup into)
            {
                var st = parent.Copy();
                var attrs = e.Attributes.Cast<XmlAttribute>().Where(a => a.NamespaceURI == "" || a.NamespaceURI == e.NamespaceURI)
                             .ToDictionary(a => a.LocalName, a => a.Value, StringComparer.Ordinal);
                foreach (var decl in (attrs.TryGetValue("style", out var css) ? css : "").Split(';'))
                {
                    var i = decl.IndexOf(':');
                    if (i > 0) attrs[decl.Substring(0, i).Trim()] = decl.Substring(i + 1).Trim();
                }
                string A(string k) => attrs.TryGetValue(k, out var v) ? v.Trim() : null;
                if (A("display") == "none" || A("visibility") == "hidden") return;
                if (A("color") is string col) st.Color = col;
                if (A("fill") is string f) st.Fill = f;
                if (A("stroke") is string s) st.Stroke = s;
                if (A("fill-rule") is string fr) st.FillRule = fr;
                if (A("stroke-linecap") is string lc) st.Cap = lc;
                if (A("stroke-linejoin") is string lj) st.Join = lj;
                if (Length(A("stroke-width")) is double sw) st.StrokeWidth = sw;
                if (Length(A("fill-opacity")) is double fo) st.FillOpacity = fo;
                if (Length(A("stroke-opacity")) is double so) st.StrokeOpacity = so;
                var g = new DrawingGroup();
                if (Length(A("opacity")) is double op) g.Opacity = op;
                if (A("transform") is string tr) g.Transform = new MatrixTransform(Transform(tr));
                switch (e.LocalName)
                {
                    case "svg": case "g": case "a":
                        foreach (var child in e.ChildNodes.OfType<XmlElement>()) Walk(child, st, g);
                        break;
                    default:
                        var geo = Shape(e.LocalName, A, st.FillRule == "evenodd");
                        if (geo == null) return;
                        var fill = MakeBrush(st.Fill, st.FillOpacity, st.Color);
                        var strokeBrush = MakeBrush(st.Stroke, st.StrokeOpacity, st.Color);
                        var pen = strokeBrush == null || st.StrokeWidth <= 0 ? null : new Pen(strokeBrush, st.StrokeWidth)
                        {
                            StartLineCap = Cap(st.Cap), EndLineCap = Cap(st.Cap), DashCap = Cap(st.Cap),
                            LineJoin = st.Join == "round" ? PenLineJoin.Round : st.Join == "bevel" ? PenLineJoin.Bevel : PenLineJoin.Miter
                        };
                        if (fill == null && pen == null) return;
                        g.Children.Add(new GeometryDrawing(fill, pen, geo));
                        break;
                }
                if (g.Children.Count > 0) into.Children.Add(g);
            }

            static PenLineCap Cap(string c) => c == "round" ? PenLineCap.Round : c == "square" ? PenLineCap.Square : PenLineCap.Flat;

            static Geometry Shape(string name, Func<string, string> a, bool evenOdd)
            {
                double N(string k, double d = 0) => Length(a(k)) ?? d;
                switch (name)
                {
                    case "path":
                        var d = a("d");
                        return string.IsNullOrWhiteSpace(d) ? null : Geometry.Parse((evenOdd ? "F0 " : "F1 ") + d);
                    case "rect":
                        double w = N("width"), h = N("height");
                        if (w <= 0 || h <= 0) return null;
                        double rx = Length(a("rx")) ?? Length(a("ry")) ?? 0, ry = Length(a("ry")) ?? rx;
                        return new RectangleGeometry(new Rect(N("x"), N("y"), w, h), Math.Min(rx, w / 2), Math.Min(ry, h / 2));
                    case "circle":
                        return N("r") <= 0 ? null : new EllipseGeometry(new Point(N("cx"), N("cy")), N("r"), N("r"));
                    case "ellipse":
                        return N("rx") <= 0 || N("ry") <= 0 ? null : new EllipseGeometry(new Point(N("cx"), N("cy")), N("rx"), N("ry"));
                    case "line":
                        return new LineGeometry(new Point(N("x1"), N("y1")), new Point(N("x2"), N("y2")));
                    case "polyline":
                    case "polygon":
                        var p = Numbers(a("points"));
                        if (p.Count < 4) return null;
                        var sb = new System.Text.StringBuilder(evenOdd ? "F0 M" : "F1 M");
                        for (int i = 0; i + 1 < p.Count; i += 2) sb.Append(i == 2 ? " L" : " ").Append(F(p[i])).Append(',').Append(F(p[i + 1]));
                        if (name == "polygon") sb.Append(" Z");
                        return Geometry.Parse(sb.ToString());
                    default: return null;     // defs, title, text, use, gradients, ...: not drawn
                }
            }

            static string F(double d) => d.ToString("R", CultureInfo.InvariantCulture);

            static Brush MakeBrush(string value, double opacity, string current)
            {
                if (string.IsNullOrEmpty(value) || value == "none" || value == "transparent") return null;
                if (value == "currentColor") value = current == "currentColor" ? "black" : current;
                Color c;
                if (value.StartsWith("url(", StringComparison.Ordinal)) c = Color.FromRgb(0x80, 0x80, 0x80);     // a gradient or pattern: grey
                else if (value.StartsWith("rgb", StringComparison.OrdinalIgnoreCase))
                {
                    var n = Number.Matches(value).Cast<Match>().Select(m => m.Value).ToList();
                    var pct = value.Contains('%');
                    byte B(int i) => i < n.Count ? (byte)Math.Max(0, Math.Min(255, double.Parse(n[i], CultureInfo.InvariantCulture) * (pct ? 2.55 : 1))) : (byte)0;
                    c = Color.FromRgb(B(0), B(1), B(2));
                    if (n.Count > 3) opacity *= double.Parse(n[3], CultureInfo.InvariantCulture);
                }
                else
                {
                    var v = value;
                    if (Regex.IsMatch(v, "^#[0-9a-fA-F]{3}$")) v = "#" + string.Concat(v.Substring(1).Select(ch => new string(ch, 2)));
                    try { c = (Color)ColorConverter.ConvertFromString(v); }
                    catch { c = Colors.Black; }
                }
                var b = new SolidColorBrush(c) { Opacity = Math.Max(0, Math.Min(1, opacity)) };
                b.Freeze();
                return b;
            }

            static List<double> Numbers(string s) =>
                string.IsNullOrEmpty(s) ? new List<double>() : Number.Matches(s).Cast<Match>().Select(m => double.Parse(m.Value, CultureInfo.InvariantCulture)).ToList();

            /// <summary>A length or number ("16", "16px", "0.5"); percent and other units count as missing.</summary>
            static double? Length(string s)
            {
                if (string.IsNullOrWhiteSpace(s)) return null;
                s = s.Trim();
                if (s.EndsWith("px", StringComparison.Ordinal)) s = s.Substring(0, s.Length - 2);
                return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : (double?)null;
            }

            /// <summary>An SVG transform list as one matrix (the rightmost is applied first).</summary>
            static Matrix Transform(string s)
            {
                var m = Matrix.Identity;
                foreach (Match t in Regex.Matches(s, @"(matrix|translate|scale|rotate|skewX|skewY)\s*\(([^)]*)\)"))
                {
                    var n = Numbers(t.Groups[2].Value);
                    double V(int i, double d = 0) => i < n.Count ? n[i] : d;
                    var x = Matrix.Identity;
                    switch (t.Groups[1].Value)
                    {
                        case "matrix": if (n.Count == 6) x = new Matrix(n[0], n[1], n[2], n[3], n[4], n[5]); break;
                        case "translate": x.Translate(V(0), V(1)); break;
                        case "scale": x.Scale(V(0, 1), V(1, V(0, 1))); break;
                        case "rotate": x.RotateAt(V(0), V(1), V(2)); break;
                        case "skewX": x.Skew(V(0), 0); break;
                        case "skewY": x.Skew(0, V(0)); break;
                    }
                    m = Matrix.Multiply(x, m);
                }
                return m;
            }
        }
    }
}
