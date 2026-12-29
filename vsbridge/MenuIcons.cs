// The icons in the menus of TcAgent: images of the VS catalog in the colors of the menu (TcAgent-internal#621, #691).
// Which entry has which icon: MenuIconTable.cs.
//
// SPDX-License-Identifier: MIT
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    internal static class MenuIcons
    {
        // CrispImage and the moniker by reflection: the XAE Shell build has no reference to the ImageMoniker type; outside VS
        // (no image service) there is simply no icon
        static readonly Guid CatalogGuid = new Guid("ae27a6b0-e345-4288-96df-5eaf394ee369");

        static readonly System.Collections.Generic.Dictionary<string, Type> types = new System.Collections.Generic.Dictionary<string, Type>();

        // on the UI thread only; kept once found (a menu asks once per entry)
        static Type LoadedType(string name) => types.TryGetValue(name, out var known) ? known : Find(name) is Type t ? types[name] = t : null;

        static Type Find(string name) =>
            AppDomain.CurrentDomain.GetAssemblies().Where(a => a.GetName().Name.StartsWith("Microsoft.VisualStudio", StringComparison.Ordinal))
                     .Select(a => { try { return a.GetType(name, false); } catch { return null; } }).FirstOrDefault(t => t != null);

        /// <summary>A 16 px image of the VS image catalog (KnownImageIds id), or null.</summary>
        internal static FrameworkElement Catalog(int id)
        {
            try
            {
                var t = LoadedType("Microsoft.VisualStudio.Imaging.CrispImage");
                var p = t?.GetProperty("Moniker");
                if (p == null) return null;
                var img = (FrameworkElement)Activator.CreateInstance(t);
                img.Width = img.Height = 16;
                var m = Activator.CreateInstance(p.PropertyType);
                p.PropertyType.GetField("Guid").SetValue(m, CatalogGuid);
                p.PropertyType.GetField("Id").SetValue(m, id);
                p.SetValue(img, m);
                return img;
            }
            catch { return null; }
        }

        /// <summary>Gives the menu its icons each time it opens (entries and names may be made then - call this after their own
        /// Opened handler). An entry that has an icon already or can be ticked stays as it is.</summary>
        internal static ContextMenu On(ContextMenu menu)
        {
            menu.Opened += (s, e) => { Fill(menu); Theme(menu); };
            return menu;
        }

        static void Fill(ItemsControl items)
        {
            foreach (var mi in items.Items.OfType<MenuItem>())
            {
                try
                {
                    if (mi.Icon == null && !mi.IsCheckable && mi.Header is string label)
                    {
                        var symbol = MenuIconTable.Symbol(label);
                        var id = symbol == null ? MenuIconTable.Of(label) : 0;
                        if (symbol != null)
                        {
                            mi.Icon = new TextBlock { Text = symbol, FontWeight = FontWeights.Bold, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                                                      Foreground = Color(symbol) };
                            if (MenuIconTable.Mark(label) != null) mi.Header = label.Substring(2);
                        }
                        else if (id > 0 && Catalog(id) is FrameworkElement icon)
                        {
                            mi.Icon = icon;
                            // pale with the entry
                            icon.Opacity = mi.IsEnabled ? 1 : 0.4;
                            mi.IsEnabledChanged += (s, e) => icon.Opacity = mi.IsEnabled ? 1 : 0.4;
                        }
                    }
                }
                catch { }      // an icon is never worth a menu that does not open
                Fill(mi);
            }
        }

        // middle tones that can be read on a light and on a dark menu
        static readonly Brush Green = Frozen(0x2E, 0xA0, 0x43), Red = Frozen(0xE0, 0x4A, 0x3F), Orange = Frozen(0xE0, 0x8A, 0x1E), Gray = Frozen(0x88, 0x88, 0x88);
        static Brush Color(string symbol) => symbol == "✓" ? Green : symbol == "✕" ? Red : symbol == "◐" ? Orange : Gray;
        static Brush Frozen(byte r, byte g, byte b) { var x = new SolidColorBrush(System.Windows.Media.Color.FromRgb(r, g, b)); x.Freeze(); return x; }

        /// <summary>The icons of a menu in the colours of its background (dark theme: light icons), as VS does in its own menus.
        /// The colour is VS's menu colour (the menu's own Background can be the light WPF default even when the theme draws it
        /// dark), set on the menu and on every icon of it and its submenus (TcAgent-internal#621).</summary>
        internal static void Theme(ItemsControl menu)
        {
            try
            {
                var dp = LoadedType("Microsoft.VisualStudio.PlatformUI.ImageThemingUtilities")?.GetField("ImageBackgroundColorProperty")?.GetValue(null) as DependencyProperty;
                if (dp == null) return;
                Color? back = menu.TryFindResource(EnvironmentColors.CommandBarMenuBackgroundGradientBeginColorKey) as Color?;
                if (back == null || back.Value.A < 200) back = (menu.TryFindResource(EnvironmentColors.ToolWindowBackgroundBrushKey) as SolidColorBrush)?.Color;
                if (back == null) return;
                menu.SetValue(dp, back.Value);
                void Icons(ItemsControl items)
                {
                    foreach (var mi in items.Items.OfType<MenuItem>())
                    {
                        if (mi.Icon is DependencyObject icon) icon.SetValue(dp, back.Value);
                        Icons(mi);
                    }
                }
                Icons(menu);
            }
            catch { }
        }
    }
}
