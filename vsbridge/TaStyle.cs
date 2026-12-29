// One look for the windows of TcAgent (TcAgent-internal#686): the control styles of TcAgentStyle.xaml with colors derived from
// the theme of the IDE. Used by the settings window and the dialogs; the tool windows follow.
//
//   TaStyle.Apply(w)            after the window was created (and after the themed dialog styles of the IDE)
//   TaStyle.Part(panel)         the same for a part of a tool window that does not have the look yet (notices of the chat)
//   TaStyle.Use(el, "Ta.Card")  a style by name; without the look (high contrast) the element keeps the look of the IDE
//   TaStyle.Cards(body)         groups the children of a settings page into cards, one per TaStyle.Section
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.VisualStudio.Shell;

namespace TcAgentBridge
{
    internal static class TaStyle
    {
        // templates belong to the thread that read them
        [ThreadStatic] static ResourceDictionary styles;
        static ResourceDictionary Styles
        {
            get
            {
                if (styles != null) return styles;
                using (var s = typeof(TaStyle).Assembly.GetManifestResourceStream("TcAgent.style.xaml"))
                    return styles = (ResourceDictionary)XamlReader.Load(s);
            }
        }

        /// <summary>Gives a window the look. With high contrast Windows decides the look, then nothing changes; the same when the
        /// styles cannot be read - a dialog without the look is better than none.</summary>
        internal static void Apply(Window w)
        {
            if (SystemParameters.HighContrast) return;
            try
            {
                var all = Styles;
                Colors(w.Resources);
                // into the resources of the window itself: they win over the themed dialog styles, which the IDE merges into it
                foreach (var key in all.Keys.Cast<object>().ToList()) w.Resources[key] = all[key];
                w.UseLayoutRounding = true;
                TextOptions.SetTextFormattingMode(w, VisualTreeHelper.GetDpi(w).DpiScaleX > 1.25 ? TextFormattingMode.Ideal : TextFormattingMode.Display);
            }
            catch (Exception ex) { BridgePackage.Instance?.LogLine("Window style: " + ex.Message); return; }
            // the condition window and the shortcuts stay open while the theme changes
            ThemeChangedEventHandler changed = e => { try { Colors(w.Resources); } catch { } };
            VSColorTheme.ThemeChanged += changed;
            w.Closed += (s, e) => VSColorTheme.ThemeChanged -= changed;
        }

        /// <summary>Gives one part of a tool window the look; the rest of the window stays as it is.</summary>
        internal static T Part<T>(T part) where T : FrameworkElement
        {
            if (SystemParameters.HighContrast) return part;
            try
            {
                var all = Styles;
                Part(part.Resources);
                foreach (var key in all.Keys.Cast<object>().ToList()) part.Resources[key] = all[key];
            }
            catch (Exception ex) { BridgePackage.Instance?.LogLine("Window style: " + ex.Message); return part; }
            // only while it is shown, so that the event of the IDE does not keep a closed window; Loaded can come twice in a row
            ThemeChangedEventHandler changed = e => { try { Part(part.Resources); } catch { } };
            part.Loaded += (s, e) => { VSColorTheme.ThemeChanged -= changed; VSColorTheme.ThemeChanged += changed; changed(null); };
            part.Unloaded += (s, e) => VSColorTheme.ThemeChanged -= changed;
            return part;
        }

        /// <summary>Only the colors of the look for one part of a tool window, for controls that use a style of the look by name or by
        /// TaStyle.Named; everything else in the part keeps its look.</summary>
        internal static T Tint<T>(T part) where T : FrameworkElement
        {
            if (SystemParameters.HighContrast) return part;
            ThemeChangedEventHandler changed = e => { try { Colors(part.Resources); } catch { } };
            changed(null);
            part.Loaded += (s, e) => { VSColorTheme.ThemeChanged -= changed; VSColorTheme.ThemeChanged += changed; changed(null); };
            part.Unloaded += (s, e) => VSColorTheme.ThemeChanged -= changed;
            return part;
        }

        static void Part(ResourceDictionary r)
        {
            Colors(r);
            r[EnvironmentColors.ToolWindowBorderBrushKey] = r["Ta.Line"];      // the lines and frames of the window as quiet as those of the look
        }

        /// <summary>A style by name, or by type for the one of all controls of a kind, for places without a resource reference (the header of a GridView, BasedOn); null without the look.</summary>
        internal static Style Named(object style)
        {
            if (SystemParameters.HighContrast) return null;
            try { return Styles[style] as Style; } catch { return null; }
        }

        /// <summary>The corner between the two scroll bars of a list with columns: WPF paints it in the gray of Windows with white
        /// lines, bright in a dark theme. No color key reaches it, so the element itself is hidden once the template is there.</summary>
        internal static void PlainCorner(FrameworkElement list)
        {
            if (SystemParameters.HighContrast) return;
            void Hide(DependencyObject o)
            {
                for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(o); i++)
                {
                    var c = System.Windows.Media.VisualTreeHelper.GetChild(o, i);
                    if (c is ScrollContentPresenter || c is System.Windows.Controls.Primitives.ScrollBar) continue;
                    if (c is DockPanel d && d.Children.Count > 0 && d.Children.OfType<System.Windows.Shapes.Rectangle>().Count() == d.Children.Count) d.Opacity = 0;
                    else Hide(c);
                }
            }
            list.Loaded += (s, e) => Hide(list);
            list.SizeChanged += (s, e) => Hide(list);      // a list on a tab that opens later has its template only then
        }

        /// <summary>A named style instead of the local template and colors of a control (tool bar buttons, tabs).</summary>
        internal static T Soft<T>(T c, string style) where T : Control
        {
            if (SystemParameters.HighContrast) return c;
            foreach (var p in new[] { Control.TemplateProperty, Control.PaddingProperty, Control.BackgroundProperty, Control.BorderBrushProperty }) c.ClearValue(p);
            return Use(c, style);
        }

        /// <summary>A rounded frame around a list or the details of a tool window.</summary>
        internal static Border Card(UIElement child, Thickness margin = default) =>
            Line(new Border { Child = child, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(4), Margin = margin });

        internal static T Use<T>(T element, string style) where T : FrameworkElement
        {
            if (!SystemParameters.HighContrast) element.SetResourceReference(FrameworkElement.StyleProperty, style);
            return element;
        }

        /// <summary>A border in a color of the look; with high contrast the border color of the IDE.</summary>
        internal static Border Line(Border b, string color = "Ta.Line")
        {
            b.SetResourceReference(Border.BorderBrushProperty, SystemParameters.HighContrast ? (object)EnvironmentColors.ToolWindowBorderBrushKey : color);
            return b;
        }

        // ------------------------------------------------------------------ cards
        static readonly DependencyProperty SectionProperty = DependencyProperty.RegisterAttached("Section", typeof(bool), typeof(TaStyle), new PropertyMetadata(false));

        /// <summary>Marks a heading: Cards starts a new card with it.</summary>
        internal static T Section<T>(T heading) where T : DependencyObject { heading.SetValue(SectionProperty, true); return heading; }

        /// <summary>Moves the children of a page into cards. The elements stay the same, so code that shows, hides or fills them
        /// later still works; only adding to the page itself has to be done before.</summary>
        internal static void Cards(Panel body)
        {
            if (SystemParameters.HighContrast) return;
            var children = body.Children.Cast<UIElement>().ToList();
            body.Children.Clear();
            StackPanel card = null;
            foreach (var c in children)
            {
                var section = (bool)c.GetValue(SectionProperty);
                if (card == null || section)
                {
                    card = new StackPanel();
                    body.Children.Add(Use(new Border { Child = card }, "Ta.Card"));
                    if (section && c is FrameworkElement h) h.Margin = new Thickness(h.Margin.Left, 0, h.Margin.Right, Math.Max(6, h.Margin.Bottom));
                }
                card.Children.Add(c);
            }
        }

        // ------------------------------------------------------------------ colors
        /// <summary>The colors of the look from four colors of the theme: background, text, highlight and link.</summary>
        static void Colors(ResourceDictionary r)
        {
            Color C(ThemeResourceKey key, Color fallback)
            {
                try { var c = VSColorTheme.GetThemedColor(key); if (c.A > 0) return Color.FromRgb(c.R, c.G, c.B); } catch { }
                return fallback;
            }
            var back = C(ThemedDialogColors.WindowPanelColorKey, Color.FromRgb(0xFB, 0xFC, 0xFE));
            var text = C(ThemedDialogColors.WindowPanelTextColorKey, Color.FromRgb(0x1E, 0x1E, 0x1E));
            var dark = Luminance(back) < Luminance(text);
            foreach (var kv in Palette(back, text, C(EnvironmentColors.SystemHighlightColorKey, Color.FromRgb(0x0F, 0x6C, 0xBD)), C(EnvironmentColors.ControlLinkTextColorKey, dark ? Color.FromRgb(0x6C, 0xB6, 0xFF) : Color.FromRgb(0x0F, 0x6C, 0xBD))))
            {
                var b = new SolidColorBrush(kv.Value); b.Freeze();
                r["Ta." + kv.Key] = b;
            }
        }

        internal static Dictionary<string, Color> Palette(Color back, Color text, Color accent, Color link)
        {
            var dark = Luminance(back) < Luminance(text);
            // white text on the accent color: darker until it can be read (4.5 : 1, WCAG)
            while (Contrast(accent, System.Windows.Media.Colors.White) < 4.5) accent = Mix(accent, System.Windows.Media.Colors.Black, 0.06);
            return new Dictionary<string, Color>
            {
                ["Back"] = back, ["Text"] = text,
                ["Side"] = Mix(back, dark ? System.Windows.Media.Colors.White : accent, 0.04),
                ["Muted"] = Mix(text, back, 0.33),
                ["Line"] = Mix(back, text, 0.14),
                ["Field"] = Mix(back, System.Windows.Media.Colors.White, dark ? 0.05 : 1),
                ["FieldLine"] = Mix(back, text, 0.50),
                ["ButtonLine"] = Mix(back, text, 0.26),
                ["Popup"] = Mix(back, System.Windows.Media.Colors.White, dark ? 0.06 : 1),
                ["Hover"] = Color.FromArgb(0x16, text.R, text.G, text.B),
                ["Press"] = Color.FromArgb(0x28, text.R, text.G, text.B),
                ["Accent"] = accent, ["AccentText"] = System.Windows.Media.Colors.White, ["Link"] = link,
                ["Select"] = Color.FromArgb(dark ? (byte)0x55 : (byte)0x20, accent.R, accent.G, accent.B),
                ["Thumb"] = Color.FromArgb(0x60, text.R, text.G, text.B),
            };
        }

        static Color Mix(Color a, Color b, double t) => Color.FromRgb((byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));

        static double Luminance(Color c)
        {
            double L(byte v) { var x = v / 255.0; return x <= 0.03928 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            return 0.2126 * L(c.R) + 0.7152 * L(c.G) + 0.0722 * L(c.B);
        }

        internal static double Contrast(Color a, Color b)
        {
            var x = Luminance(a); var y = Luminance(b);
            return (Math.Max(x, y) + 0.05) / (Math.Min(x, y) + 0.05);
        }
    }
}
