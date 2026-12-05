using System;
using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using FurinaPlayer.Avalonia.ViewModels;
using FurinaPlayer.Core.Models;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.Views;

public static class CoverLoader
{
    public static readonly AttachedProperty<string?> PathProperty =
        AvaloniaProperty.RegisterAttached<Image, string?>("Path", typeof(CoverLoader));

    public static readonly AttachedProperty<int> DecodeWidthProperty =
        AvaloniaProperty.RegisterAttached<Image, int>("DecodeWidth", typeof(CoverLoader), 180);

    static CoverLoader()
    {
        PathProperty.Changed.AddClassHandler<Image>(OnPathChanged);
    }

    public static string? GetPath(Image element) => element.GetValue(PathProperty);
    public static void SetPath(Image element, string? value) => element.SetValue(PathProperty, value);

    public static int GetDecodeWidth(Image element) => element.GetValue(DecodeWidthProperty);
    public static void SetDecodeWidth(Image element, int value) => element.SetValue(DecodeWidthProperty, value);

    private static async void OnPathChanged(Image image, AvaloniaPropertyChangedEventArgs e)
    {
        string? path = e.NewValue as string;
        if (string.IsNullOrWhiteSpace(path))
        {
            image.Source = null;
            return;
        }

        int width = GetDecodeWidth(image);
        if (LibraryBrowseViewModel.TryGetCachedCoverBitmap(path, width, out Bitmap? cached))
        {
            image.Source = cached;
            return;
        }

        image.Source = null;
        Bitmap? loaded = await LibraryBrowseViewModel.GetOrLoadCoverBitmapAsync(path, width);
        if (!string.Equals(GetPath(image), path, StringComparison.Ordinal))
        {
            return;
        }

        if (Dispatcher.UIThread.CheckAccess())
        {
            image.Source = loaded;
        }
        else
        {
            Dispatcher.UIThread.Post(() =>
            {
                if (string.Equals(GetPath(image), path, StringComparison.Ordinal))
                {
                    image.Source = loaded;
                }
            });
        }
    }
}

public sealed class TrackFormatBadgeConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not Track track) return string.Empty;

        string fmt = track.Format.ToString().ToUpperInvariant();
        if (track.SampleRate > 0)
        {
            double khz = track.SampleRate / 1000.0;
            return $"{fmt} · {khz:0.#} kHz";
        }
        return fmt;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public sealed class AlbumTrackCountConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is int count)
        {
            return $"{count} {Loc.T("歌曲")}";
        }
        return string.Empty;
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
        => throw new NotSupportedException();
}

public partial class LibraryBrowsePageView : UserControl
{
    public LibraryBrowsePageView()
    {
        InitializeComponent();
    }

    private LibraryBrowseViewModel? Vm => DataContext as LibraryBrowseViewModel;

    private void OnSelectAlbumsClick(object? sender, RoutedEventArgs e)
    {
        Vm?.SetBrowseMode(LibraryBrowseMode.Albums);
    }

    private void OnSelectSongsClick(object? sender, RoutedEventArgs e)
    {
        Vm?.SetBrowseMode(LibraryBrowseMode.Songs);
    }

    private void OnSelectFavoritesClick(object? sender, RoutedEventArgs e)
    {
        Vm?.SetBrowseMode(LibraryBrowseMode.Favorites);
    }

    private void OnToggleSortDirectionClick(object? sender, RoutedEventArgs e)
    {
        Vm?.ToggleSortDirection();
    }

    private void OnPlayAllClick(object? sender, RoutedEventArgs e)
    {
        Vm?.PlayAllVisible();
    }

    private async void OnRefreshClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null)
        {
            await Vm.RefreshAsync();
        }
    }

    private void OnPlayAlbumClick(object? sender, RoutedEventArgs e)
    {
        e.Handled = true;
        if (sender is Button { Tag: Album album })
        {
            Vm?.PlayAlbum(album);
        }
    }

    private void OnAlbumCardTapped(object? sender, TappedEventArgs e)
    {
        if (e.Source is Visual v && v.FindAncestorOfType<Button>() != null)
        {
            return;
        }

        if (sender is Control { DataContext: Album album })
        {
            Vm?.PlayAlbum(album);
        }
    }

    private void OnPlayTrackClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Track track })
        {
            Vm?.PlayTrack(track);
        }
    }

    private async void OnToggleFavoriteClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Track track } && Vm != null)
        {
            await Vm.ToggleFavoriteAsync(track);
        }
    }

    private void OnTrackDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (Vm?.SelectedTrack != null)
        {
            Vm.PlayTrack(Vm.SelectedTrack);
        }
    }
}
