using System.Windows;
using System.Windows.Controls;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace DormLink.Client.Views.Pages;

internal static class HygieneAppearance
{
    internal static readonly Brush WorkspaceBackground = Brushes.White;
    internal static readonly Brush Surface = Color("#F8F9FD");
    internal static readonly Brush Line = Color("#E2E7F2");
    internal static readonly Brush Ink = Color("#20243A");
    internal static readonly Brush Muted = Color("#69728C");
    internal static readonly Brush Accent = Color("#5058CF");
    internal static readonly Brush Red = Color("#B42338");
    internal static readonly Brush Green = Color("#197047");

    private static readonly ControlTemplate ButtonTemplate = (ControlTemplate)XamlReader.Parse("""
        <ControlTemplate xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                         xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml" TargetType="Button">
          <Border x:Name="Shell" CornerRadius="8" Background="{TemplateBinding Background}"
                  BorderBrush="{TemplateBinding BorderBrush}" BorderThickness="{TemplateBinding BorderThickness}">
            <ContentPresenter Margin="{TemplateBinding Padding}" VerticalAlignment="Center" HorizontalAlignment="Center"
                              RecognizesAccessKey="True"/>
          </Border>
          <ControlTemplate.Triggers>
            <Trigger Property="IsMouseOver" Value="True"><Setter TargetName="Shell" Property="BorderBrush" Value="#858CE6"/></Trigger>
            <Trigger Property="IsKeyboardFocused" Value="True"><Setter TargetName="Shell" Property="BorderBrush" Value="#858CE6"/>
              <Setter TargetName="Shell" Property="BorderThickness" Value="2"/></Trigger>
            <Trigger Property="IsPressed" Value="True"><Setter TargetName="Shell" Property="Opacity" Value="0.72"/></Trigger>
            <Trigger Property="IsEnabled" Value="False"><Setter TargetName="Shell" Property="Opacity" Value="0.44"/></Trigger>
          </ControlTemplate.Triggers>
        </ControlTemplate>
        """);

    internal static Button Button(object content, bool primary = false, bool danger = false)
    {
        var button = new Button { Content = content, MinHeight = 34, Padding = new Thickness(12, 6, 12, 6),
            Background = primary ? Accent : danger ? Color("#FFF1F3") : Color("#EEF0FC"),
            Foreground = primary ? Brushes.White : danger ? Red : Accent, BorderBrush = primary ? Accent : Line,
            BorderThickness = new Thickness(1), FontWeight = FontWeights.SemiBold, Template = ButtonTemplate,
            Cursor = System.Windows.Input.Cursors.Hand };
        return button;
    }

    internal static Border Badge(string text, bool ok)
    {
        var tone = ok ? Green : Red;
        return new Border { Background = Color(ok ? "#EAF8F1" : "#FFF1F3"), BorderBrush = Color(ok ? "#A9DFC3" : "#F3B7C1"),
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(7),
            Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = text, Foreground = tone, FontWeight = FontWeights.SemiBold } };
    }

    internal static void Reveal(FrameworkElement element)
    {
        element.Visibility = Visibility.Visible;
        if (SystemParameters.ClientAreaAnimation)
            element.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(160))
            { EasingFunction = new QuadraticEase(), FillBehavior = FillBehavior.Stop });
    }

    private static Brush Color(string hex)
    {
        var brush = new SolidColorBrush((System.Windows.Media.Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        return brush;
    }
}
