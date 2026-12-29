// TcAgent Chat - the head of the chat (TcAgent-internal#570): the name of the conversation on the left, on the right the
// client as a rounded picker, the sound mode and the menu. In a narrow chat the picker shows only its status dot and
// the arrow (the name is in its tooltip), so that the name of the conversation keeps its space.
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using Microsoft.VisualStudio.PlatformUI;

namespace TcAgentBridge
{
    partial class ChatControl
    {
        const double HeadNarrow = 380;              // the head is narrower: the picker without the name
        readonly TextBlock chatTitle = new TextBlock { FontSize = 15, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(4, 0, 8, 1) };
        readonly TextBlock pickDot = new TextBlock { FontFamily = new FontFamily("Segoe UI Symbol"), VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock pickName = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0) };

        /// <summary>The bar at the top; the buttons at its right end are docked already.</summary>
        Border ChatHead(DockPanel top)
        {
            var arrow = new Path { Data = Geometry.Parse("M0,0 L3.5,3.5 L7,0"), StrokeThickness = 1.2, Margin = new Thickness(8, 1, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            arrow.SetResourceReference(Shape.StrokeProperty, EnvironmentColors.ToolWindowTextBrushKey);
            var face = new StackPanel { Orientation = Orientation.Horizontal };
            face.Children.Add(pickDot); face.Children.Add(pickName); face.Children.Add(arrow);
            // the face is our own content (Tag): the selection box of a ComboBox is only a picture of the entry and could not leave out the name
            backendBox.Tag = face;
            backendBox.Template = (ControlTemplate)XamlReader.Parse(PickTemplate);
            backendBox.MinWidth = 0; backendBox.Height = 25; backendBox.Margin = new Thickness(0);
            backendBox.VerticalAlignment = VerticalAlignment.Center;
            backendBox.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            backendBox.SetResourceReference(BackgroundProperty, EnvironmentColors.ToolWindowBackgroundBrushKey);
            backendBox.SetResourceReference(BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            backendBox.SelectionChanged += (s, e) => ShowPick();
            ShowPick();
            DockPanel.SetDock(backendBox, Dock.Right);
            top.Children.Add(backendBox);

            chatTitle.SetResourceReference(TextBlock.ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
            top.Children.Add(chatTitle);
            ShowTitle(null);
            top.SizeChanged += (s, e) => { if (e.WidthChanged) pickName.Visibility = e.NewSize.Width < HeadNarrow ? Visibility.Collapsed : Visibility.Visible; };

            var head = new Border { Child = top, BorderThickness = new Thickness(0, 0, 0, 1) };
            head.SetResourceReference(Border.BorderBrushProperty, EnvironmentColors.ToolWindowBorderBrushKey);
            return head;
        }

        /// <summary>A button of the head: without a box, with the hover of the tool bars.</summary>
        static void HeadButton(Button b)
        {
            b.Template = TcUnitControl.FlatButton;
            b.Height = 25;
            b.SetResourceReference(ForegroundProperty, EnvironmentColors.ToolWindowTextBrushKey);
        }

        /// <summary>The picker shows the chosen client; its dot follows the state of the client.</summary>
        void ShowPick()
        {
            var be = Current;
            pickName.Text = ShortName(be?.Name) ?? "";
            System.Windows.Automation.AutomationProperties.SetName(backendBox, be?.Name ?? "Client");
            if (be != null && backendState.TryGetValue(be.Key, out var e))
            {
                pickDot.SetBinding(TextBlock.TextProperty, new Binding("Text") { Source = e.Dot });
                pickDot.SetBinding(TextBlock.ForegroundProperty, new Binding("Foreground") { Source = e.Dot });
            }
            else { BindingOperations.ClearAllBindings(pickDot); pickDot.Text = ""; }
        }

        /// <summary>The name of the conversation; without one a new chat says so.</summary>
        void ShowTitle(string title)
        {
            chatTitle.Text = title ?? (emptyState.Visibility == Visibility.Visible ? "New chat" : "");
            chatTitle.ToolTip = title;
            chatTitle.FontWeight = title != null ? FontWeights.SemiBold : FontWeights.Normal;
            chatTitle.Opacity = title != null ? 1 : 0.65;
        }

        const string PickTemplate =
            "<ControlTemplate TargetType='ComboBox' xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'><Grid>" +
            "<ToggleButton Focusable='False' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>" +
            "<ToggleButton.Template><ControlTemplate TargetType='ToggleButton'>" +
            "<Border x:Name='b' CornerRadius='12' Background='#16808080' BorderThickness='1' BorderBrush='{Binding BorderBrush, RelativeSource={RelativeSource AncestorType=ComboBox}}'/>" +
            "<ControlTemplate.Triggers><Trigger Property='IsMouseOver' Value='True'><Setter TargetName='b' Property='Background' Value='#30808080'/></Trigger>" +
            "<Trigger Property='IsChecked' Value='True'><Setter TargetName='b' Property='Background' Value='#30808080'/></Trigger></ControlTemplate.Triggers></ControlTemplate></ToggleButton.Template></ToggleButton>" +
            "<ContentPresenter Content='{TemplateBinding Tag}' IsHitTestVisible='False' Margin='10,0,10,0' VerticalAlignment='Center'/>" +
            "<Popup x:Name='PART_Popup' AllowsTransparency='True' Focusable='False' Placement='Bottom' IsOpen='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>" +
            "<Border Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='4' Padding='2' Margin='0,2,0,0' MinWidth='{TemplateBinding ActualWidth}' MaxHeight='{TemplateBinding MaxDropDownHeight}'>" +
            "<ScrollViewer VerticalScrollBarVisibility='Auto'><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/></ScrollViewer></Border></Popup>" +
            "</Grid></ControlTemplate>";
    }
}
