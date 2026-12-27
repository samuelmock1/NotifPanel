using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace NotifPanel;

/// <summary>
/// Where a reply is typed, on a card in the panel or on a pop-up. Click it and type. Enter sends, Shift+Enter makes a
/// new line, Esc cancels.
/// </summary>
public partial class ReplyBox : UserControl
{
    /// <summary>For picture tests: never take the keyboard.</summary>
    public static bool Quiet { get; set; }

    /// <summary>Whether this reply is being typed. The box then takes the keyboard.</summary>
    public static readonly DependencyProperty ActiveProperty = DependencyProperty.Register(nameof(Active), typeof(bool), typeof(ReplyBox),
        new PropertyMetadata(false, (d, _) => ((ReplyBox)d).OpenIfActive()));
    public bool Active { get => (bool)GetValue(ActiveProperty); set => SetValue(ActiveProperty, value); }

    /// <summary>Clicked while not being typed in yet.</summary>
    public event Action<CardVm>? Clicked;
    public event Action<ReplyBox>? Opened;
    public event Action<CardVm>? Send;
    public event Action<CardVm>? Cancelled;

    public ReplyBox()
    {
        InitializeComponent();
        IsVisibleChanged += (_, _) => OpenIfActive();
    }

    private CardVm? Card => DataContext as CardVm;

    public void TakeKeyboard()
    {
        // Asked at the last moment, because the panel may be about to open.
        if (!Quiet) Dispatcher.BeginInvoke(() => { if (Window.GetWindow(this) is not PanelWindow { MayTakeKeyboard: false }) Input.Focus(); });
    }

    private void OpenIfActive()
    {
        if (!Active || !IsVisible) return;
        Opened?.Invoke(this);
        if (!Input.IsKeyboardFocused) TakeKeyboard();
    }

    private void Pressed(object sender, MouseButtonEventArgs e)
    {
        if (Card is { IsReplying: false } card) Clicked?.Invoke(card);
    }

    private void Typing(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (Card is { IsReplying: false } card) (card.ReplyNote, card.IsReplying) = ("", true);
    }

    /// <summary>Clicking elsewhere without having typed anything cancels.</summary>
    private async void Left(object sender, KeyboardFocusChangedEventArgs e)
    {
        await Task.Delay(300); // The keyboard can move away and back while a window comes to the front.
        if (Input.IsKeyboardFocused || Card is not { IsReplying: true } card || card.ReplyText.Trim().Length > 0) return;
        Cancel(card);
    }

    private void Cancel(CardVm card)
    {
        card.IsReplying = false;
        Cancelled?.Invoke(card);
    }

    private void SendClicked(object sender, RoutedEventArgs e) { if (Card is { } card) Send?.Invoke(card); }

    private void KeyPressed(object sender, KeyEventArgs e)
    {
        if (Card is not { } card) return;
        if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.None) Send?.Invoke(card);
        else if (e.Key == Key.Escape) Cancel(card);
        else return;
        e.Handled = true;
    }
}
