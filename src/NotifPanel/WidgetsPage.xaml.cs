using System.Net.Http;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using NotifPanel.Core;

namespace NotifPanel;

/// <summary>Settings for the small extras at the top of the panel.</summary>
public partial class WidgetsPage : StackPanel
{
    private readonly AppHost _host;

    public WidgetsPage(AppHost host)
    {
        _host = host;
        InitializeComponent();
        (Music.IsChecked, Show.IsChecked, Calendar.IsChecked) = (host.Settings.Music, host.Settings.Weather, host.Settings.Calendar);
        (Copied.IsChecked, Health.IsChecked) = (host.Settings.Clipboard, host.Settings.PcHealth);
        ShowState();
    }

    private void ShowState()
    {
        CalendarAdd.IsEnabled = _host.Settings.Calendar;
        Calendars.ItemsSource = _host.Calendar.Links.ToList();
        Search.IsEnabled = Places.IsEnabled = _host.Settings.Weather;
        Status.Text = !_host.Settings.Weather ? "" : _host.Settings.WeatherPlace is { } p ? $"Showing: {p.Name}" : "Type your town and press Find.";
    }

    private void Changed(object sender, RoutedEventArgs e)
    {
        (_host.Settings.Music, _host.Settings.Weather, _host.Settings.Calendar) = (Music.IsChecked == true, Show.IsChecked == true, Calendar.IsChecked == true);
        (_host.Settings.Clipboard, _host.Settings.PcHealth) = (Copied.IsChecked == true, Health.IsChecked == true);
        _host.Apply();
        ShowState();
    }

    private async void AddCalendar(object sender, RoutedEventArgs e)
    {
        if (!_host.Settings.Calendar || CalendarUrl.Password.Trim().Length == 0) return;
        CalendarStatus.Text = "Checking…";
        CalendarAdd.IsEnabled = false;
        var problem = await _host.Calendar.AddAsync(CalendarUrl.Password);
        CalendarStatus.Text = problem ?? "Added.";
        if (problem == null) CalendarUrl.Clear();
        ShowState();
    }

    private void RemoveCalendar(object sender, RoutedEventArgs e)
    {
        _host.Calendar.Remove((CalendarLink)((FrameworkElement)sender).DataContext);
        CalendarStatus.Text = "";
        ShowState();
    }

    private void TownKey(object sender, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; FindTown(sender, e); } }

    private async void FindTown(object sender, RoutedEventArgs e)
    {
        if (!_host.Settings.Weather || Town.Text.Trim().Length < 2) return;
        Status.Text = "Looking…";
        Places.Visibility = Visibility.Collapsed;
        try
        {
            var found = await WeatherWidget.FindAsync(Town.Text);
            Places.ItemsSource = found;
            Places.Visibility = found.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Status.Text = found.Count > 0 ? "Click the right one." : "Nothing found. Check the spelling, or try a bigger town nearby.";
        }
        catch (Exception error) when (error is HttpRequestException or TaskCanceledException or JsonException)
        {
            Status.Text = "The weather service couldn't be reached. Check your internet connection.";
        }
    }

    private void PlaceChosen(object sender, SelectionChangedEventArgs e)
    {
        if (Places.SelectedItem is not Place place) return;
        _host.Settings.WeatherPlace = place;
        _host.Apply();
        Places.Visibility = Visibility.Collapsed;
        ShowState();
    }
}
