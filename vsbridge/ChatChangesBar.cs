// TcAgent Chat - the bar above the input while agent changes wait for review (TcAgent-internal#434):
//   ✎ 3 objects changed  (Overview ›)      ✓ Accept all   ✕ Reject all      (Overview = pill like the @ references)
// Overview opens the window TcAgent Changes (ChangesWindow.cs); Accept all keeps every open change (files only), Reject all
// puts the old code back through this IDE and runs tc_check (asks first). The numbers come from the editor overlay's reading
// of <solution>\.tcagent\changes (ChangeOverlay.cs, BridgePackage.ChangesUpdated); the bar hides when nothing is open.
//
// SPDX-License-Identifier: MIT
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    public sealed partial class ChatControl
    {
        FrameworkElement ChangesBar()
        {
            var label = new TextBlock { VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            label.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            var count = new Run();
            label.Inlines.Add(new Run("✎ ") { Foreground = new SolidColorBrush(Color.FromRgb(60, 170, 75)) });
            label.Inlines.Add(count);
            // Overview as a pill, like the @ references to the Solution Explorer in the input (ChatMentions.cs)
            var pillText = new TextBlock { Text = T("Overview ›", "Übersicht ›"), VerticalAlignment = VerticalAlignment.Center };
            pillText.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            var pill = new Border
            {
                Child = pillText, CornerRadius = new CornerRadius(9), Padding = new Thickness(7, 1, 7, 1), Margin = new Thickness(8, 0, 0, 0),
                Background = MentionPillBack, Cursor = System.Windows.Input.Cursors.Hand, VerticalAlignment = VerticalAlignment.Center,
                ToolTip = T("Every changed object with its diff (window TcAgent Changes)", "Alle geänderten Objekte mit ihrem Diff (Fenster TcAgent Changes)"),
            };
            pill.MouseEnter += (s, e) => pill.Background = MentionPillHover;
            pill.MouseLeave += (s, e) => pill.Background = MentionPillBack;
            pill.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                try { BridgePackage.Instance?.ShowChanges(true); } catch (Exception ex) { BridgePackage.Instance?.LogLine("Changes window: " + ex.Message); }
            };
            var left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            left.Children.Add(label); left.Children.Add(pill);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal };
            var bar = new Border
            {
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(8, 2, 4, 2), Margin = new Thickness(6, 2, 6, 2),
                Visibility = Visibility.Collapsed, Background = new SolidColorBrush(Color.FromArgb(40, 60, 180, 75)),
            };
            bar.SetResourceReference(Border.BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            var dock = new DockPanel();
            DockPanel.SetDock(buttons, Dock.Right); dock.Children.Add(buttons); dock.Children.Add(left);
            bar.Child = dock;

            bool busy = false;
            Button Btn(string text, string tip, bool keep)
            {
                var b = new Button { Content = text, ToolTip = tip, Margin = new Thickness(3, 1, 3, 1), Padding = new Thickness(8, 1, 8, 1) };
                b.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
                b.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
                b.SetResourceReference(BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
                b.Click += async (s, e) =>
                {
                    var sln = BridgePackage.ChangesSolution;
                    if (busy || string.IsNullOrEmpty(sln)) return;
                    if (!keep && MessageBox.Show(T($"Reject ALL {BridgePackage.ChangedObjects} changed objects? The old code comes back, object by object; tc_check runs afterwards.",
                                                   $"ALLE {BridgePackage.ChangedObjects} geänderten Objekte ablehnen? Der alte Code kommt zurück, Objekt für Objekt; danach läuft tc_check."),
                                                 "TcAgent Changes", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
                    busy = true; buttons.IsEnabled = false;
                    try
                    {
                        var (ok, text) = await ChangesControl.DecideAll(sln, keep);
                        Notice((keep ? T("Accepted all: ", "Alle übernommen: ") : T("Rejected all: ", "Alle abgelehnt: ")) + FirstLineOf(text));
                        if (!ok) MessageBox.Show(text, "TcAgent Changes", MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                    catch (Exception ex) { MessageBox.Show(ex.Message, "TcAgent Changes", MessageBoxButton.OK, MessageBoxImage.Error); }
                    finally { busy = false; buttons.IsEnabled = true; }
                };
                return b;
            }
            buttons.Children.Add(Btn("✓ " + T("Accept all", "Alle übernehmen"), T("Keep every open agent change (the code stays)", "Alle offenen Agent-Änderungen behalten (der Code bleibt)"), true));
            buttons.Children.Add(Btn("✕ " + T("Reject all", "Alle ablehnen"), T("Put the old code back for every open agent change", "Für alle offenen Agent-Änderungen den alten Code zurückholen"), false));

            void Show(int objects, int open, string sln)
            {
                bar.Visibility = objects > 0 ? Visibility.Visible : Visibility.Collapsed;
                count.Text = objects == 1 ? T("1 object changed", "1 Objekt geändert") : T($"{objects} objects changed", $"{objects} Objekte geändert");
                bar.ToolTip = T($"{open} open change(s) of an agent, waiting for your review", $"{open} offene Änderung(en) eines Agents warten auf deine Prüfung");
            }
            Action<int, int, string> handler = (o, n, s) => Dispatcher.BeginInvoke(new Action(() => Show(o, n, s)));
            BridgePackage.ChangesUpdated += handler;
            Unloaded += (s, e) => BridgePackage.ChangesUpdated -= handler;
            Loaded += (s, e) => { BridgePackage.ChangesUpdated -= handler; BridgePackage.ChangesUpdated += handler; Show(BridgePackage.ChangedObjects, BridgePackage.OpenChanges, BridgePackage.ChangesSolution); };
            return bar;
        }

        static string FirstLineOf(string s) { var i = (s ?? "").IndexOf('\n'); return i < 0 ? s ?? "" : s.Substring(0, i); }
        static string T(string en, string de) => System.Globalization.CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de" ? de : en;
    }
}
