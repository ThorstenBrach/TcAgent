// TcAgent Knowledge - the icons of the Modules tab (internal#491): one 16x16 icon left of the name of every module and plugin.
//
//   Built-in modules  an icon key from Modules.cs ("core", "io", ...) mapped to a Visual Studio image (KnownMonikers) and
//                     shown with CrispImage: theme-aware and sharp at every DPI by itself. A module without a key, or a key
//                     this bridge does not know, gets the default module icon.
//   Plugins           "icon" / "iconDark" of the plugin.json (Plugins.cs checks them: inside the plugin folder, SVG or PNG,
//                     at most 64 KB). The image is drawn for the current DPI and themed by the VS image service against the
//                     background of the window (luminance inverted on dark themes, as VS does for its own images); an
//                     iconDark is used as it is on dark themes. A plugin without an icon, or one that cannot be drawn,
//                     gets the default plugin icon (a puzzle piece).
//   Off / locked      the icon is drawn greyed out.
//
// The lists are filled again when the VS theme or the DPI changes, so the icons follow without reopening the window.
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
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Xml;
using Microsoft.VisualStudio.Imaging;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    public sealed partial class KnowledgeControl
    {
        // the icon keys of Modules.cs → names of images of the VS image catalog (KnownMonikers). Looked up by name and kept
        // as an object: the type ImageMoniker is an embedded interop type that differs between VS 2022 and the VS 2017 based
        // XAE Shell, and a name an older catalog does not have falls back to the default icon.
        static readonly Dictionary<string, string> ModuleMonikers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["core"] = "Application", ["code"] = "Code", ["test"] = "TestSuite", ["runtime"] = "Run", ["io"] = "Port", ["motion"] = "Rotate",
            ["hmi"] = "WindowsForm", ["scope"] = "LineChart", ["safety"] = "StatusSecurityOK", ["docs"] = "DocumentCollection",
            ["knowledge"] = "Library", ["packages"] = "Package", ["system"] = "Settings", ["module"] = "Module", ["plugin"] = "Extension",
        };
        static readonly Dictionary<string, object> monikers = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

        /// <summary>The image of the VS catalog for an icon key (boxed ImageMoniker), null if the catalog has none.</summary>
        static object Moniker(string key)
        {
            if (key == null || !ModuleMonikers.TryGetValue(key, out var name)) return null;
            lock (monikers)
            {
                if (!monikers.TryGetValue(name, out var m))
                {
                    try { m = typeof(KnownMonikers).GetProperty(name)?.GetValue(null); } catch { m = null; }
                    monikers[name] = m;
                }
                return m;
            }
        }

        bool iconsWatched;

        /// <summary>Fills the lists again when the theme or the DPI changes (CrispImage follows by itself, the plugin bitmaps do not).</summary>
        void WatchIconTheme()
        {
            if (iconsWatched) return;
            iconsWatched = true;
            VSColorTheme.ThemeChanged += e => Dispatcher.BeginInvoke(new Action(() => { pluginIcons.Clear(); FillModules(); }));
            // the theme decides how the VS images are themed: the background of the lists
            foreach (var l in new[] { moduleList, pluginList })
                l.SetResourceReference(ImageThemingUtilities.ImageBackgroundColorProperty, EnvironmentColors.ToolWindowBackgroundColorKey);
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            if (modData != null) { pluginIcons.Clear(); FillModules(); }
        }

        /// <summary>The icon of a built-in module: its VS image (the default module image for an unknown key).</summary>
        static object ModuleIcon(string key) => Moniker(key) ?? Moniker("module");

        /// <summary>The icon of a plugin: its own image (themed, for this DPI), or the default plugin image. why: why its own
        /// image is not shown (null when it is, or when it has none).</summary>
        object PluginIconOf(Dictionary<string, object> p, bool grey, out string why)
        {
            why = S(p, "iconWarning");
            string light = S(p, "icon"), dark = S(p, "iconDark");
            if (light == null && dark == null) return Moniker("plugin");
            try
            {
                var bg = ThemeBackground();
                var darkTheme = ImageThemingUtilities.IsDark(bg);
                var useDark = darkTheme && dark != null;
                var file = useDark ? dark : light ?? dark;
                var scale = DpiScaleOf(moduleList);
                var key = string.Join("|", file, File.GetLastWriteTimeUtc(file).Ticks, bg, grey, scale, SystemParameters.HighContrast);
                if (pluginIcons.TryGetValue(key, out var cached)) return cached;
                var px = Math.Max(16, (int)Math.Round(16 * scale));
                var raw = LoadIcon(file, px);
                // an iconDark is drawn for a dark background: it is not inverted again (themed against white = greyscale only)
                var themed = ImageThemingUtilities.GetOrCreateThemedBitmapSource(raw, useDark || (file == dark && !darkTheme) ? Colors.White : bg, !grey,
                                                                                 Color.FromArgb(0x80, 0xFF, 0xFF, 0xFF), SystemParameters.HighContrast);
                themed.Freeze();
                pluginIcons[key] = themed;
                return themed;
            }
            catch (Exception ex)
            {
                why = "the icon cannot be drawn: " + ex.Message;
                return Moniker("plugin");
            }
        }

        readonly Dictionary<string, BitmapSource> pluginIcons = new Dictionary<string, BitmapSource>();

        static Color ThemeBackground()
        {
            try { var c = VSColorTheme.GetThemedColor(EnvironmentColors.ToolWindowBackgroundColorKey); return Color.FromArgb(0xFF, c.R, c.G, c.B); }
            catch { return Colors.White; }
        }

        static double DpiScaleOf(Visual v)
        {
            try { var d = VisualTreeHelper.GetDpi(v); return d.DpiScaleX > 0 ? d.DpiScaleX : 1; } catch { return 1; }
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

        /// <summary>A cell of the name column: the icon (16x16) and the name.</summary>
        public sealed class IconCell : DockPanel
        {
            public IconCell() { DataContextChanged += (s, e) => Build(); }

            void Build()
            {
                Children.Clear();
                if (!(DataContext is Line l)) return;
                FrameworkElement img = null;
                if (l.Icon is ImageSource src)
                {
                    img = new Image { Source = src, Stretch = Stretch.Uniform };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                }
                else if (l.Icon != null && l.Icon.GetType() == CrispImage.MonikerProperty.PropertyType)
                {
                    var crisp = new CrispImage { Grayscale = l.IconGrey };
                    crisp.SetValue(CrispImage.MonikerProperty, l.Icon);
                    img = crisp;
                }
                if (img != null)
                {
                    img.Width = img.Height = 16;
                    img.Margin = new Thickness(0, 0, 6, 0);
                    img.VerticalAlignment = VerticalAlignment.Center;
                    img.SnapsToDevicePixels = true;
                    SetDock(img, Dock.Left);
                    Children.Add(img);
                }
                Children.Add(new TextBlock { Text = l.C1, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center });
            }
        }

        /// <summary>The name column of a list (index col) shows the icon of the line left of the name.</summary>
        static void IconColumn(ListView l, int col)
        {
            if (!(l.View is GridView g) || col >= g.Columns.Count) return;
            var c = g.Columns[col];
            c.DisplayMemberBinding = null;
            c.CellTemplate = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(IconCell)) };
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
