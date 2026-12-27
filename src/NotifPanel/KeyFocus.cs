using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace NotifPanel;

/// <summary>
/// Which button the Tab key is on. Windows also gives the keyboard to a button that is clicked, and leaves it there, so
/// a highlight for "has the keyboard" would stay after a click. This one only shows for the keyboard, and any click ends it.
/// </summary>
public static class KeyFocus
{
    public static readonly DependencyProperty ShownProperty = DependencyProperty.RegisterAttached("Shown", typeof(bool), typeof(KeyFocus), new PropertyMetadata(false));
    public static bool GetShown(DependencyObject on) => (bool)on.GetValue(ShownProperty);
    public static void SetShown(DependencyObject on, bool value) => on.SetValue(ShownProperty, value);

    /// <summary>The same for everything around that button.</summary>
    public static readonly DependencyProperty WithinProperty = DependencyProperty.RegisterAttached("Within", typeof(bool), typeof(KeyFocus), new PropertyMetadata(false));
    public static bool GetWithin(DependencyObject on) => (bool)on.GetValue(WithinProperty);
    public static void SetWithin(DependencyObject on, bool value) => on.SetValue(WithinProperty, value);

    private static readonly List<DependencyObject> Marked = [];

    /// <summary>Once, before the first window.</summary>
    public static void Watch()
    {
        EventManager.RegisterClassHandler(typeof(FrameworkElement), Keyboard.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((sender, e) =>
        {
            if (sender == e.OriginalSource) Show(InputManager.Current.MostRecentInputDevice is KeyboardDevice ? (FrameworkElement)sender : null);
        }), true);
        EventManager.RegisterClassHandler(typeof(FrameworkElement), Keyboard.LostKeyboardFocusEvent, new KeyboardFocusChangedEventHandler((sender, e) =>
        {
            if (sender == e.OriginalSource && GetShown((FrameworkElement)sender)) Show(null);
        }), true);
        EventManager.RegisterClassHandler(typeof(Window), Mouse.PreviewMouseDownEvent, new MouseButtonEventHandler((_, _) => Show(null)), true);
    }

    internal static void Show(FrameworkElement? on)
    {
        var before = Marked.ToList();
        Marked.Clear();
        foreach (var old in before) { old.ClearValue(ShownProperty); old.ClearValue(WithinProperty); }
        on?.SetValue(ShownProperty, true);
        for (DependencyObject? at = on; at != null; at = at is Visual ? VisualTreeHelper.GetParent(at) : LogicalTreeHelper.GetParent(at))
        {
            at.SetValue(WithinProperty, true);
            Marked.Add(at);
        }
        foreach (var box in before.Concat(Marked).OfType<ThemeBox>().Distinct()) box.Watch();
    }
}
