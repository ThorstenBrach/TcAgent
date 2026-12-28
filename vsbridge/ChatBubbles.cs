// TcAgent Chat - speech bubbles: every answer and every card of the agent comes from the TcAgent figure (left, the tip of
// the bubble at its mouth), every message of the user from the user's picture (right): the Windows account picture, or
// the initials in a coloured circle. While the agent works, thought bubbles rise from the hat of the figure of the running
// answer (two circles and a cloud with three dots, in the free space above the figure).
// AddMessage puts the bubbles (Border with Tag "agent", "card" or "user") into such a row; Bubbles() finds them again.
//
// SPDX-License-Identifier: MIT
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using Microsoft.VisualStudio.PlatformUI;
using Microsoft.Win32;
using Path = System.Windows.Shapes.Path;

namespace TcAgentBridge
{
    public sealed partial class ChatControl
    {
        const double AvatarSize = 30, TailWidth = 8;
        static readonly Geometry TailLeft = Freeze(Geometry.Parse("M8,0 L0,6 L8,12 Z"));
        static readonly Geometry TailLeftEdge = Freeze(Geometry.Parse("M8,0 L0.6,6 L8,12"));      // the frame of a card: the two slanted lines
        static readonly Geometry TailRight = Freeze(Geometry.Parse("M0,0 L8,6 L0,12 Z"));
        static Geometry Freeze(Geometry g) { g.Freeze(); return g; }

        FrameworkElement workingThoughts;      // the thought bubbles of the answer that is being written

        /// <summary>The bubbles of the conversation (Border with Tag agent/card/user), also inside their rows.</summary>
        IEnumerable<Border> Bubbles() =>
            msgs.Children.OfType<FrameworkElement>()
                .Select(e => e is Border b ? b : (e as Grid)?.Children.OfType<Border>().FirstOrDefault(x => x.Tag is string))
                .Where(b => b != null);

        /// <summary>A bubble of the agent (answer, card) or of the user in a row with its speaker; anything else as it is.</summary>
        UIElement Speaker(UIElement e)
        {
            if (!(e is Border bubble) || !(bubble.Tag is string kind) || (kind != "agent" && kind != "card" && kind != "user")) return e;
            var user = kind == "user";
            var row = new Grid { Margin = bubble.Margin, HorizontalAlignment = user ? HorizontalAlignment.Right : HorizontalAlignment.Stretch };
            bubble.Margin = new Thickness(0);
            var avatar = user ? UserAvatar() : AgentAvatar();
            // the tip points at the mouth of the figure (about a third above the bottom of the round picture)
            var tip = Tail(bubble, user, kind == "card");
            var cols = user ? new[] { GridLength.Auto, new GridLength(TailWidth - 1), new GridLength(AvatarSize) }
                            : new[] { new GridLength(AvatarSize), new GridLength(TailWidth - 1), new GridLength(1, GridUnitType.Star) };
            foreach (var c in cols) row.ColumnDefinitions.Add(new ColumnDefinition { Width = c });
            Grid.SetColumn(avatar, user ? 2 : 0); Grid.SetColumn(tip, 1); Grid.SetColumn(bubble, user ? 0 : 2);
            row.Children.Add(bubble); row.Children.Add(tip); row.Children.Add(avatar);
            if (kind == "agent")
            {
                var thoughts = Thoughts();
                thoughts.Tag = avatar;          // hovering the thinking figure shows the thought cloud (ChatLayout.cs)
                Grid.SetColumnSpan(thoughts, 2);
                row.Children.Add(thoughts);
                if (busy) SetWorking(thoughts);
            }
            AddToStart(row, bubble);
            return row;
        }

        const double LongBubble = 180, ToStartHeight = 20;

        /// <summary>
        /// The icon in the lower right corner of a long bubble or card: back to its beginning (#676). It belongs to the row,
        /// not to the card, so it also works on a card that is answered (disabled).
        /// </summary>
        void AddToStart(Grid row, Border bubble)
        {
            var b = BarButton(ChatIcons.ToStart, "To the beginning of this message");
            b.HorizontalAlignment = HorizontalAlignment.Right; b.VerticalAlignment = VerticalAlignment.Bottom;
            b.Margin = new Thickness(0, 0, 4, 3); b.Opacity = 0.6; b.Visibility = Visibility.Collapsed;
            b.Focusable = false;          // Enter still answers the open card
            b.MouseEnter += (s, e) => b.Opacity = 1;
            b.MouseLeave += (s, e) => b.Opacity = 0.6;
            b.Click += (s, e) =>
            {
                if (!msgs.Children.Contains(row)) return;
                scroller.ScrollToVerticalOffset(Math.Max(0, row.TranslatePoint(new Point(0, 0), msgs).Y - 4));
                Flash(bubble);
            };
            Grid.SetColumn(b, Grid.GetColumn(bubble));
            row.Children.Add(b);
            // a line of its own below the text, only when the bubble is too long to see it at a glance
            bubble.SizeChanged += (s, e) =>
            {
                var shown = b.Visibility == Visibility.Visible;
                var isLong = bubble.ActualHeight - (shown ? ToStartHeight : 0) > LongBubble;
                if (isLong == shown) return;
                b.Visibility = isLong ? Visibility.Visible : Visibility.Collapsed;
                var p = bubble.Padding;
                bubble.Padding = new Thickness(p.Left, p.Top, p.Right, p.Bottom + (isLong ? ToStartHeight : -ToStartHeight));
            };
        }

        // the tip of the bubble: in its colour, over a patch in the background colour of the window (it covers the frame of a
        // card where the tip joins it; the translucent bubble colour on top looks the same as inside the bubble)
        FrameworkElement Tail(Border bubble, bool user, bool card)
        {
            var g = new Grid { Width = TailWidth, Height = 12, VerticalAlignment = VerticalAlignment.Bottom, ClipToBounds = false,
                               Margin = user ? new Thickness(-1, 0, 0, 9) : new Thickness(0, 0, -1, card ? 3 : 4) };
            var geo = user ? TailRight : TailLeft;
            var under = new Path { Data = geo, Stretch = Stretch.None };
            under.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            g.Children.Add(under);
            g.Children.Add(new Path { Data = geo, Fill = bubble.Background, Stretch = Stretch.None });
            if (card) g.Children.Add(new Path { Data = TailLeftEdge, Stroke = bubble.BorderBrush, StrokeThickness = 1, StrokeLineJoin = PenLineJoin.Round, Stretch = Stretch.None });
            return g;
        }

        Border AgentAvatar()
        {
            var a = new Border
            {
                Width = AvatarSize, Height = AvatarSize, CornerRadius = new CornerRadius(AvatarSize / 2), VerticalAlignment = VerticalAlignment.Bottom,
                Background = AgentBubble, Child = AgentIcon(26), ToolTip = "TcAgent"
            };
            WatchHover(a);          // a quip when the mouse keeps coming back (ChatHoverQuip.cs, #600)
            return a;
        }

        // ------------------------------------------------------------------ thought bubbles while the agent works
        // above the figure, toward the upper right: two circles and a cloud with three dots, one after another (3 s loop);
        // the cloud keeps a few pixels away from the bubble on the right
        const double ThoughtsHeight = 40, ThoughtLoop = 3;

        FrameworkElement Thoughts()
        {
            var c = new Canvas { Width = AvatarSize + TailWidth - 1, Height = ThoughtsHeight, HorizontalAlignment = HorizontalAlignment.Left,
                                 VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, AvatarSize), IsHitTestVisible = false,
                                 ClipToBounds = false, Visibility = Visibility.Collapsed };
            Border Bubble(double w, double h, double left, double bottom)
            {
                var b = new Border { Width = w, Height = h, CornerRadius = new CornerRadius(Math.Min(w, h) / 2), BorderThickness = new Thickness(1.5),
                                     BorderBrush = DimBrush, Opacity = 0, RenderTransformOrigin = new Point(0.5, 0.5) };
                b.SetResourceReference(Border.BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
                Canvas.SetLeft(b, left); Canvas.SetBottom(b, bottom);
                c.Children.Add(b);
                return b;
            }
            Bubble(6, 6, 21, 0);
            Bubble(8, 8, 24, 8);
            var cloud = Bubble(27, 17, 5, 18);
            var dots = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            for (int i = 0; i < 3; i++)
            {
                var d = new System.Windows.Shapes.Ellipse { Width = 3, Height = 3, Margin = new Thickness(i == 0 ? 0 : 2.5, 0, 0, 0), Opacity = 0.25 };
                d.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, EnvironmentColors.ToolWindowTextBrushKey);
                dots.Children.Add(d);
            }
            cloud.Child = dots;
            return c;
        }

        /// <summary>Thought bubbles on the figure of the running answer; null: the turn is over, they go.</summary>
        void SetWorking(FrameworkElement thoughts)
        {
            if (workingThoughts != null) { Animate(workingThoughts, false); SetThinkingFigure(workingThoughts, false); }
            workingThoughts = thoughts;
            if (thoughts != null) { Animate(thoughts, true); SetThinkingFigure(thoughts, true); }
        }

        // on: shown and moving (still, if Windows has the animations in windows switched off); the row is tall enough for
        // them while they show, so they never reach into the message above
        static void Animate(FrameworkElement thoughts, bool on)
        {
            var c = (Canvas)thoughts;
            if (c.Parent is Grid row) row.MinHeight = on ? AvatarSize + ThoughtsHeight + 2 : 0;
            c.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            var move = on && SystemParameters.ClientAreaAnimation;
            int n = 0;
            foreach (var b in c.Children.OfType<Border>())
            {
                var delay = TimeSpan.FromSeconds(0.25 * n++);
                if (!move) { b.BeginAnimation(OpacityProperty, null); b.RenderTransform = Transform.Identity; b.Opacity = on ? 1 : 0; }
                else
                {
                    var up = new TranslateTransform(); var size = new ScaleTransform();
                    var t = new TransformGroup(); t.Children.Add(size); t.Children.Add(up);
                    b.RenderTransform = t;
                    DoubleAnimationUsingKeyFrames Keys(params (double At, double Value)[] k)
                    {
                        var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromSeconds(ThoughtLoop), RepeatBehavior = RepeatBehavior.Forever, BeginTime = delay };
                        foreach (var (at, v) in k) a.KeyFrames.Add(new EasingDoubleKeyFrame(v, KeyTime.FromTimeSpan(TimeSpan.FromSeconds(at * ThoughtLoop)), new SineEase()));
                        return a;
                    }
                    b.Opacity = 0;
                    b.BeginAnimation(OpacityProperty, Keys((0, 0), (0.10, 1), (0.72, 1), (0.86, 0), (1, 0)));
                    up.BeginAnimation(TranslateTransform.YProperty, Keys((0, 3), (0.10, 0), (0.72, 0), (0.86, -3), (1, -3)));
                    var grow = Keys((0, 0.6), (0.10, 1), (1, 1));
                    size.BeginAnimation(ScaleTransform.ScaleXProperty, grow); size.BeginAnimation(ScaleTransform.ScaleYProperty, grow);
                }
                if (b.Child is StackPanel dots)
                {
                    int i = 0;
                    foreach (var d in dots.Children.OfType<UIElement>())
                        d.BeginAnimation(OpacityProperty, move ? new DoubleAnimation(0.25, 0.9, TimeSpan.FromSeconds(0.5))
                                                                     { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever, BeginTime = TimeSpan.FromSeconds(0.2 * i++) } : null);
                }
            }
        }

        // ------------------------------------------------------------------ the picture of the user
        static ImageSource userPicture;
        static string userInitials;
        static bool userLooked;

        FrameworkElement UserAvatar()
        {
            LookUpUser();
            var circle = new Border { Width = AvatarSize, Height = AvatarSize, CornerRadius = new CornerRadius(AvatarSize / 2), VerticalAlignment = VerticalAlignment.Bottom,
                                      ToolTip = Environment.UserName };
            if (userPicture != null)
                circle.Background = new ImageBrush(userPicture) { Stretch = Stretch.UniformToFill };
            else
            {
                circle.Background = InitialsBrush(userInitials);
                circle.Child = new TextBlock { Text = userInitials, Foreground = Brushes.White, FontSize = 12, FontWeight = FontWeights.SemiBold,
                                               HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            }
            return circle;
        }

        // once per IDE session: the account picture Windows keeps for the user (HKLM ...\AccountPicture\Users\<SID>, ImageNN =
        // a jpg in C:\Users\Public\AccountPictures) unless it is the grey placeholder, else the initials of the display name
        // (or of the user name)
        static void LookUpUser()
        {
            if (userLooked) return;
            userLooked = true;
            try
            {
                var sid = System.Security.Principal.WindowsIdentity.GetCurrent().User?.Value;
                using (var k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\AccountPicture\Users\" + sid))
                    foreach (var size in new[] { "Image96", "Image192", "Image64", "Image48", "Image40", "Image32" })
                        if (k?.GetValue(size) is string file && File.Exists(file))
                        {
                            var bmp = new BitmapImage();
                            bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.DecodePixelWidth = 96; bmp.UriSource = new Uri(file); bmp.EndInit();
                            bmp.Freeze();
                            userPicture = IsPlaceholder(bmp) ? null : bmp;
                            break;
                        }
            }
            catch { userPicture = null; }
            userInitials = Initials(DisplayName() ?? Environment.UserName);
        }

        // the grey figure Windows gives an account without its own picture (it is copied there as a jpg too): only grey
        // pixels - then the initials say more; a black-and-white photo is taken for it as well
        static bool IsPlaceholder(BitmapSource bmp)
        {
            try
            {
                var c = new FormatConvertedBitmap(bmp, PixelFormats.Bgra32, null, 0);
                int w = c.PixelWidth, h = c.PixelHeight, stride = w * 4;
                var px = new byte[stride * h];
                c.CopyPixels(px, stride, 0);
                int coloured = 0;
                for (int i = 0; i < px.Length; i += 4)
                    if (Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])) - Math.Min(px[i], Math.Min(px[i + 1], px[i + 2])) > 16) coloured++;
                return coloured < w * h / 100;
            }
            catch { return false; }
        }

        [DllImport("secur32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern bool GetUserNameEx(int format, StringBuilder name, ref uint size);

        static string DisplayName()
        {
            try
            {
                uint n = 256; var sb = new StringBuilder((int)n);
                if (GetUserNameEx(3 /* NameDisplay */, sb, ref n) && sb.Length > 0) return sb.ToString();
            }
            catch { }
            return null;
        }

        // "Anna Maria Schmidt" -> "AS", "Schmidt, Anna" -> "AS", "anna.schmidt" -> "AS", "anna" -> "AN"
        internal static string Initials(string name)
        {
            name = (name ?? "").Trim();
            if (name.Contains(","))
            {
                var p = name.Split(new[] { ',' }, 2);
                name = p[1].Trim() + " " + p[0].Trim();
            }
            var words = name.Split(new[] { ' ', '.', '_', '-' }, StringSplitOptions.RemoveEmptyEntries).Where(w => char.IsLetterOrDigit(w[0])).ToList();
            if (words.Count == 0) return "?";
            if (words.Count == 1) return words[0].Substring(0, Math.Min(2, words[0].Length)).ToUpperInvariant();
            return (words[0].Substring(0, 1) + words[words.Count - 1].Substring(0, 1)).ToUpperInvariant();
        }

        // a colour that stays the same for the same initials, dark enough for white text in both themes
        static Brush InitialsBrush(string initials)
        {
            var palette = new[] { Color.FromRgb(0x87, 0x64, 0xB8), Color.FromRgb(0x00, 0x78, 0xD4), Color.FromRgb(0x03, 0x83, 0x87), Color.FromRgb(0xCA, 0x50, 0x10),
                                  Color.FromRgb(0x49, 0x82, 0x05), Color.FromRgb(0xC2, 0x39, 0xB3), Color.FromRgb(0x69, 0x79, 0x7E) };
            var h = 0;
            foreach (var c in initials ?? "") h = h * 31 + c;
            return Freeze(new SolidColorBrush(palette[((h % palette.Length) + palette.Length) % palette.Length]));
        }
    }
}
