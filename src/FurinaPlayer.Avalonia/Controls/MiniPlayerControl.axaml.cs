using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using FurinaPlayer.Avalonia.ViewModels;

namespace FurinaPlayer.Avalonia.Controls;

public partial class MiniPlayerControl : UserControl
{
    private bool _isSeeking;

    public MiniPlayerControl()
    {
        InitializeComponent();
    }

    private MiniPlayerViewModel? Vm => DataContext as MiniPlayerViewModel;

    private void OnTrackInfoPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            Vm?.OpenNowPlaying();
        }
    }

    private void OnPlayPauseClick(object? sender, RoutedEventArgs e)
    {
        Vm?.TogglePlayPause();
    }

    private void OnPreviousClick(object? sender, RoutedEventArgs e)
    {
        Vm?.Previous();
    }

    private void OnNextClick(object? sender, RoutedEventArgs e)
    {
        Vm?.Next();
    }

    private void OnToggleModeClick(object? sender, RoutedEventArgs e)
    {
        Vm?.ToggleMode();
    }

    private void OnMuteClick(object? sender, RoutedEventArgs e)
    {
        Vm?.ToggleMute();
    }

    private void OnSliderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _isSeeking = true;
        Vm?.StartSeek();
    }

    private void OnSliderPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        FinishSeek();
    }

    private void OnSliderPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        FinishSeek();
    }

    private void FinishSeek()
    {
        if (!_isSeeking) return;
        _isSeeking = false;

        if (SeekSlider != null)
        {
            Vm?.EndSeek(SeekSlider.Value);
        }
    }
}
