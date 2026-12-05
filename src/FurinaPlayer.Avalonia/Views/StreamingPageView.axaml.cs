using System;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using FurinaPlayer.Avalonia.ViewModels;

namespace FurinaPlayer.Avalonia.Views;

public sealed class StreamingDurationConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is TimeSpan ts && ts > TimeSpan.Zero)
        {
            return ts.TotalHours >= 1.0
                ? ts.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
                : ts.ToString(@"m\:ss", CultureInfo.InvariantCulture);
        }
        return "--:--";
    }

    public object? ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public partial class StreamingPageView : UserControl
{
    public StreamingPageView()
    {
        InitializeComponent();
    }

    private StreamingViewModel? Vm => DataContext as StreamingViewModel;

    private void OnPlatformItemClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: StreamingPlatformItem item })
        {
            Vm?.SelectPlatform(item.Name);
        }
    }

    private void OnOpenAccountAuthClick(object? sender, RoutedEventArgs e)
    {
        Vm?.OpenAccountAuthView();
    }

    private void OnOpenPluginDirectUrlClick(object? sender, RoutedEventArgs e)
    {
        Vm?.OpenPluginDirectUrlView();
    }

    private void OnCloseSecondaryClick(object? sender, RoutedEventArgs e)
    {
        Vm?.CloseSecondaryView();
    }

    private async void OnRecentSearchClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string query } && Vm != null)
        {
            await Vm.SearchFromRecentAsync(query);
        }
    }

    private void OnClearRecentClick(object? sender, RoutedEventArgs e)
    {
        Vm?.ClearRecentSearches();
    }

    private void OnSelectTypeSongClick(object? sender, RoutedEventArgs e) => Vm?.SelectSearchType(1);
    private void OnSelectTypeAlbumClick(object? sender, RoutedEventArgs e) => Vm?.SelectSearchType(10);
    private void OnSelectTypeArtistClick(object? sender, RoutedEventArgs e) => Vm?.SelectSearchType(100);
    private void OnSelectTypePlaylistClick(object? sender, RoutedEventArgs e) => Vm?.SelectSearchType(1000);

    private async void OnSearchClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.SearchAsync();
    }

    private async void OnSearchBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && Vm != null)
        {
            await Vm.SearchAsync();
        }
    }

    private void OnDirectUrlKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            Vm?.PlayDirectUrl();
        }
    }

    private void OnPlayDirectUrlClick(object? sender, RoutedEventArgs e)
    {
        Vm?.PlayDirectUrl();
    }

    private async void OnLoadUserPlaylistsClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.LoadUserPlaylistsAsync();
    }

    private async void OnPlayResultClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: StreamingResultRowItem row } && Vm != null)
        {
            await Vm.PlayTrackItemAsync(row.Model);
        }
    }

    private void OnEnqueueResultClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: StreamingResultRowItem row })
        {
            Vm?.EnqueueTrackItem(row.Model);
        }
    }

    private async void OnOpenDetailClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: StreamingResultRowItem row } && Vm != null)
        {
            await Vm.OpenCollectionDetailAsync(row.Model);
        }
    }

    private async void OnPlayAllDetailClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.PlayAllDetailTracksAsync();
    }

    private async void OnResultDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (Vm?.SelectedResultRow != null)
        {
            await Vm.PlayTrackItemAsync(Vm.SelectedResultRow.Model);
        }
    }

    private async void OnVerifyCookieClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.LoginWithCookieAsync();
    }

    private async void OnRefreshAccountClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.RefreshAccountStatusAsync();
    }

    private void OnLogoutClick(object? sender, RoutedEventArgs e)
    {
        Vm?.Logout();
    }
}
