using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using FurinaPlayer.Avalonia.ViewModels;

namespace FurinaPlayer.Avalonia.Views;

/// <summary>
/// Secondary VST3 plugin parameter & state dialog shown when a plugin does not expose
/// a native Win32 IPlugView editor window or native UI initialization fails.
/// </summary>
public sealed class Vst3FallbackEditorWindow : Window
{
    public string PluginPath { get; }

    public Vst3FallbackEditorWindow(
        EditorVst3Item item,
        string? nativeError,
        Action? onRetryNative = null)
    {
        PluginPath = item.FilePath;
        Title = $"{item.Name} — VST3 插件参数面板";
        Width = 450;
        Height = 390;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#EE131C2E"));
        Foreground = new SolidColorBrush(Color.Parse("#FFF1F5F9"));

        var mutedBrush = new SolidColorBrush(Color.Parse("#FF94A3B8"));
        var accentBrush = new SolidColorBrush(Color.Parse("#FF38BDF8"));
        var cardBg = new SolidColorBrush(Color.Parse("#551D2B44"));
        var cardBorder = new SolidColorBrush(Color.Parse("#33FFFFFF"));

        var enableSwitch = new ToggleSwitch
        {
            IsChecked = item.Enabled,
            OnContent = string.Empty,
            OffContent = string.Empty,
            MinWidth = 44,
            VerticalAlignment = VerticalAlignment.Center
        };

        var bypassBtn = new ToggleButton
        {
            IsChecked = item.Bypass,
            Content = "旁路",
            Height = 28,
            Padding = new Thickness(12, 2),
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center
        };

        enableSwitch.IsCheckedChanged += (_, _) =>
        {
            bool next = enableSwitch.IsChecked == true;
            if (item.Enabled != next)
            {
                item.Enabled = next;
                bypassBtn.IsChecked = item.Bypass;
            }
        };

        bypassBtn.IsCheckedChanged += (_, _) =>
        {
            bool next = bypassBtn.IsChecked == true;
            if (item.Bypass != next)
            {
                item.Bypass = next;
            }
        };

        var headerRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var titleStack = new StackPanel { Spacing = 2, Margin = new Thickness(0, 0, 12, 0) };
        titleStack.Children.Add(new TextBlock
        {
            Text = item.Name,
            FontSize = 15,
            FontWeight = FontWeight.Bold,
            Foreground = Foreground,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        titleStack.Children.Add(new TextBlock
        {
            Text = $"{item.Vendor}  ·  v{item.Version}",
            FontSize = 11,
            Foreground = mutedBrush,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        Grid.SetColumn(titleStack, 0);

        var switchRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };
        switchRow.Children.Add(enableSwitch);
        switchRow.Children.Add(bypassBtn);
        Grid.SetColumn(switchRow, 1);

        headerRow.Children.Add(titleStack);
        headerRow.Children.Add(switchRow);

        string hintText = string.IsNullOrWhiteSpace(nativeError)
            ? "当前插件未提供原生 Win32 IPlugView 编辑器，以下参数控制将直接作用于实时试听与渲染管线。"
            : $"原生 VST3 编辑器未能打开（{nativeError}）。可使用以下内置效果参数控制，或点击下方重试原生界面。";

        var hintBanner = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#22F59E0B")),
            BorderBrush = new SolidColorBrush(Color.Parse("#66F59E0B")),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 8),
            Child = new TextBlock
            {
                Text = hintText,
                FontSize = 11,
                Foreground = new SolidColorBrush(Color.Parse("#FFFDE68A")),
                TextWrapping = TextWrapping.Wrap
            }
        };

        var driveValueText = new TextBlock { Text = item.DriveText, FontSize = 11.5, Foreground = accentBrush };
        var driveSlider = new Slider { Minimum = 0.0, Maximum = 1.0, Value = item.Drive, TickFrequency = 0.01 };
        driveSlider.PropertyChanged += (_, args) =>
        {
            if (args.Property == RangeBase.ValueProperty)
            {
                item.Drive = driveSlider.Value;
                driveValueText.Text = item.DriveText;
            }
        };

        var toneValueText = new TextBlock { Text = item.ToneText, FontSize = 11.5, Foreground = accentBrush };
        var toneSlider = new Slider { Minimum = -1.0, Maximum = 1.0, Value = item.Tone, TickFrequency = 0.01 };
        toneSlider.PropertyChanged += (_, args) =>
        {
            if (args.Property == RangeBase.ValueProperty)
            {
                item.Tone = toneSlider.Value;
                toneValueText.Text = item.ToneText;
            }
        };

        var mixValueText = new TextBlock { Text = item.MixText, FontSize = 11.5, Foreground = accentBrush };
        var mixSlider = new Slider { Minimum = 0.0, Maximum = 1.0, Value = item.Mix, TickFrequency = 0.01 };
        mixSlider.PropertyChanged += (_, args) =>
        {
            if (args.Property == RangeBase.ValueProperty)
            {
                item.Mix = mixSlider.Value;
                mixValueText.Text = item.MixText;
            }
        };

        var paramsCard = new Border
        {
            Background = cardBg,
            BorderBrush = cardBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(12, 10),
            Child = new StackPanel
            {
                Spacing = 8,
                Children =
                {
                    BuildSliderRow("驱动激励 (Drive)", driveValueText, driveSlider, mutedBrush),
                    BuildSliderRow("音色倾向 (Tone)", toneValueText, toneSlider, mutedBrush),
                    BuildSliderRow("干湿比 (Mix)", mixValueText, mixSlider, mutedBrush)
                }
            }
        };

        var footerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        var pathText = new TextBlock
        {
            Text = item.FilePath,
            FontSize = 10,
            Foreground = mutedBrush,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            Margin = new Thickness(0, 0, 10, 0)
        };
        Grid.SetColumn(pathText, 0);
        footerGrid.Children.Add(pathText);

        if (onRetryNative != null)
        {
            var retryBtn = new Button
            {
                Content = "重试原生界面",
                Padding = new Thickness(10, 5),
                Margin = new Thickness(0, 0, 8, 0),
                FontSize = 11.5
            };
            retryBtn.Click += (_, _) =>
            {
                Close();
                onRetryNative();
            };
            Grid.SetColumn(retryBtn, 1);
            footerGrid.Children.Add(retryBtn);
        }

        var closeBtn = new Button
        {
            Content = "关闭",
            Padding = new Thickness(14, 5),
            FontSize = 11.5
        };
        closeBtn.Click += (_, _) => Close();
        Grid.SetColumn(closeBtn, 2);
        footerGrid.Children.Add(closeBtn);

        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children =
            {
                headerRow,
                hintBanner,
                paramsCard,
                footerGrid
            }
        };
    }

    private static StackPanel BuildSliderRow(string label, TextBlock readout, Slider slider, IBrush labelBrush)
    {
        var labelRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var lbl = new TextBlock { Text = label, FontSize = 11.5, Foreground = labelBrush };
        Grid.SetColumn(lbl, 0);
        Grid.SetColumn(readout, 1);
        labelRow.Children.Add(lbl);
        labelRow.Children.Add(readout);

        return new StackPanel
        {
            Spacing = 2,
            Children = { labelRow, slider }
        };
    }
}
