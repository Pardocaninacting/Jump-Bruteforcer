using System.Windows;
using System.Windows.Input;
using Jump_Bruteforcer.UI;

namespace Jump_Bruteforcer;

public partial class MainWindow
{
    private UIElement? returnFocus;

    private void GuideButton_Click(object sender, RoutedEventArgs e)
    {
        if (Guide.IsVisible) CloseGuide();
        else OpenGuide("start");
    }

    private void GuideLink_Click(object sender, RoutedEventArgs e) =>
        OpenGuide(GuidePanel.GetTopic((DependencyObject)sender));

    private void OpenGuide(string? id)
    {
        if (busy || selection != null || panStart != null) return;
        if (!Guide.IsKeyboardFocusWithin) returnFocus = Keyboard.FocusedElement as UIElement;
        MapColumn.Visibility = Visibility.Hidden;
        Guide.Visibility = Visibility.Visible;
        Probe.Visibility = Visibility.Collapsed;
        RefreshWorkspace();
        Guide.Open(id);
    }

    private void CloseGuide(bool restoreFocus = true)
    {
        if (Guide.Visibility != Visibility.Visible) return;
        bool restore = Guide.IsKeyboardFocusWithin || GuideButton.IsKeyboardFocused;
        Guide.Visibility = Visibility.Collapsed;
        MapColumn.Visibility = Visibility.Visible;
        RefreshWorkspace();
        if (restore && restoreFocus && returnFocus is { IsEnabled: true, IsVisible: true }) returnFocus.Focus();
        returnFocus = null;
    }

    private bool GuideShortcut(KeyEventArgs e)
    {
        if (busy || selection != null || panStart != null) return false;
        if (Guide.IsVisible && e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
        {
            Guide.Find();
            return true;
        }
        if (Keyboard.Modifiers != ModifierKeys.None) return false;
        if (Guide.IsVisible && e.Key == Key.Escape)
        {
            if (LanguagePicker.IsDropDownOpen || NudgeCost.IsDropDownOpen || Slots.IsDropDownOpen || AutoFloat.IsDropDownOpen ||
                AutoRefine.IsDropDownOpen || RoutePicker.IsDropDownOpen || ApplePicker.IsDropDownOpen) return false;
            CloseGuide();
            return true;
        }
        if (e.Key != Key.F1) return false;
        if (e.IsRepeat) return true;
        if (Guide.IsVisible && Guide.IsKeyboardFocusWithin) CloseGuide();
        else
        {
            var focused = e.OriginalSource is DependencyObject source && source != this
                ? source : Keyboard.FocusedElement as DependencyObject;
            var hovered = Mouse.DirectlyOver as DependencyObject;
            OpenGuide((focused == null ? null : GuidePanel.GetTopic(focused)) ??
                (hovered == null ? null : GuidePanel.GetTopic(hovered)) ?? "start");
        }
        return true;
    }
}
