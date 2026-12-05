using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using FurinaPlayer.Audio.Dsp;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Avalonia.ViewModels;
using IOPath = System.IO.Path;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// FIR / Room &amp; Speaker Correction workbench (1:1 port of WinUI 3 DspPage.RoomCorrection),
/// featuring hero status &amp; signal-path card, secondary active-IR control deck (trim, quick pills,
/// safe enable, clipping risk banner), 3 quick workflow navigation cards, collapsible 4-step REW guide,
/// and dual Light (White Acrylic) / Dark (Liquid Glass) theming.
/// </summary>
public sealed class RoomCorrectionWorkbenchControl : UserControl
{
    private DspViewModel? _vm;
    private bool _suppressUiEvents;
    private bool _isGuideExpanded = true;

    public event Action? ImportIrRequested;

    // Theme-tracked collections
    private readonly List<Border> _cardBorders = new();
    private readonly List<Border> _nodeBorders = new();
    private readonly List<Border> _dividerLines = new();
    private readonly List<TextBlock> _primaryTexts = new();
    private readonly List<TextBlock> _secondaryTexts = new();
    private readonly List<TextBlock> _mutedTexts = new();
    private readonly List<TextBlock> _arrowTexts = new();
    private readonly List<PathIcon> _nodeIcons = new();

    // Header
    private Border _headerIconTile = null!;
    private PathIcon _headerIcon = null!;

    // Hero badge & status
    private Border _proBadge = null!;
    private TextBlock _proBadgeText = null!;
    private Ellipse _statusDot = null!;
    private TextBlock _statusLabel = null!;

    // Hero action buttons
    private Button _btnImportPrimary = null!;
    private Button _btnSafeEnable = null!;
    private Button _btnEnableDirect = null!;
    private Button _btnDisableFir = null!;
    private Button _btnReimportTop = null!;

    // Signal path
    private TextBlock _hostStatusLabel = null!;
    private TextBlock _nodeInputVal = null!;
    private TextBlock _nodeDspVal = null!;
    private Border _nodeConvCard = null!;
    private PathIcon _nodeConvIcon = null!;
    private TextBlock _nodeConvTitle = null!;
    private TextBlock _nodeConvVal = null!;
    private TextBlock _nodeOutputVal = null!;

    // Secondary State: Active IR Control Deck
    private StackPanel _activeIrDeck = null!;
    private TextBlock _irNameText = null!;
    private TextBlock _irSpecsText = null!;
    private Button _btnReimportDeck = null!;
    private Button _btnClearDeck = null!;
    private TextBlock _trimValueText = null!;
    private Slider _trimSlider = null!;
    private Button _btnTrimM6 = null!;
    private Button _btnTrimM3 = null!;
    private Button _btnTrim0 = null!;
    private Border _clippingBanner = null!;
    private TextBlock _clippingBannerText = null!;

    // Quick workflow cards
    private readonly List<Button> _quickCards = new();
    private readonly List<PathIcon> _quickCardArrows = new();

    // Collapsible REW Guide
    private Button _guideHeaderBtn = null!;
    private PathIcon _guideChevronIcon = null!;
    private StackPanel _guideBodyPanel = null!;
    private readonly List<Border> _stepNumberBadges = new();
    private readonly List<TextBlock> _stepNumberTexts = new();
    private Border _exportMenuCodeBox = null!;
    private TextBlock _exportMenuCodeText = null!;
    private TextBlock _guideFooterHint = null!;

    public RoomCorrectionWorkbenchControl()
    {
        BuildUi();
        ApplyThemePalette();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThemeService.ThemeChanged += OnThemeChanged;
        ApplyThemePalette();
        RefreshVisuals();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnDetachedFromVisualTree(e);
        ThemeService.ThemeChanged -= OnThemeChanged;
    }

    private void OnThemeChanged(string _)
    {
        ApplyThemePalette();
        RefreshVisuals();
    }

    public void BindViewModel(DspViewModel? vm)
    {
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm.ConvolutionStateSynced -= OnConvolutionStateSynced;
        }

        _vm = vm;
        if (_vm != null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            _vm.ConvolutionStateSynced += OnConvolutionStateSynced;
        }

        RefreshVisuals();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DspViewModel.ConvolutionEnabled)
            or nameof(DspViewModel.ConvolutionFilePath)
            or nameof(DspViewModel.ConvolutionTrimDb)
            or nameof(DspViewModel.ConvolutionInfoText)
            or nameof(DspViewModel.ConvolutionClippingRisk)
            or nameof(DspViewModel.HasLoadedConvolutionIr))
        {
            RefreshVisuals();
        }
    }

    private void OnConvolutionStateSynced()
    {
        RefreshVisuals();
    }

    public void RefreshVisuals()
    {
        if (_vm == null) return;

        bool isLight = ThemeService.IsLightTheme;
        bool hasIr = _vm.HasLoadedConvolutionIr;
        bool isEnabled = hasIr && _vm.ConvolutionEnabled;
        bool isHostActive = _vm.IsAudioHostActive;
        FurinaPlayerConvolutionProcessor? conv = _vm.LiveConvolution;

        // 1. Status dot & label + hero action buttons
        if (!hasIr)
        {
            _statusDot.Fill = Brush.Parse("#10B981");
            _statusLabel.Text = "准备音频校正";
            _btnImportPrimary.IsVisible = true;
            _btnSafeEnable.IsVisible = false;
            _btnEnableDirect.IsVisible = false;
            _btnDisableFir.IsVisible = false;
            _btnReimportTop.IsVisible = false;
        }
        else if (!isEnabled)
        {
            _statusDot.Fill = Brush.Parse("#F59E0B");
            _statusLabel.Text = "滤波器已准备";
            _btnImportPrimary.IsVisible = false;
            _btnSafeEnable.IsVisible = true;
            _btnEnableDirect.IsVisible = true;
            _btnDisableFir.IsVisible = false;
            _btnReimportTop.IsVisible = true;
        }
        else
        {
            _statusDot.Fill = Brush.Parse(isLight ? "#4F46E5" : "#818CF8");
            _statusLabel.Text = "校正正在应用";
            _btnImportPrimary.IsVisible = false;
            _btnSafeEnable.IsVisible = false;
            _btnEnableDirect.IsVisible = false;
            _btnDisableFir.IsVisible = true;
            _btnReimportTop.IsVisible = true;
        }

        // 2. Signal path telemetry
        _hostStatusLabel.Text = isHostActive ? "来自音频宿主" : "等待宿主确认";
        _nodeInputVal.Text = isHostActive ? "2 ch" : "—";
        _nodeDspVal.Text = isHostActive ? "64-bit" : "—";
        _nodeOutputVal.Text = isHostActive ? "2 ch" : "—";

        if (!isHostActive && !hasIr)
        {
            _nodeConvVal.Text = "—";
        }
        else if (isEnabled)
        {
            int ch = conv != null && conv.FilterChannels > 0 ? conv.FilterChannels : 2;
            _nodeConvVal.Text = $"{ch} ch → {ch} ch";
        }
        else
        {
            _nodeConvVal.Text = hasIr ? "已旁路" : "—";
        }

        // Highlight Convolution slot when enabled
        Color accent = Color.Parse(isLight ? "#4F46E5" : "#818CF8");
        if (isEnabled)
        {
            _nodeConvCard.Background = new SolidColorBrush(Color.FromArgb(isLight ? (byte)0x18 : (byte)0x26, accent.R, accent.G, accent.B));
            _nodeConvCard.BorderBrush = new SolidColorBrush(Color.FromArgb(isLight ? (byte)0x88 : (byte)0xA0, accent.R, accent.G, accent.B));
            _nodeConvIcon.Foreground = new SolidColorBrush(accent);
            _nodeConvTitle.Foreground = new SolidColorBrush(accent);
            _nodeConvVal.Foreground = new SolidColorBrush(accent);
        }
        else
        {
            _nodeConvCard.Background = new SolidColorBrush(Color.Parse(isLight ? "#F8FAFC" : "#12FFFFFF"));
            _nodeConvCard.BorderBrush = new SolidColorBrush(Color.Parse(isLight ? "#E2E8F0" : "#22FFFFFF"));
            _nodeConvIcon.Foreground = new SolidColorBrush(Color.Parse(isLight ? "#64748B" : "#94A3B8"));
            _nodeConvTitle.Foreground = new SolidColorBrush(Color.Parse(isLight ? "#64748B" : "#94A3B8"));
            _nodeConvVal.Foreground = new SolidColorBrush(Color.Parse(isLight ? "#0F172A" : "#F8FAFC"));
        }

        // 3. Secondary State: Active IR Control Deck
        _activeIrDeck.IsVisible = hasIr;
        if (hasIr)
        {
            string fileName = !string.IsNullOrWhiteSpace(conv?.IrName)
                ? conv.IrName
                : (!string.IsNullOrWhiteSpace(_vm.ConvolutionFilePath)
                    ? IOPath.GetFileName(_vm.ConvolutionFilePath)
                    : "已加载滤波器");
            _irNameText.Text = fileName;

            if (conv != null && conv.TapCount > 0)
            {
                int sr = conv.FilterSampleRate > 0 ? conv.FilterSampleRate : _vm.EngineSampleRate;
                double ms = sr > 0 ? conv.TapCount * 1000.0 / sr : 0.0;
                _irSpecsText.Text = $"{sr / 1000.0:0.#} kHz · {conv.ChannelMode} · {conv.TapCount:N0} Taps · {ms:0.1} ms";
            }
            else
            {
                _irSpecsText.Text = _vm.ConvolutionInfoText;
            }

            _suppressUiEvents = true;
            try
            {
                double trim = Math.Clamp(_vm.ConvolutionTrimDb, -24.0, 6.0);
                _trimSlider.Value = trim;
                _trimValueText.Text = $"{_vm.ConvolutionTrimDb:+0.0;-0.0;0.0} dB";
            }
            finally
            {
                _suppressUiEvents = false;
            }

            UpdateQuickTrimPillStyle(_btnTrimM6, Math.Abs(_vm.ConvolutionTrimDb - (-6.0)) < 0.05, isLight);
            UpdateQuickTrimPillStyle(_btnTrimM3, Math.Abs(_vm.ConvolutionTrimDb - (-3.0)) < 0.05, isLight);
            UpdateQuickTrimPillStyle(_btnTrim0, Math.Abs(_vm.ConvolutionTrimDb - 0.0) < 0.05, isLight);

            _clippingBanner.IsVisible = _vm.ConvolutionClippingRisk;
        }
        else
        {
            _clippingBanner.IsVisible = false;
        }

        // 4. REW Guide Footer Hint
        if (!hasIr)
        {
            _guideFooterHint.Text = "已有校正滤波器？使用上方“导入 IR”。";
        }
        else if (!isEnabled)
        {
            _guideFooterHint.Text = "滤波器已载入。确认输出仍是测量时的音箱与摆位，再启用。";
        }
        else
        {
            _guideFooterHint.Text = "已启用校正。实际改善需要试听与复测确认；更换音箱、摆位或听音位置后应重新测量。";
        }
    }

    private static void UpdateQuickTrimPillStyle(Button btn, bool active, bool isLight)
    {
        if (active)
        {
            btn.Background = new SolidColorBrush(Color.Parse(isLight ? "#1F4F46E5" : "#336366F1"));
            btn.BorderBrush = new SolidColorBrush(Color.Parse(isLight ? "#4F46E5" : "#818CF8"));
            btn.Foreground = new SolidColorBrush(Color.Parse(isLight ? "#4338CA" : "#C7D2FE"));
        }
        else
        {
            btn.Background = new SolidColorBrush(Color.Parse(isLight ? "#FFFFFF" : "#14FFFFFF"));
            btn.BorderBrush = new SolidColorBrush(Color.Parse(isLight ? "#CBD5E1" : "#26FFFFFF"));
            btn.Foreground = new SolidColorBrush(Color.Parse(isLight ? "#334155" : "#CBD5E1"));
        }
    }

    private void BuildUi()
    {
        var root = new StackPanel
        {
            Spacing = 14,
            Margin = new Thickness(4, 2, 4, 12)
        };

        // ── Row 0: Header ──
        var headerRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center
        };

        _headerIconTile = new Border
        {
            Width = 32,
            Height = 32,
            CornerRadius = new CornerRadius(9),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center
        };
        _headerIcon = new PathIcon
        {
            Width = 16,
            Height = 16,
            Data = Geometry.Parse("M12,2A10,10 0 1,0 22,12A10,10 0 0,0 12,2M12,4A8,8 0 0,1 19.93,11H16.9A13.8,13.8 0 0,0 15.17,4.66A8.07,8.07 0 0,1 12,4M12,4.28C13.38,5.88 14.37,8.28 14.84,11H9.16C9.63,8.28 10.62,5.88 12,4.28M4.07,13H7.1A13.8,13.8 0 0,0 8.83,19.34A8,8 0 0,1 4.07,13M7.1,11H4.07A8,8 0 0,1 8.83,4.66A13.8,13.8 0 0,0 7.1,11M12,19.72C10.62,18.12 9.63,15.72 9.16,13H14.84C14.37,15.72 13.38,18.12 12,19.72M15.17,19.34A13.8,13.8 0 0,0 16.9,13H19.93A8,8 0 0,1 15.17,19.34Z"),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _headerIconTile.Child = _headerIcon;
        headerRow.Children.Add(_headerIconTile);

        var headerTitle = new TextBlock
        {
            Text = "FIR / 房间校正",
            FontSize = 18,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(headerTitle);
        headerRow.Children.Add(headerTitle);
        root.Children.Add(headerRow);

        // ── Row 1: Hero Main Card ──
        var heroCard = new Border
        {
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(24, 20, 24, 22)
        };
        _cardBorders.Add(heroCard);

        var heroStack = new StackPanel { Spacing = 0 };

        // Top bar: Left intro + Right status & actions
        var topGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };

        var introStack = new StackPanel { Spacing = 0 };
        var eyebrowRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };
        var eyebrowTb = new TextBlock
        {
            Text = "空间处理 / IR",
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center
        };
        _mutedTexts.Add(eyebrowTb);
        eyebrowRow.Children.Add(eyebrowTb);

        _proBadge = new Border
        {
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(7, 2),
            VerticalAlignment = VerticalAlignment.Center
        };
        _proBadgeText = new TextBlock
        {
            Text = "FurinaPlayer Pro",
            FontSize = 11,
            FontWeight = FontWeight.SemiBold
        };
        _proBadge.Child = _proBadgeText;
        eyebrowRow.Children.Add(_proBadge);
        introStack.Children.Add(eyebrowRow);

        var heroTitle = new TextBlock
        {
            Text = "房间与音箱校正",
            FontSize = 24,
            FontWeight = FontWeight.Bold,
            Margin = new Thickness(0, 6, 0, 4)
        };
        _primaryTexts.Add(heroTitle);
        introStack.Children.Add(heroTitle);

        var heroSub = new TextBlock
        {
            Text = "导入 REW 或其他测量软件生成的校正滤波器。",
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap
        };
        _secondaryTexts.Add(heroSub);
        introStack.Children.Add(heroSub);

        Grid.SetColumn(introStack, 0);
        topGrid.Children.Add(introStack);

        // Right Status + Action Buttons
        var rightActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center
        };

        var statusWrap = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 4, 0)
        };
        _statusDot = new Ellipse
        {
            Width = 7,
            Height = 7,
            VerticalAlignment = VerticalAlignment.Center,
            Fill = Brush.Parse("#10B981")
        };
        statusWrap.Children.Add(_statusDot);

        _statusLabel = new TextBlock
        {
            Text = "准备音频校正",
            FontSize = 12.5,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(_statusLabel);
        statusWrap.Children.Add(_statusLabel);
        rightActions.Children.Add(statusWrap);

        _btnImportPrimary = CreatePrimaryAccentButton("导入 IR", "M5,20H19V18H5M19,9H15V3H9V9H5L12,16L19,9Z");
        _btnImportPrimary.Click += (_, _) => ImportIrRequested?.Invoke();
        rightActions.Children.Add(_btnImportPrimary);

        _btnSafeEnable = CreatePrimaryAccentButton("安全启用 FIR", "M21,7L9,19L3.5,13.5L4.91,12.09L9,16.17L19.59,5.59L21,7Z");
        _btnSafeEnable.IsVisible = false;
        _btnSafeEnable.Click += (_, _) => _vm?.SafeEnableConvolution();
        rightActions.Children.Add(_btnSafeEnable);

        _btnEnableDirect = CreateSecondaryButton("启用 FIR");
        _btnEnableDirect.IsVisible = false;
        _btnEnableDirect.Click += (_, _) =>
        {
            if (_vm != null) _vm.ConvolutionEnabled = true;
        };
        rightActions.Children.Add(_btnEnableDirect);

        _btnDisableFir = CreateDangerButton("停用 FIR");
        _btnDisableFir.IsVisible = false;
        _btnDisableFir.Click += (_, _) =>
        {
            if (_vm != null) _vm.ConvolutionEnabled = false;
        };
        rightActions.Children.Add(_btnDisableFir);

        _btnReimportTop = CreateSecondaryButton("导入 IR");
        _btnReimportTop.IsVisible = false;
        _btnReimportTop.Click += (_, _) => ImportIrRequested?.Invoke();
        rightActions.Children.Add(_btnReimportTop);

        Grid.SetColumn(rightActions, 1);
        topGrid.Children.Add(rightActions);
        heroStack.Children.Add(topGrid);

        // Divider 1
        var div1 = CreateDivider(new Thickness(0, 18, 0, 14));
        heroStack.Children.Add(div1);

        // Signal Path Header
        var sigHeader = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };
        var sigTitle = new TextBlock
        {
            Text = "实际信号路径",
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _secondaryTexts.Add(sigTitle);
        Grid.SetColumn(sigTitle, 0);
        sigHeader.Children.Add(sigTitle);

        _hostStatusLabel = new TextBlock
        {
            Text = "等待宿主确认",
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center
        };
        _mutedTexts.Add(_hostStatusLabel);
        Grid.SetColumn(_hostStatusLabel, 1);
        sigHeader.Children.Add(_hostStatusLabel);
        heroStack.Children.Add(sigHeader);

        // Signal Path 4 Nodes
        var pathGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto,*,Auto,*,Auto,*"),
            Margin = new Thickness(0, 10, 0, 12)
        };

        var n1 = CreateSignalNode("音频输入", "M12,14A3,3 0 0,0 15,11V5A3,3 0 0,0 12,2A3,3 0 0,0 9,5V11A3,3 0 0,0 12,14M19,11C19,14.53 16.39,17.44 13,17.93V21H11V17.93C7.61,17.44 5,14.53 5,11H7A5,5 0 0,0 12,16A5,5 0 0,0 17,11H19Z", out _nodeInputVal);
        Grid.SetColumn(n1, 0);
        pathGrid.Children.Add(n1);

        var a1 = CreateArrow();
        Grid.SetColumn(a1, 1);
        pathGrid.Children.Add(a1);

        var n2 = CreateSignalNode("内置 DSP", "M6,4H18V20H6V4M8,6V18H16V6H8M10,8H14V10H10V8M10,12H14V14H10V12Z", out _nodeDspVal);
        Grid.SetColumn(n2, 2);
        pathGrid.Children.Add(n2);

        var a2 = CreateArrow();
        Grid.SetColumn(a2, 3);
        pathGrid.Children.Add(a2);

        _nodeConvCard = CreateSignalNode("卷积插槽", "M3,17V19H9V17H3M3,5V7H13V5H3M13,21V19H21V17H13V15H11V21H13M7,9V11H3V13H7V15H9V9H7M21,13V11H11V13H21M15,9H17V7H21V5H17V3H15V9Z", out _nodeConvVal, out _nodeConvIcon, out _nodeConvTitle, trackInStandardLists: false);
        Grid.SetColumn(_nodeConvCard, 4);
        pathGrid.Children.Add(_nodeConvCard);

        var a3 = CreateArrow();
        Grid.SetColumn(a3, 5);
        pathGrid.Children.Add(a3);

        var n4 = CreateSignalNode("设备输出", "M12,12A3,3 0 0,0 9,15A3,3 0 0,0 12,18A3,3 0 0,0 15,15A3,3 0 0,0 12,12M12,20A5,5 0 0,1 7,15A5,5 0 0,1 12,10A5,5 0 0,1 17,15A5,5 0 0,1 12,20M12,4A2,2 0 0,1 14,6A2,2 0 0,1 12,8C10.89,8 10,7.1 10,6C10,4.89 10.89,4 12,4M17,2H7C5.89,2 5,2.89 5,4V20A2,2 0 0,0 7,22H17A2,2 0 0,0 19,20V4C19,2.89 18.1,2 17,2Z", out _nodeOutputVal);
        Grid.SetColumn(n4, 6);
        pathGrid.Children.Add(n4);

        heroStack.Children.Add(pathGrid);

        // Formats footnote
        var formatsTb = new TextBlock
        {
            Text = "WAV · FLAC · AIFF · ALAC(.m4a) · ZIP。ZIP 支持 Convolver .cfg 及其引用的 .pcm / .dbl，按播放采样率与声道自动匹配。",
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap
        };
        _mutedTexts.Add(formatsTb);
        heroStack.Children.Add(formatsTb);

        // ── Secondary State: Active IR Control Deck ──
        _activeIrDeck = new StackPanel
        {
            Spacing = 12,
            IsVisible = false
        };

        var div2 = CreateDivider(new Thickness(0, 16, 0, 2));
        _activeIrDeck.Children.Add(div2);

        var irHeaderGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };

        var irInfoStack = new StackPanel { Spacing = 3 };
        _irNameText = new TextBlock
        {
            FontSize = 14,
            FontWeight = FontWeight.Bold,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        _primaryTexts.Add(_irNameText);
        irInfoStack.Children.Add(_irNameText);

        _irSpecsText = new TextBlock
        {
            FontSize = 11.5,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        _secondaryTexts.Add(_irSpecsText);
        irInfoStack.Children.Add(_irSpecsText);

        Grid.SetColumn(irInfoStack, 0);
        irHeaderGrid.Children.Add(irInfoStack);

        var deckActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };
        _btnReimportDeck = CreateSecondaryButton("重新导入");
        _btnReimportDeck.Click += (_, _) => ImportIrRequested?.Invoke();
        deckActions.Children.Add(_btnReimportDeck);

        _btnClearDeck = CreateDangerButton("清除");
        _btnClearDeck.Click += (_, _) => _vm?.ClearConvolution();
        deckActions.Children.Add(_btnClearDeck);

        Grid.SetColumn(deckActions, 1);
        irHeaderGrid.Children.Add(deckActions);
        _activeIrDeck.Children.Add(irHeaderGrid);

        // Correction Trim Slider & Readout
        var trimSection = new StackPanel { Spacing = 6 };
        var trimLabelRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var trimTitle = new TextBlock
        {
            Text = "校正增益 (Correction Trim)",
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _secondaryTexts.Add(trimTitle);
        Grid.SetColumn(trimTitle, 0);
        trimLabelRow.Children.Add(trimTitle);

        _trimValueText = new TextBlock
        {
            Text = "0.0 dB",
            FontSize = 12.5,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(_trimValueText);
        Grid.SetColumn(_trimValueText, 1);
        trimLabelRow.Children.Add(_trimValueText);
        trimSection.Children.Add(trimLabelRow);

        _trimSlider = new Slider
        {
            Minimum = -24.0,
            Maximum = 6.0,
            SmallChange = 0.1,
            LargeChange = 1.0,
            TickFrequency = 0.1,
            IsSnapToTickEnabled = true
        };
        _trimSlider.ValueChanged += (_, e) =>
        {
            if (_suppressUiEvents || _vm == null) return;
            _vm.ConvolutionTrimDb = Math.Round(e.NewValue, 1);
        };
        trimSection.Children.Add(_trimSlider);

        // Quick Trim Pills
        var quickTrimRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };
        var quickTrimLabel = new TextBlock
        {
            Text = "快捷增益:",
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center
        };
        _mutedTexts.Add(quickTrimLabel);
        quickTrimRow.Children.Add(quickTrimLabel);

        _btnTrimM6 = CreateQuickTrimPill("-6 dB", -6.0);
        _btnTrimM3 = CreateQuickTrimPill("-3 dB", -3.0);
        _btnTrim0 = CreateQuickTrimPill("0 dB", 0.0);
        quickTrimRow.Children.Add(_btnTrimM6);
        quickTrimRow.Children.Add(_btnTrimM3);
        quickTrimRow.Children.Add(_btnTrim0);
        trimSection.Children.Add(quickTrimRow);

        _activeIrDeck.Children.Add(trimSection);

        // Red Clipping Warning Banner
        _clippingBanner = new Border
        {
            Background = Brush.Parse("#22EF4444"),
            BorderBrush = Brush.Parse("#66EF4444"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 9),
            IsVisible = false
        };
        _clippingBannerText = new TextBlock
        {
            Text = "检测到卷积输出存在削波风险！建议将校正增益衰减至 -6 dB 以下，并在 Headroom 页面配置数字余量。",
            FontSize = 11.5,
            Foreground = Brush.Parse("#EF4444"),
            TextWrapping = TextWrapping.Wrap
        };
        _clippingBanner.Child = _clippingBannerText;
        _activeIrDeck.Children.Add(_clippingBanner);

        heroStack.Children.Add(_activeIrDeck);
        heroCard.Child = heroStack;
        root.Children.Add(heroCard);

        // ── Row 2: Three Quick Workflow Navigation Cards ──
        var quickGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,12,*,12,*")
        };

        var q1 = CreateQuickNavCard("扬声器补偿", "左右增益、延迟与反相", "channel");
        Grid.SetColumn(q1, 0);
        quickGrid.Children.Add(q1);

        var q2 = CreateQuickNavCard("余量与削波", "检查实际输出峰值", "headroom");
        Grid.SetColumn(q2, 2);
        quickGrid.Children.Add(q2);

        var q3 = CreateQuickNavCard("保存校正场景", "绑定输出设备与对比试听", "device");
        Grid.SetColumn(q3, 4);
        quickGrid.Children.Add(q3);

        root.Children.Add(quickGrid);

        // ── Row 3: Collapsible REW Guide Card ──
        var guideCard = new Border
        {
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(22, 16, 22, 18)
        };
        _cardBorders.Add(guideCard);

        var guideRootStack = new StackPanel { Spacing = 0 };

        _guideHeaderBtn = new Button
        {
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        var guideHeaderGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };
        var guideTitle = new TextBlock
        {
            Text = "用 REW 制作音箱校正",
            FontSize = 14,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(guideTitle);
        Grid.SetColumn(guideTitle, 0);
        guideHeaderGrid.Children.Add(guideTitle);

        _guideChevronIcon = new PathIcon
        {
            Width = 12,
            Height = 12,
            Data = Geometry.Parse("M7.41,15.41L12,10.83L16.59,15.41L18,14L12,8L6,14L7.41,15.41Z"),
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(_guideChevronIcon, 1);
        guideHeaderGrid.Children.Add(_guideChevronIcon);

        _guideHeaderBtn.Content = guideHeaderGrid;
        _guideHeaderBtn.Click += (_, _) =>
        {
            _isGuideExpanded = !_isGuideExpanded;
            _guideBodyPanel.IsVisible = _isGuideExpanded;
            _guideChevronIcon.Data = Geometry.Parse(_isGuideExpanded
                ? "M7.41,15.41L12,10.83L16.59,15.41L18,14L12,8L6,14L7.41,15.41Z"
                : "M7.41,8.58L12,13.17L16.59,8.58L18,10L12,16L6,10L7.41,8.58Z");
        };
        guideRootStack.Children.Add(_guideHeaderBtn);

        _guideBodyPanel = new StackPanel
        {
            Spacing = 12,
            Margin = new Thickness(0, 12, 0, 0),
            IsVisible = true
        };

        var guideIntro = new TextBlock
        {
            Text = "在 REW 中测量并生成滤波器，再由 FurinaPlayer 应用到播放。需要带校准文件的测量麦克风；本页不会录音或启动测量。",
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap
        };
        _secondaryTexts.Add(guideIntro);
        _guideBodyPanel.Children.Add(guideIntro);

        // Step 1
        _guideBodyPanel.Children.Add(CreateGuideStep(
            "1",
            "测量左右音箱",
            "在 REW 中载入麦克风校准文件，将麦克风放在听音位置，先测声压并检查输入与输出电平，从较低音量开始，分别测出左、右音箱并保存。"));

        // Step 2
        _guideBodyPanel.Children.Add(CreateGuideStep(
            "2",
            "生成校正",
            "在 REW 的 EQ 窗口设置目标曲线和校正范围，优先处理低频峰值，限制提升，保留音箱自然低频衰减，不强行填平深谷，左右声道分别生成滤波器。"));

        // Step 3 (with monospace export box + sub note)
        _exportMenuCodeBox = new Border
        {
            CornerRadius = new CornerRadius(7),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 7),
            Margin = new Thickness(0, 4, 0, 4)
        };
        _exportMenuCodeText = new TextBlock
        {
            Text = "File → Export → Export filters impulse response as WAV",
            FontFamily = new FontFamily("Cascadia Code, Consolas, monospace"),
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap
        };
        _exportMenuCodeBox.Child = _exportMenuCodeText;

        var step3ExtraNote = new TextBlock
        {
            Text = "每声道最多 131,072 个采样点，总计不超过 262,144。为实际使用的采样率分别导出（如 44.1 / 48 / 96 kHz），可将 WAV 打包成 ZIP，每种采样率只放一份立体声滤波器；分开的左右 IR 可用 Convolver .cfg 明确指派，并连同 IR 一起打包。",
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap
        };
        _mutedTexts.Add(step3ExtraNote);

        _guideBodyPanel.Children.Add(CreateGuideStep(
            "3",
            "导出立体声滤波器",
            "选择下方导出菜单，使用 Stereo、32-bit float，左、右分别对应刚才的测量，关闭峰值归一化以保留校正增益关系。导出校正滤波器，不要导出原始房间响应。",
            _exportMenuCodeBox,
            step3ExtraNote));

        // Step 4
        _guideBodyPanel.Children.Add(CreateGuideStep(
            "4",
            "启用、试听与复测",
            "导入后使用“安全启用 FIR”，低音量试听并观察削波；预留 6 dB 只是起点，比较前后时匹配听感音量。复测信号须经过 FurinaPlayer：可用 REW 导出的测量扫频文件在 FurinaPlayer 播放，再按 REW 离线测量流程录制、分析；直接由 REW 输出的扫频不会经过这里的校正。"));

        // Footer hint
        _guideFooterHint = new TextBlock
        {
            Text = "已有校正滤波器？使用上方“导入 IR”。",
            FontSize = 11.5,
            Margin = new Thickness(26, 2, 0, 0),
            TextWrapping = TextWrapping.Wrap
        };
        _mutedTexts.Add(_guideFooterHint);
        _guideBodyPanel.Children.Add(_guideFooterHint);

        guideRootStack.Children.Add(_guideBodyPanel);
        guideCard.Child = guideRootStack;
        root.Children.Add(guideCard);

        Content = root;
    }

    private Border CreateDivider(Thickness margin)
    {
        var div = new Border
        {
            Height = 1,
            Margin = margin
        };
        _dividerLines.Add(div);
        return div;
    }

    private Border CreateSignalNode(string title, string svgPath, out TextBlock valText)
    {
        return CreateSignalNode(title, svgPath, out valText, out _, out _, trackInStandardLists: true);
    }

    private Border CreateSignalNode(
        string title,
        string svgPath,
        out TextBlock valText,
        out PathIcon iconOut,
        out TextBlock titleOut,
        bool trackInStandardLists)
    {
        var border = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 11)
        };
        if (trackInStandardLists)
        {
            _nodeBorders.Add(border);
        }

        var stack = new StackPanel
        {
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        var topRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        var icon = new PathIcon
        {
            Width = 13,
            Height = 13,
            Data = Geometry.Parse(svgPath),
            VerticalAlignment = VerticalAlignment.Center
        };
        if (trackInStandardLists)
        {
            _nodeIcons.Add(icon);
        }
        topRow.Children.Add(icon);

        var titleTb = new TextBlock
        {
            Text = title,
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center
        };
        if (trackInStandardLists)
        {
            _secondaryTexts.Add(titleTb);
        }
        topRow.Children.Add(titleTb);
        stack.Children.Add(topRow);

        valText = new TextBlock
        {
            Text = "—",
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        if (trackInStandardLists)
        {
            _primaryTexts.Add(valText);
        }
        stack.Children.Add(valText);

        border.Child = stack;
        iconOut = icon;
        titleOut = titleTb;
        return border;
    }

    private TextBlock CreateArrow()
    {
        var tb = new TextBlock
        {
            Text = "→",
            FontSize = 13,
            Margin = new Thickness(8, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        _arrowTexts.Add(tb);
        return tb;
    }

    private Button CreateQuickNavCard(string title, string subtitle, string targetModule)
    {
        var btn = new Button
        {
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(18, 14),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        _quickCards.Add(btn);

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };

        var stack = new StackPanel { Spacing = 3 };
        var titleTb = new TextBlock
        {
            Text = title,
            FontSize = 13.5,
            FontWeight = FontWeight.Bold
        };
        _primaryTexts.Add(titleTb);
        stack.Children.Add(titleTb);

        var subTb = new TextBlock
        {
            Text = subtitle,
            FontSize = 11.5,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        _mutedTexts.Add(subTb);
        stack.Children.Add(subTb);

        Grid.SetColumn(stack, 0);
        grid.Children.Add(stack);

        var arrowIcon = new PathIcon
        {
            Width = 13,
            Height = 13,
            Data = Geometry.Parse("M5,17.59L15.59,7H9V5H19V15H17V8.41L6.41,19L5,17.59Z"),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0)
        };
        _quickCardArrows.Add(arrowIcon);
        Grid.SetColumn(arrowIcon, 1);
        grid.Children.Add(arrowIcon);

        btn.Content = grid;
        btn.Click += (_, _) => _vm?.SelectModule(targetModule);
        return btn;
    }

    private Grid CreateGuideStep(string num, string title, string body, params Control[] extraControls)
    {
        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,*")
        };

        var numBadge = new Border
        {
            Width = 18,
            Height = 18,
            CornerRadius = new CornerRadius(9),
            Margin = new Thickness(0, 1, 10, 0),
            VerticalAlignment = VerticalAlignment.Top
        };
        var numText = new TextBlock
        {
            Text = num,
            FontSize = 11,
            FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        numBadge.Child = numText;
        _stepNumberBadges.Add(numBadge);
        _stepNumberTexts.Add(numText);

        Grid.SetColumn(numBadge, 0);
        grid.Children.Add(numBadge);

        var contentStack = new StackPanel { Spacing = 4 };
        var titleTb = new TextBlock
        {
            Text = title,
            FontSize = 12.5,
            FontWeight = FontWeight.Bold
        };
        _primaryTexts.Add(titleTb);
        contentStack.Children.Add(titleTb);

        var bodyTb = new TextBlock
        {
            Text = body,
            FontSize = 12,
            TextWrapping = TextWrapping.Wrap,
            LineHeight = 18
        };
        _secondaryTexts.Add(bodyTb);
        contentStack.Children.Add(bodyTb);

        foreach (Control c in extraControls)
        {
            contentStack.Children.Add(c);
        }

        Grid.SetColumn(contentStack, 1);
        grid.Children.Add(contentStack);
        return grid;
    }

    private Button CreateQuickTrimPill(string label, double trimDb)
    {
        var btn = new Button
        {
            Content = label,
            FontSize = 11.5,
            FontWeight = FontWeight.SemiBold,
            CornerRadius = new CornerRadius(7),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(11, 4),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        btn.Click += (_, _) =>
        {
            if (_vm != null) _vm.ConvolutionTrimDb = trimDb;
        };
        return btn;
    }

    private static Button CreatePrimaryAccentButton(string text, string svgIconPath)
    {
        var panel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center
        };
        panel.Children.Add(new PathIcon
        {
            Width = 13,
            Height = 13,
            Foreground = Brushes.White,
            Data = Geometry.Parse(svgIconPath),
            VerticalAlignment = VerticalAlignment.Center
        });
        panel.Children.Add(new TextBlock
        {
            Text = text,
            FontSize = 12.5,
            FontWeight = FontWeight.SemiBold,
            Foreground = Brushes.White,
            VerticalAlignment = VerticalAlignment.Center
        });

        return new Button
        {
            Content = panel,
            Background = Brush.Parse("#4F46E5"),
            BorderBrush = Brush.Parse("#4338CA"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(14, 8),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
    }

    private static Button CreateSecondaryButton(string text)
    {
        return new Button
        {
            Content = text,
            FontSize = 12.5,
            FontWeight = FontWeight.SemiBold,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 8),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
    }

    private static Button CreateDangerButton(string text)
    {
        return new Button
        {
            Content = text,
            FontSize = 12.5,
            FontWeight = FontWeight.SemiBold,
            Background = Brush.Parse("#1CEF4444"),
            BorderBrush = Brush.Parse("#66EF4444"),
            Foreground = Brush.Parse("#EF4444"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 8),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
    }

    private void ApplyThemePalette()
    {
        bool isLight = ThemeService.IsLightTheme;

        var cardBg = Brush.Parse(isLight ? "#CCFFFFFF" : "#18FFFFFF");
        var cardBorder = Brush.Parse(isLight ? "#B8CBD5E1" : "#28FFFFFF");
        var nodeBg = Brush.Parse(isLight ? "#F8FAFC" : "#12FFFFFF");
        var nodeBorder = Brush.Parse(isLight ? "#E2E8F0" : "#22FFFFFF");
        var divBrush = Brush.Parse(isLight ? "#E2E8F0" : "#22FFFFFF");

        var primaryText = Brush.Parse(isLight ? "#0F172A" : "#F8FAFC");
        var secondaryText = Brush.Parse(isLight ? "#475569" : "#CBD5E1");
        var mutedText = Brush.Parse(isLight ? "#64748B" : "#94A3B8");
        var accentBrush = Brush.Parse(isLight ? "#4F46E5" : "#818CF8");

        _headerIconTile.Background = Brush.Parse(isLight ? "#184F46E5" : "#266366F1");
        _headerIconTile.BorderBrush = Brush.Parse(isLight ? "#364F46E5" : "#4A818CF8");
        _headerIcon.Foreground = accentBrush;

        _proBadge.Background = Brush.Parse(isLight ? "#F1F5F9" : "#1EFFFFFF");
        _proBadge.BorderBrush = Brush.Parse(isLight ? "#CBD5E1" : "#36FFFFFF");
        _proBadgeText.Foreground = primaryText;

        foreach (Border b in _cardBorders)
        {
            b.Background = cardBg;
            b.BorderBrush = cardBorder;
        }

        foreach (Border b in _nodeBorders)
        {
            b.Background = nodeBg;
            b.BorderBrush = nodeBorder;
        }

        foreach (Border d in _dividerLines)
        {
            d.Background = divBrush;
        }

        foreach (TextBlock tb in _primaryTexts) tb.Foreground = primaryText;
        foreach (TextBlock tb in _secondaryTexts) tb.Foreground = secondaryText;
        foreach (TextBlock tb in _mutedTexts) tb.Foreground = mutedText;
        foreach (TextBlock tb in _arrowTexts) tb.Foreground = mutedText;
        foreach (PathIcon ic in _nodeIcons) ic.Foreground = mutedText;

        var secBtnBg = Brush.Parse(isLight ? "#FFFFFF" : "#1AFFFFFF");
        var secBtnBorder = Brush.Parse(isLight ? "#CBD5E1" : "#30FFFFFF");
        foreach (Button secBtn in new[] { _btnEnableDirect, _btnReimportTop, _btnReimportDeck })
        {
            secBtn.Background = secBtnBg;
            secBtn.BorderBrush = secBtnBorder;
            secBtn.Foreground = primaryText;
        }

        foreach (Button qBtn in _quickCards)
        {
            qBtn.Background = cardBg;
            qBtn.BorderBrush = cardBorder;
        }
        foreach (PathIcon qArrow in _quickCardArrows)
        {
            qArrow.Foreground = mutedText;
        }

        _guideChevronIcon.Foreground = mutedText;

        var stepBg = Brush.Parse(isLight ? "#F1F5F9" : "#22FFFFFF");
        foreach (Border sb in _stepNumberBadges) sb.Background = stepBg;
        foreach (TextBlock st in _stepNumberTexts) st.Foreground = secondaryText;

        _exportMenuCodeBox.Background = Brush.Parse(isLight ? "#F8FAFC" : "#16FFFFFF");
        _exportMenuCodeBox.BorderBrush = Brush.Parse(isLight ? "#E2E8F0" : "#28FFFFFF");
        _exportMenuCodeText.Foreground = primaryText;
    }
}
