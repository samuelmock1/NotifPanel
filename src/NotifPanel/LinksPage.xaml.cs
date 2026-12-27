using System.Windows;
using System.Windows.Controls;
using NotifPanel.Core;

namespace NotifPanel;

public partial class LinksPage : StackPanel
{
    private readonly AppHost _host;

    public LinksPage(AppHost host)
    {
        _host = host;
        InitializeComponent();
        Loaded += (_, _) => ShowLinks();
    }

    private void ShowLinks()
    {
        List.ItemsSource = _host.Settings.LinkedChats.ToList();
        Empty.Visibility = _host.Settings.LinkedChats.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void ForgetLogin(object sender, RoutedEventArgs e)
    {
        Forget.IsEnabled = false;
        Forget.Content = await _host.ForgetInstagramAsync() ? "Logged out" : "Couldn't log out. Try again in a minute";
        Forget.IsEnabled = true;
    }

    private void RemoveLink(object sender, RoutedEventArgs e)
    {
        _host.Settings.LinkedChats.Remove((LinkedChat)((FrameworkElement)sender).DataContext);
        _host.Apply();
        ShowLinks();
    }
}
