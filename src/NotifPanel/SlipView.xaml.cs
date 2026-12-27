using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace NotifPanel;

/// <summary>An urgent message on a slip of paper. It does the same as a card; the reply is typed below the row of slips.</summary>
public partial class SlipView : UserControl
{
    public event Action<CardVm>? Open;
    public event Action<CardVm>? Close;
    public event Action<CardVm, UIElement>? More;
    public event Action<CardVm>? Pin;
    public event Action<CardVm>? Reply;
    private bool _pressed;

    public SlipView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) =>
        {
            if (DataContext is not CardVm card) return;
            ReplyButton.Visibility = card.CanReply ? Visibility.Visible : Visibility.Collapsed;
            Paper.Cursor = PcApps.Find(card.Notice) != null || card.CanReply ? Cursors.Hand : null;
        };
        Paper.MouseLeftButtonDown += (_, _) => _pressed = true; // Its buttons keep their own clicks.
        Paper.MouseLeave += (_, _) => _pressed = false;
        Paper.MouseLeftButtonUp += (_, _) => { if (_pressed) Open?.Invoke(Card); _pressed = false; };
    }

    private CardVm Card => (CardVm)DataContext;
    private void ReplyClicked(object sender, RoutedEventArgs e) => Reply?.Invoke(Card);
    private void PinClicked(object sender, RoutedEventArgs e) => Pin?.Invoke(Card);
    private void MoreClicked(object sender, RoutedEventArgs e) => More?.Invoke(Card, MoreButton);
    private void CloseClicked(object sender, RoutedEventArgs e) => Close?.Invoke(Card);
}
