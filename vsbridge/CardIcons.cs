// TcAgent Chat - the icons of the cards (TcAgent-internal#703): filled and colored vectors instead of characters of a font,
// sharp at every scaling, in the colors for the light and the dark theme. The texts keep their mark ("✔ Applied") in the
// code; CardLine shows it as an icon in front of the text.
// Path data from Fluent UI System Icons (20 px, filled), https://github.com/microsoft/fluentui-system-icons,
// MIT License, Copyright (c) 2020 Microsoft Corporation (see THIRD-PARTY-NOTICES.md).
//
// SPDX-License-Identifier: MIT
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    static class CardIcons
    {
        const string Confirm = "F1 M9.72 2.08a.5.5 0 0 1 .56 0q2.9 1.94 6.3 2.43A.5.5 0 0 1 17 5v4.5c0 3.9-2.3 6.73-6.82 8.47a.5.5 0 0 1-.36 0C5.31 16.23 3 13.39 3 9.5V5a.5.5 0 0 1 .43-.5 15 15 0 0 0 6.3-2.42M10 6a.5.5 0 0 0-.5.5v5a.5.5 0 0 0 1 0v-5A.5.5 0 0 0 10 6m0 8.5a.75.75 0 1 0 0-1.5.75.75 0 0 0 0 1.5";
        const string Permission = "F1 M10 1a4 4 0 0 1 4 4v2.05a2.5 2.5 0 0 1 2 2.45v6a2.5 2.5 0 0 1-2.5 2.5h-7A2.5 2.5 0 0 1 4 15.5v-6c0-1.2.86-2.22 2-2.45V5a4 4 0 0 1 4-4m0 10.5a1 1 0 1 0 0 2 1 1 0 0 0 0-2M10 2a3 3 0 0 0-3 3v2h6V5a3 3 0 0 0-3-3";
        const string Question = "F1 M10 2a8 8 0 1 1 0 16 8 8 0 0 1 0-16m0 11.5a.75.75 0 1 0 0 1.5.75.75 0 0 0 0-1.5m0-8A2.5 2.5 0 0 0 7.5 8a.5.5 0 0 0 1 0 1.5 1.5 0 1 1 2.63.98l-.1.11-.12.1-.25.19q-.19.14-.35.32A3.2 3.2 0 0 0 9.5 12a.5.5 0 0 0 1 0c0-.76.2-1.25.53-1.61l.08-.08.08-.07.09-.07.22-.17.15-.12A2.5 2.5 0 0 0 10 5.5";
        const string Edit = "F1 M12.92 2.87a2.97 2.97 0 0 1 4.2 4.21l-.66.67-4.2-4.2zm-1.38 1.38-8 8q-.49.5-.65 1.2l-.88 3.94a.5.5 0 0 0 .6.6l3.92-.87q.72-.16 1.24-.68l7.98-7.98z";
        const string Warning = "F1 M7.37 3.56a3 3 0 0 1 5.26 0l5.5 10A3 3 0 0 1 15.5 18h-11a3 3 0 0 1-2.63-4.44zM10 12.75a.75.75 0 1 0 0 1.5.75.75 0 0 0 0-1.5m0-6.25a.5.5 0 0 0-.5.5v4a.5.5 0 0 0 1 0V7a.5.5 0 0 0-.5-.5";
        const string Done = "F1 M10 2a8 8 0 1 1 0 16 8 8 0 0 1 0-16m3.36 5.65a.5.5 0 0 0-.64-.06l-.07.06L9 11.3 7.35 9.65l-.07-.06a.5.5 0 0 0-.7.7l.07.07 2 2 .07.06c.17.11.4.11.56 0l.07-.06 4-4 .07-.08a.5.5 0 0 0-.06-.63";
        const string No = "F1 M10 2a8 8 0 1 1 0 16 8 8 0 0 1 0-16M7.8 7.11a.5.5 0 0 0-.63.06l-.06.07a.5.5 0 0 0 .06.64L9.3 10l-2.12 2.12-.06.07a.5.5 0 0 0 .06.64l.07.06c.2.13.47.11.64-.06L10 10.7l2.12 2.12.07.06c.2.13.46.11.64-.06l.06-.07a.5.5 0 0 0-.06-.64L10.7 10l2.12-2.12.06-.07a.5.5 0 0 0-.06-.64l-.07-.06a.5.5 0 0 0-.64.06L10 9.3 7.88 7.17z";
        const string Expired = "F1 M13.69 5.4q.3-.67.31-1.4H6a3.4 3.4 0 0 0 1.22 2.56l1.82 1.52a2.5 2.5 0 0 1 .9 1.92q0 .56-.24 1.06t-.66.86l-1.82 1.52q-.58.47-.9 1.16-.3.67-.32 1.4h8q0-.73-.31-1.4a3.4 3.4 0 0 0-.91-1.16L11 11.91q-.42-.35-.65-.85a2.4 2.4 0 0 1-.29-1.06q.02-.56.29-1.06.23-.5.65-.85l1.78-1.53q.59-.47.91-1.16";
        const string Clock = "F1 M7 2.5c0-.28.22-.5.5-.5h4a.5.5 0 0 1 0 1h-4a.5.5 0 0 1-.5-.5m7.45 1.43c.2-.2.51-.2.7 0l1.42 1.41a.5.5 0 1 1-.7.71l-1.42-1.41a.5.5 0 0 1 0-.71M16.5 11a7 7 0 1 1-14 0 7 7 0 0 1 14 0M9 6.5v5a.5.5 0 0 0 1 0v-5a.5.5 0 0 0-1 0";

        // light and dark theme
        static readonly Brush[] Orange = { Solid(0xD9, 0x7A, 0x06), Solid(0xF5, 0xA3, 0x3B) }, Blue = { Solid(0x0F, 0x6C, 0xBD), Solid(0x4C, 0xA6, 0xF5) },
                                Green = { Solid(0x10, 0x7C, 0x10), Solid(0x5D, 0xC2, 0x6A) }, Red = { Solid(0xC5, 0x0F, 0x1F), Solid(0xF1, 0x70, 0x7B) },
                                Gray = { Solid(0x70, 0x70, 0x70), Solid(0xA8, 0xA8, 0xA8) };

        static Brush Solid(byte r, byte g, byte b) { var x = new SolidColorBrush(Color.FromRgb(r, g, b)); x.Freeze(); return x; }

        static readonly Dictionary<string, (string Data, Brush[] Color)> Marks = new Dictionary<string, (string, Brush[])>
        {
            ["\u26D4"] = (Confirm, Orange), ["\U0001F512"] = (Permission, Blue), ["\u2753"] = (Question, Blue), ["\u270E"] = (Edit, Blue), ["\u26A0"] = (Warning, Orange),
            ["\u2714"] = (Done, Green), ["\u2716"] = (No, Red), ["\u231B"] = (Expired, Gray), ["\u23F1"] = (Clock, Gray)
        };

        /// <summary>Takes the mark off the beginning of a text ("✔ Applied"); null = it has none.</summary>
        internal static string Mark(ref string text)
        {
            var at = (text ?? "").IndexOf(' ');
            if (at <= 0 || !Marks.ContainsKey(text.Substring(0, at))) return null;
            var mark = text.Substring(0, at);
            text = text.Substring(at + 1);
            return mark;
        }

        /// <summary>The icon of a mark, in the color of the theme.</summary>
        internal static FrameworkElement Icon(string mark, double size)
        {
            var (data, color) = Marks[mark];
            var path = new Path { Data = Geometry.Parse(data), Fill = color[0] };
            void Paint()
            {
                var c = (path.TryFindResource(EnvironmentColors.ToolWindowBackgroundBrushKey) as SolidColorBrush)?.Color ?? Colors.White;
                path.Fill = color[c.R * 0.299 + c.G * 0.587 + c.B * 0.114 < 128 ? 1 : 0];
            }
            path.Loaded += (s, e) => Paint();          // the theme is known once the icon is in a window
            var canvas = new Canvas { Width = 20, Height = 20 };
            canvas.Children.Add(path);
            return new Viewbox { Width = size, Height = size, Child = canvas, VerticalAlignment = VerticalAlignment.Top };
        }
    }

    /// <summary>A line of a card: the icon of its mark and the text behind it, wrapped below its own beginning.</summary>
    sealed class CardLine : DockPanel
    {
        internal readonly TextBlock Body;
        readonly double size, gap;
        FrameworkElement icon;
        string shown;

        internal CardLine(TextBlock body, double size, double gap)
        {
            Body = body; this.size = size; this.gap = gap;
            Margin = body.Margin;
            body.Margin = new Thickness(0);
            body.VerticalAlignment = VerticalAlignment.Center;
            LastChildFill = true;
            Children.Add(body);
            var text = body.Text;
            body.Text = "";
            Text = text;
        }

        /// <summary>The text with its mark ("✔ Applied").</summary>
        internal string Text
        {
            set
            {
                var mark = CardIcons.Mark(ref value);
                Body.Text = value ?? "";
                if (mark == shown) return;
                if (icon != null) Children.Remove(icon);
                icon = null; shown = mark;
                if (mark == null) return;
                icon = CardIcons.Icon(mark, size);
                icon.Margin = new Thickness(0, 0, gap, 0);
                SetDock(icon, Dock.Left);
                Children.Insert(0, icon);
            }
        }
    }
}
