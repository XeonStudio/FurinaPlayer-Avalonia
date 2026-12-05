using Avalonia.Controls;
using Avalonia.Interactivity;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Avalonia.ViewModels;

namespace FurinaPlayer.Avalonia.Views;

public partial class SettingsPageView : UserControl
{
    public SettingsPageView()
    {
        InitializeComponent();
    }

    private SettingsViewModel? Vm => DataContext as SettingsViewModel;

    private void OnSelectLiquidGlassClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null)
        {
            Vm.SelectTheme(ThemeService.LiquidGlassMode);
        }
        else
        {
            ThemeService.ApplyTheme(ThemeService.LiquidGlassMode, App.SettingsService, persist: true);
        }
    }

    private void OnSelectWhiteAcrylicClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null)
        {
            Vm.SelectTheme(ThemeService.WhiteAcrylicMode);
        }
        else
        {
            ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, App.SettingsService, persist: true);
        }
    }

    private void OnRefreshDevicesClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null)
        {
            _ = Vm.RefreshAudioDevicesAsync();
        }
    }

    private void OnApplyAudioOutputClick(object? sender, RoutedEventArgs e)
    {
        Vm?.ApplyAudioOutput();
    }

    private async void OnStartCheckRepairClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null)
        {
            await Vm.StartCheckAndRepairAsync();
        }
    }

    private void OnCancelCheckRepairClick(object? sender, RoutedEventArgs e)
    {
        Vm?.CancelCheck();
    }
}
