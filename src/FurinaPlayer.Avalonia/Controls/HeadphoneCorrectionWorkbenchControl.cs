using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using FurinaPlayer.Audio.Dsp;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Avalonia.ViewModels;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// Full studio OPRA / AutoEQ Headphone Acoustic Correction workbench (1:1 port of WinUI 3 DspPage.HeadphoneCorrection),
/// featuring OPRA | AutoEQ source toggle, search, 714+ vendor cards catalog grid, favorites/recents tabs,
/// multi-level drill-down (Manufacturers -> Models -> Calibration Source &amp; Interactive EQ Response Curve),
/// Listening Adjustment mode, Preamp slider, and dual Light (White Acrylic) / Dark (Liquid Glass) theming.
/// </summary>
public sealed class HeadphoneCorrectionWorkbenchControl : UserControl
{
    private static readonly HttpClient s_logoHttpClient = new() { Timeout = TimeSpan.FromSeconds(4) };
    private static readonly SemaphoreSlim s_logoFetchSemaphore = new(6, 6);
    private static readonly ConcurrentDictionary<string, Bitmap?> s_logoMemoryCache = new(StringComparer.OrdinalIgnoreCase);

    private DspViewModel? _vm;
    private bool _isBuilt;
    private bool _suppressUiEvents;

    // Navigation & Calibration State
    private string _activeSource = "opra"; // "opra" or "autoeq"
    private string _activeTab = "catalog"; // "catalog", "favorites", "recent"
    private OpraVendor? _currentVendor;
    private OpraProduct? _currentProduct;
    private OpraHeadphonePreset? _currentPreset;
    private string? _appliedPresetId;
    private bool _isCalibrationEnabled;
    private string _calibrationMode = "original"; // "original" or "listening"
    private double? _userPreampDb;
    private string _searchQuery = string.Empty;

    private readonly HashSet<string> _favorites = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> _recents = new();

    // Theme tracked collections
    private readonly List<Border> _vendorCards = new();
    private readonly List<(Border Row, OpraProduct Product)> _modelRows = new();
    private readonly List<Border> _themedCards = new();
    private readonly List<TextBlock> _rootPrimaryTexts = new();
    private readonly List<TextBlock> _rootSubHeaderTexts = new();
    private readonly List<TextBlock> _rootMutedTexts = new();
    private readonly List<TextBlock> _primaryTexts = new();
    private readonly List<TextBlock> _subHeaderTexts = new();
    private readonly List<TextBlock> _mutedTexts = new();
    private readonly List<Control> _softButtons = new();

    // Top bar controls
    private Border _rootSurface = null!;
    private Border _titleBadge = null!;
    private Border _sourceContainer = null!;
    private Button _btnSourceOpra = null!;
    private Button _btnSourceAutoEq = null!;
    private TextBox _searchBox = null!;
    private Button _refreshBtn = null!;
    private Button _importAutoEqBtn = null!;
    private ToggleSwitch _masterSwitch = null!;

    // Banner & Breadcrumbs
    private Border _bannerBorder = null!;
    private Border _bannerIconBox = null!;
    private TextBlock _bannerTitleTb = null!;
    private TextBlock _bannerSubtitleTb = null!;
    private TextBlock _bannerStatsTb = null!;
    private Button _btnBreadcrumbVendor = null!;
    private Button _btnBreadcrumbModel = null!;
    private Button _btnBreadcrumbSource = null!;
    private TextBlock _chevron1 = null!;
    private TextBlock _chevron2 = null!;

    // Category Tabs
    private Button _btnTabCatalog = null!;
    private Button _btnTabFavorites = null!;
    private Border _tabFavoritesBadge = null!;
    private TextBlock _tabFavoritesCountTb = null!;
    private Button _btnTabRecent = null!;
    private Border _tabRecentBadge = null!;
    private TextBlock _tabRecentCountTb = null!;
    private TextBlock _tabTotalCountTb = null!;

    // Content Host & Secondary Detail Controls
    private Grid _contentHost = null!;
    private Grid? _emptyDetailPanel;
    private Grid? _detailPanel;
    private Border? _detailPanelBorder;
    private TextBlock? _detailVendorTb;
    private TextBlock? _detailProductTb;
    private Button? _btnApplyPreset;
    private Button? _btnFavPreset;
    private TextBlock? _favPresetStarTb;
    private TextBlock? _curveAuthorTb;
    private Border? _curveBorder;
    private HeadphoneCurveCanvas? _curveCanvas;
    private StackPanel? _sourcesStack;
    private Button? _modeOriginalBtn;
    private Button? _modeListeningBtn;
    private TextBlock? _modeDescTb;
    private TextBlock? _preampValueTb;
    private Button? _restorePreampBtn;
    private Slider? _preampSlider;
    private TextBlock? _metricsFiltersTb;
    private TextBlock? _metricsAdjustedTb;

    public event Action? ImportAutoEqRequested;

    public HeadphoneCorrectionWorkbenchControl()
    {
        PropertyChanged += (_, e) =>
        {
            if (e.Property == IsVisibleProperty && IsVisible)
            {
                EnsureInitialized();
                ApplyThemePalette();
            }
        };
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThemeService.ThemeChanged += OnGlobalThemeChanged;
        if (IsVisible)
        {
            EnsureInitialized();
        }
        if (_isBuilt)
        {
            ApplyThemePalette();
        }
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ThemeService.ThemeChanged -= OnGlobalThemeChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnGlobalThemeChanged(string _)
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_isBuilt) ApplyThemePalette();
        });
    }

    private static bool IsDarkTheme =>
        !string.Equals(ThemeService.CurrentThemeMode, ThemeService.WhiteAcrylicMode, StringComparison.OrdinalIgnoreCase);

    public void BindViewModel(DspViewModel? vm)
    {
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm.HeadphoneStateSynced -= OnVmHeadphoneStateSynced;
            _vm.HeadphoneViewNavigationRequested -= OnViewNavigationRequested;
        }

        _vm = vm;
        if (_vm != null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            _vm.HeadphoneStateSynced += OnVmHeadphoneStateSynced;
            _vm.HeadphoneViewNavigationRequested += OnViewNavigationRequested;
        }

        if (IsVisible)
        {
            EnsureInitialized();
        }
        SyncBannerFromVmIfExternal();
    }

    public void RefreshVisuals()
    {
        if (IsVisible)
        {
            EnsureInitialized();
        }
        if (_isBuilt)
        {
            SyncBannerFromVmIfExternal();
            ApplyThemePalette();
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm == null || !_isBuilt) return;
        if (e.PropertyName is nameof(DspViewModel.CalibrationEnabled) or nameof(DspViewModel.CalibrationPreampDb))
        {
            Dispatcher.UIThread.Post(SyncFromVmProperties);
        }
    }

    private void OnVmHeadphoneStateSynced()
    {
        Dispatcher.UIThread.Post(() =>
        {
            EnsureInitialized();
            SyncBannerFromVmIfExternal();
        });
    }

    private void OnViewNavigationRequested(string? vendorName, string? modelName)
    {
        EnsureInitialized();
        if (string.IsNullOrWhiteSpace(vendorName))
        {
            _activeTab = "catalog";
            _currentVendor = null;
            _currentProduct = null;
            _currentPreset = null;
            _suppressUiEvents = true;
            try
            {
                _searchQuery = string.Empty;
                _searchBox.Text = string.Empty;
            }
            finally
            {
                _suppressUiEvents = false;
            }
            UpdateTabButtonStyles();
            ShowAllVendorsView();
            ApplyThemePalette();
            return;
        }

        var vendors = OpraDatabaseService.GetVendors(_activeSource);
        OpraVendor? targetVendor = vendors.FirstOrDefault(v => string.Equals(v.Name, vendorName, StringComparison.OrdinalIgnoreCase))
            ?? vendors.FirstOrDefault(v => v.Name.Contains(vendorName, StringComparison.OrdinalIgnoreCase));
        if (targetVendor == null) return;

        _activeTab = "catalog";
        UpdateTabButtonStyles();
        ShowVendorModelsView(targetVendor, preferredModelName: modelName);
        ApplyThemePalette();
    }

    private void SyncFromVmProperties()
    {
        if (_vm == null || !_isBuilt) return;
        _isCalibrationEnabled = _vm.CalibrationEnabled;
        _suppressUiEvents = true;
        try
        {
            _masterSwitch.IsChecked = _isCalibrationEnabled;
        }
        finally
        {
            _suppressUiEvents = false;
        }

        if (_appliedPresetId != null && _currentPreset?.Id == _appliedPresetId)
        {
            UpdateBannerWithPreset(_currentPreset);
        }
        UpdateApplyButtonState();
    }

    private void SyncBannerFromVmIfExternal()
    {
        if (_vm == null || !_isBuilt) return;
        var autoEq = _vm.ImportedAutoEqPreset;
        if (autoEq != null && _vm.SelectedHeadphone == null)
        {
            _isCalibrationEnabled = _vm.CalibrationEnabled;
            _suppressUiEvents = true;
            try
            {
                _masterSwitch.IsChecked = _isCalibrationEnabled;
            }
            finally
            {
                _suppressUiEvents = false;
            }
            _bannerTitleTb.Text = $"{autoEq.Name} (EqualizerAPO AutoEQ)";
            _bannerSubtitleTb.Text = Loc.F("{0} · {1} 个滤波器 · 前级 {2:+0.0;-0.0;0.0} dB",
                "AutoEQ Parametric", autoEq.Bands.Count, _vm.CalibrationPreampDb);
            _bannerStatsTb.Text = _isCalibrationEnabled
                ? Loc.T("校正已启用并在音频管道中生效")
                : Loc.T("校正已就绪 (已旁路)");
        }
    }

    private void EnsureInitialized()
    {
        if (_isBuilt) return;
        _isBuilt = true;

        OpraDatabaseService.EnsureFullDatabaseLoaded();
        LoadHeadphoneState();
        BuildRootUi();

        // Restore persisted applied preset if any
        if (!string.IsNullOrEmpty(_appliedPresetId))
        {
            OpraHeadphonePreset? p = OpraDatabaseService.GetPresetById(_appliedPresetId);
            if (p != null)
            {
                _currentPreset = p;
                _currentProduct = OpraDatabaseService.GetProductById(p.ProductId);
                UpdateBannerWithPreset(p);
                if (_vm != null)
                {
                    _vm.ApplyHeadphoneCalibration(p, _userPreampDb, _isCalibrationEnabled, _calibrationMode == "listening");
                }
            }
        }
        else
        {
            var stats = OpraDatabaseService.GetDatabaseStats();
            _bannerStatsTb.Text = Loc.F("{0} 个品牌  {1:N0} 款耳机", stats.vendorCount, stats.productCount);
        }

        UpdateFavoritesAndRecentsBadges();
        ShowAllVendorsView();
        ApplyThemePalette();
    }

    private void BuildRootUi()
    {
        var rootGrid = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto,*"),
            Margin = new Thickness(4, 2, 4, 4)
        };

        // ============================================================
        // ROW 0: TOP STATUS BAR
        // ============================================================
        var topBar = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto"),
            Margin = new Thickness(0, 0, 0, 12)
        };

        // Col 0: Circular badge + Title
        var titleSp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center
        };
        _titleBadge = new Border
        {
            Width = 34,
            Height = 34,
            CornerRadius = new CornerRadius(17),
            Child = new FluentIcon
            {
                Kind = FluentIconKind.Headphones,
                IconSize = 17,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        titleSp.Children.Add(_titleBadge);

        var titleTb = new TextBlock
        {
            Text = Loc.T("耳机校正"),
            FontSize = 18,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _rootPrimaryTexts.Add(titleTb);
        titleSp.Children.Add(titleTb);
        Grid.SetColumn(titleSp, 0);
        topBar.Children.Add(titleSp);

        // Col 1: Source Selector [OPRA] [AutoEQ]
        _sourceContainer = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(2),
            Margin = new Thickness(18, 0, 14, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        var sourceSp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2 };
        _btnSourceOpra = CreatePillToggleButton("OPRA");
        _btnSourceOpra.Click += (_, _) => SwitchSource("opra");
        _btnSourceAutoEq = CreatePillToggleButton("AutoEQ");
        _btnSourceAutoEq.Click += (_, _) => SwitchSource("autoeq");
        sourceSp.Children.Add(_btnSourceOpra);
        sourceSp.Children.Add(_btnSourceAutoEq);
        _sourceContainer.Child = sourceSp;
        Grid.SetColumn(_sourceContainer, 1);
        topBar.Children.Add(_sourceContainer);

        // Col 2: Search Box + Refresh Button + Import AutoEQ
        var searchSp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };
        _searchBox = new TextBox
        {
            Watermark = Loc.T("搜索品牌或型号,例如 HD 650"),
            Width = 250,
            Height = 32,
            MinHeight = 32,
            CornerRadius = new CornerRadius(16),
            FontSize = 12,
            Padding = new Thickness(14, 5, 14, 5),
            VerticalContentAlignment = VerticalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _searchBox.TextChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            _searchQuery = (_searchBox.Text ?? string.Empty).Trim();
            OnSearchChanged();
        };
        searchSp.Children.Add(_searchBox);

        _refreshBtn = new Button
        {
            Width = 32,
            Height = 32,
            CornerRadius = new CornerRadius(16),
            Padding = new Thickness(0),
            BorderThickness = new Thickness(1),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = new TextBlock
            {
                Text = "\u21BB",
                FontSize = 14,
                FontWeight = FontWeight.SemiBold,
                VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = HorizontalAlignment.Center
            }
        };
        ToolTip.SetTip(_refreshBtn, Loc.T("刷新库"));
        _refreshBtn.Click += (_, _) =>
        {
            OpraDatabaseService.EnsureFullDatabaseLoaded();
            RefreshCurrentView();
        };
        searchSp.Children.Add(_refreshBtn);

        _importAutoEqBtn = new Button
        {
            Height = 30,
            CornerRadius = new CornerRadius(15),
            Padding = new Thickness(12, 4, 12, 4),
            BorderThickness = new Thickness(1),
            VerticalAlignment = VerticalAlignment.Center,
            Content = new TextBlock { Text = Loc.T("导入 AutoEQ"), FontSize = 11.5, FontWeight = FontWeight.Medium }
        };
        ToolTip.SetTip(_importAutoEqBtn, Loc.T("导入 EqualizerAPO / AutoEq 参数文本 (.txt)"));
        _importAutoEqBtn.Click += (_, _) => ImportAutoEqRequested?.Invoke();
        searchSp.Children.Add(_importAutoEqBtn);

        Grid.SetColumn(searchSp, 2);
        topBar.Children.Add(searchSp);

        // Col 3: Master Switch
        _masterSwitch = new ToggleSwitch
        {
            OnContent = Loc.T("已开启"),
            OffContent = Loc.T("已关闭"),
            IsChecked = _isCalibrationEnabled,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(10, 0, 0, 0)
        };
        _masterSwitch.IsCheckedChanged += (_, _) =>
        {
            if (_suppressUiEvents) return;
            ToggleCalibration(_masterSwitch.IsChecked == true);
        };
        Grid.SetColumn(_masterSwitch, 3);
        topBar.Children.Add(_masterSwitch);

        Grid.SetRow(topBar, 0);
        rootGrid.Children.Add(topBar);

        // ============================================================
        // ROW 1: PRESET STATUS & BREADCRUMB BANNER
        // ============================================================
        _bannerBorder = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 11, 16, 11),
            Margin = new Thickness(0, 0, 0, 10)
        };

        var bannerGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };

        var bannerLeftSp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 12,
            VerticalAlignment = VerticalAlignment.Center
        };
        _bannerIconBox = new Border
        {
            Width = 42,
            Height = 42,
            CornerRadius = new CornerRadius(10),
            Child = new FluentIcon
            {
                Kind = FluentIconKind.Headphones,
                IconSize = 20,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        bannerLeftSp.Children.Add(_bannerIconBox);

        var bannerTextSp = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        _bannerTitleTb = new TextBlock
        {
            Text = Loc.T("未选择预设"),
            FontSize = 14,
            FontWeight = FontWeight.SemiBold
        };
        _rootPrimaryTexts.Add(_bannerTitleTb);

        _bannerSubtitleTb = new TextBlock
        {
            Text = Loc.T("按生产商或型号浏览，找到合适的校正预设。"),
            FontSize = 12
        };
        _rootMutedTexts.Add(_bannerSubtitleTb);

        var stats = OpraDatabaseService.GetDatabaseStats();
        _bannerStatsTb = new TextBlock
        {
            Text = Loc.F("{0} 个品牌  {1:N0} 款耳机", stats.vendorCount, stats.productCount),
            FontSize = 11
        };
        _rootSubHeaderTexts.Add(_bannerStatsTb);

        bannerTextSp.Children.Add(_bannerTitleTb);
        bannerTextSp.Children.Add(_bannerSubtitleTb);
        bannerTextSp.Children.Add(_bannerStatsTb);
        bannerLeftSp.Children.Add(bannerTextSp);
        Grid.SetColumn(bannerLeftSp, 0);
        bannerGrid.Children.Add(bannerLeftSp);

        // Right Breadcrumb Trail
        var breadcrumbSp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center
        };
        _btnBreadcrumbVendor = CreateBreadcrumbButton("\u25A6", Loc.T("制造商"));
        _btnBreadcrumbVendor.Click += (_, _) =>
        {
            _activeTab = "catalog";
            UpdateTabButtonStyles();
            ShowAllVendorsView();
            ApplyThemePalette();
        };
        _chevron1 = new TextBlock { Text = "\u203A", FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
        _btnBreadcrumbModel = CreateBreadcrumbButton("\uE7F5", Loc.T("型号"), useFluentHeadphoneIcon: true);
        _btnBreadcrumbModel.Click += (_, _) =>
        {
            if (_currentVendor != null)
            {
                ShowVendorModelsView(_currentVendor);
                ApplyThemePalette();
            }
        };
        _chevron2 = new TextBlock { Text = "\u203A", FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
        _btnBreadcrumbSource = CreateBreadcrumbButton("\u25CE", Loc.T("校正来源"));

        breadcrumbSp.Children.Add(_btnBreadcrumbVendor);
        breadcrumbSp.Children.Add(_chevron1);
        breadcrumbSp.Children.Add(_btnBreadcrumbModel);
        breadcrumbSp.Children.Add(_chevron2);
        breadcrumbSp.Children.Add(_btnBreadcrumbSource);

        Grid.SetColumn(breadcrumbSp, 1);
        bannerGrid.Children.Add(breadcrumbSp);
        _bannerBorder.Child = bannerGrid;

        Grid.SetRow(_bannerBorder, 1);
        rootGrid.Children.Add(_bannerBorder);

        // ============================================================
        // ROW 2: SECONDARY CATEGORY TABS
        // ============================================================
        var tabGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto"),
            Margin = new Thickness(0, 0, 0, 10)
        };

        var tabsLeftSp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };

        _btnTabCatalog = CreateCategoryTabButton("\u25A6", Loc.T("所有生产商"), out _, out _);
        _btnTabCatalog.Click += (_, _) => SwitchTab("catalog");

        _btnTabFavorites = CreateCategoryTabButton("\u2606", Loc.T("收藏型号"), out _tabFavoritesBadge, out _tabFavoritesCountTb);
        _btnTabFavorites.Click += (_, _) => SwitchTab("favorites");

        _btnTabRecent = CreateCategoryTabButton("\u23F2", Loc.T("最近使用"), out _tabRecentBadge, out _tabRecentCountTb);
        _btnTabRecent.Click += (_, _) => SwitchTab("recent");

        tabsLeftSp.Children.Add(_btnTabCatalog);
        tabsLeftSp.Children.Add(_btnTabFavorites);
        tabsLeftSp.Children.Add(_btnTabRecent);
        Grid.SetColumn(tabsLeftSp, 0);
        tabGrid.Children.Add(tabsLeftSp);

        _tabTotalCountTb = new TextBlock
        {
            Text = stats.vendorCount.ToString(CultureInfo.InvariantCulture),
            FontSize = 13,
            FontWeight = FontWeight.Medium,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 6, 0)
        };
        _rootMutedTexts.Add(_tabTotalCountTb);
        Grid.SetColumn(_tabTotalCountTb, 1);
        tabGrid.Children.Add(_tabTotalCountTb);

        Grid.SetRow(tabGrid, 2);
        rootGrid.Children.Add(tabGrid);

        // ============================================================
        // ROW 3: MULTI-LEVEL CONTENT HOST
        // ============================================================
        _contentHost = new Grid();
        Grid.SetRow(_contentHost, 3);
        rootGrid.Children.Add(_contentHost);

        _rootSurface = new Border
        {
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(20, 16, 20, 16),
            Child = rootGrid
        };

        Content = _rootSurface;
    }

    // ============================================================
    // LEVEL 1: ALL VENDORS GRID
    // ============================================================

    private void ShowAllVendorsView()
    {
        ClearDynamicContentReferences();
        _currentVendor = null;
        UpdateBreadcrumbs();

        var container = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*")
        };

        var stats = OpraDatabaseService.GetDatabaseStats();
        var subHeaderSp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Margin = new Thickness(2, 0, 0, 10)
        };
        var titleTb = new TextBlock
        {
            Text = Loc.T("所有生产商"),
            FontSize = 14,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(titleTb);
        subHeaderSp.Children.Add(titleTb);

        var statsTb = new TextBlock
        {
            Text = Loc.F("{0:N0} 款耳机 · {1:N0} 条曲线", stats.productCount, stats.eqCount),
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center
        };
        _mutedTexts.Add(statsTb);
        subHeaderSp.Children.Add(statsTb);

        Grid.SetRow(subHeaderSp, 0);
        container.Children.Add(subHeaderSp);

        var vendors = OpraDatabaseService.GetVendors(_activeSource);
        _tabTotalCountTb.Text = vendors.Count.ToString(CultureInfo.InvariantCulture);

        var wrapPanel = new WrapPanel
        {
            Orientation = Orientation.Horizontal
        };

        for (int i = 0; i < vendors.Count; i++)
        {
            wrapPanel.Children.Add(CreateVendorCard(vendors[i], allowRemoteLogoFetch: i < 120));
        }

        var sv = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 6, 12),
            Content = wrapPanel
        };
        Grid.SetRow(sv, 1);
        container.Children.Add(sv);

        _contentHost.Children.Add(container);
        ApplyThemePalette();
    }

    private Border CreateVendorCard(OpraVendor vendor, bool allowRemoteLogoFetch)
    {
        var card = new Border
        {
            Width = 146,
            Height = 136,
            Margin = new Thickness(0, 0, 12, 12),
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1.2),
            Padding = new Thickness(10, 12, 10, 10),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        _vendorCards.Add(card);

        var sp = new StackPanel
        {
            Spacing = 4,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };

        var logoBox = new Border
        {
            Width = 96,
            Height = 44,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        var fallbackTypo = CreateBrandTypography(vendor.Name);
        logoBox.Child = fallbackTypo;

        // Attach cached logo or load raster logo asynchronously without ever blocking UI
        if (!string.IsNullOrEmpty(vendor.LogoUrl) &&
            !vendor.LogoUrl.EndsWith(".svg", StringComparison.OrdinalIgnoreCase))
        {
            TryAttachVendorLogoAsync(logoBox, vendor.LogoUrl, allowRemoteLogoFetch);
        }

        sp.Children.Add(logoBox);

        var nameTb = new TextBlock
        {
            Text = vendor.Name,
            FontSize = 12.5,
            FontWeight = FontWeight.SemiBold,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 124,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _primaryTexts.Add(nameTb);
        sp.Children.Add(nameTb);

        var countTb = new TextBlock
        {
            Text = Loc.F("{0} 款 / {1} 个预设", vendor.ProductCount, vendor.EqCount),
            FontSize = 10.5,
            TextAlignment = TextAlignment.Center,
            MaxWidth = 124,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        _mutedTexts.Add(countTb);
        sp.Children.Add(countTb);

        card.Child = sp;

        card.PointerEntered += (_, _) =>
        {
            bool dark = IsDarkTheme;
            card.BorderBrush = new SolidColorBrush(Color.FromRgb(129, 140, 248));
            card.Background = new SolidColorBrush(dark ? Color.FromArgb(200, 51, 65, 85) : Color.FromArgb(220, 248, 250, 252));
        };
        card.PointerExited += (_, _) =>
        {
            bool dark = IsDarkTheme;
            card.BorderBrush = new SolidColorBrush(dark ? Color.FromArgb(80, 255, 255, 255) : Color.FromArgb(215, 226, 232, 240));
            card.Background = new SolidColorBrush(dark ? Color.FromArgb(155, 30, 41, 59) : Color.FromArgb(185, 255, 255, 255));
        };
        card.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(card).Properties.IsLeftButtonPressed)
            {
                ShowVendorModelsView(vendor);
            }
        };

        return card;
    }

    private TextBlock CreateBrandTypography(string brandName)
    {
        var tb = new TextBlock
        {
            Text = brandName,
            FontSize = brandName.Length > 10 ? 11 : (brandName.Length > 7 ? 12.5 : 14),
            FontWeight = FontWeight.Bold,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
            MaxWidth = 92
        };
        _subHeaderTexts.Add(tb);
        return tb;
    }

    private void TryAttachVendorLogoAsync(Border logoBox, string logoUrl, bool allowNetworkFetch)
    {
        if (s_logoMemoryCache.TryGetValue(logoUrl, out Bitmap? cached))
        {
            if (cached != null)
            {
                logoBox.Child = CreateLogoImage(cached);
            }
            return;
        }

        string cachePath = GetLogoDiskCachePath(logoUrl);
        if (File.Exists(cachePath))
        {
            try
            {
                using var fs = File.OpenRead(cachePath);
                var bmp = new Bitmap(fs);
                s_logoMemoryCache[logoUrl] = bmp;
                logoBox.Child = CreateLogoImage(bmp);
                return;
            }
            catch
            {
                // Ignore corrupted cache entry
            }
        }

        if (!allowNetworkFetch) return;

        _ = Task.Run(async () =>
        {
            await s_logoFetchSemaphore.WaitAsync().ConfigureAwait(false);
            try
            {
                if (s_logoMemoryCache.TryGetValue(logoUrl, out Bitmap? existing))
                {
                    if (existing != null)
                    {
                        Dispatcher.UIThread.Post(() =>
                        {
                            if (logoBox.IsEffectivelyVisible)
                                logoBox.Child = CreateLogoImage(existing);
                        });
                    }
                    return;
                }

                byte[] bytes = await s_logoHttpClient.GetByteArrayAsync(logoUrl).ConfigureAwait(false);
                if (bytes.Length == 0) return;

                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
                    await File.WriteAllBytesAsync(cachePath, bytes).ConfigureAwait(false);
                }
                catch
                {
                    // Disk cache write is best-effort
                }

                using var ms = new MemoryStream(bytes);
                var bmp = new Bitmap(ms);
                s_logoMemoryCache[logoUrl] = bmp;

                Dispatcher.UIThread.Post(() =>
                {
                    if (_vendorCards.Count > 0)
                    {
                        logoBox.Child = CreateLogoImage(bmp);
                    }
                });
            }
            catch
            {
                s_logoMemoryCache.TryAdd(logoUrl, null);
            }
            finally
            {
                s_logoFetchSemaphore.Release();
            }
        });
    }

    private static Image CreateLogoImage(Bitmap bmp) => new()
    {
        Source = bmp,
        MaxWidth = 84,
        MaxHeight = 36,
        Stretch = Stretch.Uniform,
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Center
    };

    private static string GetLogoDiskCachePath(string url)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(url));
        string hex = Convert.ToHexString(hash).ToLowerInvariant();
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "FurinaPlayer", "opra", "logos_cache", $"{hex}.img");
    }

    // ============================================================
    // LEVEL 2 & 3: SECONDARY SPLIT VIEW (MODELS + CURVE DETAIL)
    // ============================================================

    private void ShowVendorModelsView(OpraVendor vendor, string? preferredModelName = null)
    {
        ClearDynamicContentReferences();
        _currentVendor = vendor;
        UpdateBreadcrumbs();

        var models = OpraDatabaseService.GetProductsByVendor(vendor.Id, _activeSource);
        _tabTotalCountTb.Text = models.Count.ToString(CultureInfo.InvariantCulture);

        var leftHeader = BuildVendorLeftHeader(vendor, models.Count);
        RenderSplitModelAndDetailView(
            leftHeader,
            models,
            showVendorPrefixOnRow: false,
            emptyMessage: Loc.T("该品牌下暂无适配预设"),
            preferredModelName: preferredModelName);
    }

    private void ShowFavoritesListView()
    {
        ClearDynamicContentReferences();
        _currentVendor = null;
        UpdateBreadcrumbs();

        var favProducts = _favorites
            .Select(OpraDatabaseService.GetProductById)
            .Where(p => p != null)
            .Cast<OpraProduct>()
            .ToList();

        _tabTotalCountTb.Text = favProducts.Count.ToString(CultureInfo.InvariantCulture);

        var headSp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(2, 0, 0, 8)
        };
        headSp.Children.Add(new TextBlock
        {
            Text = "\u2605",
            FontSize = 14,
            Foreground = new SolidColorBrush(Color.FromRgb(234, 179, 8)),
            VerticalAlignment = VerticalAlignment.Center
        });
        var titleTb = new TextBlock
        {
            Text = Loc.T("收藏型号"),
            FontSize = 14,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(titleTb);
        headSp.Children.Add(titleTb);
        var countTb = new TextBlock
        {
            Text = Loc.F("({0} 款)", favProducts.Count),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center
        };
        _mutedTexts.Add(countTb);
        headSp.Children.Add(countTb);

        RenderSplitModelAndDetailView(
            headSp,
            favProducts,
            showVendorPrefixOnRow: true,
            emptyMessage: Loc.T("还没有收藏型号。点击耳机型号旁的星标即可收藏。"));
    }

    private void ShowRecentListView()
    {
        ClearDynamicContentReferences();
        _currentVendor = null;
        UpdateBreadcrumbs();

        var recentProducts = _recents
            .Select(OpraDatabaseService.GetProductById)
            .Where(p => p != null)
            .Cast<OpraProduct>()
            .ToList();

        _tabTotalCountTb.Text = recentProducts.Count.ToString(CultureInfo.InvariantCulture);

        var headSp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(2, 0, 0, 8)
        };
        headSp.Children.Add(new TextBlock
        {
            Text = "\u23F2",
            FontSize = 14,
            Foreground = new SolidColorBrush(Color.FromRgb(99, 102, 241)),
            VerticalAlignment = VerticalAlignment.Center
        });
        var titleTb = new TextBlock
        {
            Text = Loc.T("最近使用"),
            FontSize = 14,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(titleTb);
        headSp.Children.Add(titleTb);
        var countTb = new TextBlock
        {
            Text = Loc.F("({0} 款)", recentProducts.Count),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center
        };
        _mutedTexts.Add(countTb);
        headSp.Children.Add(countTb);

        RenderSplitModelAndDetailView(
            headSp,
            recentProducts,
            showVendorPrefixOnRow: true,
            emptyMessage: Loc.T("应用校正后，最近使用的型号会显示在这里。"));
    }

    private void OnSearchChanged()
    {
        if (string.IsNullOrWhiteSpace(_searchQuery))
        {
            RefreshCurrentView();
            return;
        }

        ClearDynamicContentReferences();
        _currentVendor = null;
        UpdateBreadcrumbs();

        var results = OpraDatabaseService.SearchProducts(_searchQuery, _activeSource, limit: 120).ToList();
        _tabTotalCountTb.Text = results.Count.ToString(CultureInfo.InvariantCulture);

        var headSp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(2, 0, 0, 8)
        };
        var titleTb = new TextBlock
        {
            Text = Loc.F("搜索结果: “{0}”", _searchQuery),
            FontSize = 13.5,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(titleTb);
        headSp.Children.Add(titleTb);

        var countTb = new TextBlock
        {
            Text = Loc.F("({0} 款)", results.Count),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center
        };
        _mutedTexts.Add(countTb);
        headSp.Children.Add(countTb);

        RenderSplitModelAndDetailView(
            headSp,
            results,
            showVendorPrefixOnRow: true,
            emptyMessage: Loc.T("未找到匹配的耳机型号，请尝试搜索品牌 (如 Sennheiser, Sony) 或型号 (如 HD 650, Blessing)。"));
    }

    private Control BuildVendorLeftHeader(OpraVendor vendor, int modelCount)
    {
        var sp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            Margin = new Thickness(0, 0, 0, 10)
        };

        var backBtn = new Button
        {
            Padding = new Thickness(12, 5, 12, 5),
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Content = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                Children =
                {
                    new TextBlock { Text = "\u2190", FontSize = 12, VerticalAlignment = VerticalAlignment.Center },
                    new TextBlock { Text = Loc.T("所有生产商"), FontSize = 12, VerticalAlignment = VerticalAlignment.Center }
                }
            }
        };
        _softButtons.Add(backBtn);
        backBtn.Click += (_, _) =>
        {
            _activeTab = "catalog";
            UpdateTabButtonStyles();
            ShowAllVendorsView();
        };
        sp.Children.Add(backBtn);

        var vNameTb = new TextBlock
        {
            Text = vendor.Name,
            FontSize = 15,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _primaryTexts.Add(vNameTb);
        sp.Children.Add(vNameTb);

        var mCountTb = new TextBlock
        {
            Text = Loc.F("{0} 款耳机", modelCount),
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center
        };
        _mutedTexts.Add(mCountTb);
        sp.Children.Add(mCountTb);

        return sp;
    }

    private void RenderSplitModelAndDetailView(
        Control leftHeader,
        IReadOnlyList<OpraProduct> models,
        bool showVendorPrefixOnRow,
        string emptyMessage,
        string? preferredModelName = null)
    {
        var splitGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,16,385")
        };

        var leftGrid = new Grid
        {
            RowDefinitions = new RowDefinitions("Auto,*")
        };
        Grid.SetRow(leftHeader, 0);
        leftGrid.Children.Add(leftHeader);

        var rowsStack = new StackPanel { Spacing = 5 };
        foreach (var prod in models)
        {
            rowsStack.Children.Add(CreateModelRow(prod, showVendorPrefixOnRow));
        }
        if (models.Count == 0)
        {
            var emptyTb = new TextBlock
            {
                Text = emptyMessage,
                FontSize = 13,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(6, 20, 6, 0)
            };
            _mutedTexts.Add(emptyTb);
            rowsStack.Children.Add(emptyTb);
        }

        var leftScroll = new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 0, 6, 12),
            Content = rowsStack
        };
        Grid.SetRow(leftScroll, 1);
        leftGrid.Children.Add(leftScroll);

        Grid.SetColumn(leftGrid, 0);
        splitGrid.Children.Add(leftGrid);

        Control detailCard = CreateDetailAndCurvePanel();
        Grid.SetColumn(detailCard, 2);
        splitGrid.Children.Add(detailCard);

        _contentHost.Children.Add(splitGrid);

        // Pick active model to display
        OpraProduct? toSelect = null;
        if (!string.IsNullOrWhiteSpace(preferredModelName))
        {
            toSelect = models.FirstOrDefault(m => string.Equals(m.Name, preferredModelName, StringComparison.OrdinalIgnoreCase))
                ?? models.FirstOrDefault(m => m.Name.Contains(preferredModelName, StringComparison.OrdinalIgnoreCase));
        }
        if (toSelect == null && _currentProduct != null && models.Any(m => m.Id == _currentProduct.Id))
        {
            toSelect = models.First(m => m.Id == _currentProduct.Id);
        }
        if (toSelect == null && models.Count > 0)
        {
            toSelect = models.FirstOrDefault(m => m.Eqs.Count > 0) ?? models[0];
        }

        if (toSelect != null)
        {
            SelectModel(toSelect);
            var matchedRow = _modelRows.FirstOrDefault(r => r.Product.Id == toSelect.Id).Row;
            if (matchedRow != null)
            {
                Dispatcher.UIThread.Post(() => matchedRow.BringIntoView(), DispatcherPriority.Loaded);
            }
        }

        ApplyThemePalette();
    }

    private Border CreateModelRow(OpraProduct prod, bool showVendorPrefix)
    {
        var row = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(9),
            Padding = new Thickness(12, 8, 12, 8),
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        _modelRows.Add((row, prod));

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto")
        };

        var leftSp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center
        };

        var iconBox = new Border
        {
            Width = 32,
            Height = 32,
            CornerRadius = new CornerRadius(7),
            Child = new FluentIcon
            {
                Kind = FluentIconKind.Headphones,
                IconSize = 15,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            }
        };
        _themedCards.Add(iconBox);
        leftSp.Children.Add(iconBox);

        var labelSp = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 1 };
        var titleTb = new TextBlock
        {
            Text = showVendorPrefix ? prod.DisplayName : prod.Name,
            FontSize = 13,
            FontWeight = FontWeight.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        _primaryTexts.Add(titleTb);
        labelSp.Children.Add(titleTb);

        if (!string.IsNullOrEmpty(prod.Subtype))
        {
            string subtypeCn = prod.Subtype switch
            {
                "in_ear" => Loc.T("入耳式"),
                "over_the_ear" or "over_ear" => Loc.T("头戴包耳式"),
                "on_ear" => Loc.T("贴耳式"),
                _ => prod.Subtype
            };
            var subTb = new TextBlock { Text = subtypeCn, FontSize = 10.5 };
            _mutedTexts.Add(subTb);
            labelSp.Children.Add(subTb);
        }

        leftSp.Children.Add(labelSp);
        Grid.SetColumn(leftSp, 0);
        grid.Children.Add(leftSp);

        var countBadge = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 2, 8, 2),
            Margin = new Thickness(8, 0, 8, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        _themedCards.Add(countBadge);
        var countText = new TextBlock
        {
            Text = Loc.F("{0} 个预设", prod.PresetCount),
            FontSize = 10.5
        };
        _subHeaderTexts.Add(countText);
        countBadge.Child = countText;
        Grid.SetColumn(countBadge, 1);
        grid.Children.Add(countBadge);

        var actionsSp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center
        };
        bool isFav = _favorites.Contains(prod.Id);
        var starTb = new TextBlock
        {
            Text = isFav ? "\u2605" : "\u2606",
            FontSize = 14,
            Foreground = isFav
                ? new SolidColorBrush(Color.FromRgb(234, 179, 8))
                : new SolidColorBrush(Color.FromRgb(148, 163, 184))
        };
        var starBtn = new Button
        {
            Padding = new Thickness(4, 2, 4, 2),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Content = starTb
        };
        starBtn.Click += (_, e) =>
        {
            e.Handled = true;
            ToggleFavorite(prod.Id);
            bool nowFav = _favorites.Contains(prod.Id);
            starTb.Text = nowFav ? "\u2605" : "\u2606";
            starTb.Foreground = nowFav
                ? new SolidColorBrush(Color.FromRgb(234, 179, 8))
                : new SolidColorBrush(Color.FromRgb(148, 163, 184));
            UpdateFavoritesAndRecentsBadges();
            RefreshDetailFavoriteStar();
        };
        actionsSp.Children.Add(starBtn);

        var chevTb = new TextBlock
        {
            Text = "\u203A",
            FontSize = 14,
            VerticalAlignment = VerticalAlignment.Center
        };
        _mutedTexts.Add(chevTb);
        actionsSp.Children.Add(chevTb);

        Grid.SetColumn(actionsSp, 2);
        grid.Children.Add(actionsSp);

        row.Child = grid;
        row.PointerPressed += (_, e) =>
        {
            if (e.GetCurrentPoint(row).Properties.IsLeftButtonPressed)
            {
                SelectModel(prod);
                ApplyThemePalette();
            }
        };

        return row;
    }

    private Control CreateDetailAndCurvePanel()
    {
        var panelBorder = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 14, 16, 14)
        };
        _detailPanelBorder = panelBorder;

        var mainGrid = new Grid();

        // Empty State
        _emptyDetailPanel = new Grid
        {
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        var emptySp = new StackPanel { Spacing = 10, HorizontalAlignment = HorizontalAlignment.Center };
        emptySp.Children.Add(new FluentIcon
        {
            Kind = FluentIconKind.Headphones,
            IconSize = 36,
            HorizontalAlignment = HorizontalAlignment.Center
        });
        var emptyTitle = new TextBlock
        {
            Text = Loc.T("未选择预设"),
            FontSize = 14,
            FontWeight = FontWeight.SemiBold,
            TextAlignment = TextAlignment.Center
        };
        _primaryTexts.Add(emptyTitle);
        var emptyDesc = new TextBlock
        {
            Text = Loc.T("从左侧选择耳机型号，查看并应用校正曲线。"),
            FontSize = 12,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap
        };
        _mutedTexts.Add(emptyDesc);
        emptySp.Children.Add(emptyTitle);
        emptySp.Children.Add(emptyDesc);
        _emptyDetailPanel.Children.Add(emptySp);
        mainGrid.Children.Add(_emptyDetailPanel);

        // Active Detail State
        _detailPanel = new Grid { IsVisible = false };
        var detailSp = new StackPanel { Spacing = 12, Margin = new Thickness(0, 0, 12, 8) };

        // 1. Header
        var headGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };
        var headTitleSp = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        _detailVendorTb = new TextBlock { Text = "Sennheiser", FontSize = 11.5 };
        _mutedTexts.Add(_detailVendorTb);
        _detailProductTb = new TextBlock
        {
            Text = "HD 650",
            FontSize = 16,
            FontWeight = FontWeight.Bold,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        _primaryTexts.Add(_detailProductTb);
        headTitleSp.Children.Add(_detailVendorTb);
        headTitleSp.Children.Add(_detailProductTb);
        Grid.SetColumn(headTitleSp, 0);
        headGrid.Children.Add(headTitleSp);

        var headActionsSp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };
        _btnApplyPreset = new Button
        {
            Content = Loc.T("应用"),
            Padding = new Thickness(14, 6, 14, 6),
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.FromRgb(99, 102, 241)),
            Foreground = Brushes.White,
            FontWeight = FontWeight.SemiBold,
            FontSize = 12,
            BorderThickness = new Thickness(0)
        };
        _btnApplyPreset.Click += (_, _) => ApplyCurrentPreset();
        headActionsSp.Children.Add(_btnApplyPreset);

        _favPresetStarTb = new TextBlock
        {
            Text = "\u2606",
            FontSize = 14,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center
        };
        _btnFavPreset = new Button
        {
            Width = 30,
            Height = 30,
            Padding = new Thickness(0),
            CornerRadius = new CornerRadius(15),
            BorderThickness = new Thickness(1),
            HorizontalContentAlignment = HorizontalAlignment.Center,
            VerticalContentAlignment = VerticalAlignment.Center,
            Content = _favPresetStarTb
        };
        _softButtons.Add(_btnFavPreset);
        _btnFavPreset.Click += (_, _) =>
        {
            if (_currentProduct != null)
            {
                ToggleFavorite(_currentProduct.Id);
                RefreshDetailFavoriteStar();
                UpdateFavoritesAndRecentsBadges();
                RefreshModelRowsFavoriteStars();
            }
        };
        headActionsSp.Children.Add(_btnFavPreset);

        Grid.SetColumn(headActionsSp, 1);
        headGrid.Children.Add(headActionsSp);
        detailSp.Children.Add(headGrid);

        // 2. EQ Frequency Response Curve
        var curveSec = new StackPanel { Spacing = 6 };
        var curveHeadGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var curveTitleTb = new TextBlock
        {
            Text = Loc.T("EQ 频率响应"),
            FontSize = 12,
            FontWeight = FontWeight.SemiBold
        };
        _subHeaderTexts.Add(curveTitleTb);
        curveHeadGrid.Children.Add(curveTitleTb);

        _curveAuthorTb = new TextBlock { Text = "Oratory1990", FontSize = 11 };
        _mutedTexts.Add(_curveAuthorTb);
        Grid.SetColumn(_curveAuthorTb, 1);
        curveHeadGrid.Children.Add(_curveAuthorTb);
        curveSec.Children.Add(curveHeadGrid);

        _curveCanvas = new HeadphoneCurveCanvas();
        _curveBorder = new Border
        {
            Height = 168,
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            ClipToBounds = true,
            Child = _curveCanvas
        };
        curveSec.Children.Add(_curveBorder);
        detailSp.Children.Add(curveSec);

        // 3. Correction Sources
        var srcSec = new StackPanel { Spacing = 6 };
        var srcHeadTb = new TextBlock
        {
            Text = Loc.T("校正来源"),
            FontSize = 12,
            FontWeight = FontWeight.SemiBold
        };
        _subHeaderTexts.Add(srcHeadTb);
        srcSec.Children.Add(srcHeadTb);
        _sourcesStack = new StackPanel { Spacing = 5 };
        srcSec.Children.Add(_sourcesStack);
        detailSp.Children.Add(srcSec);

        // 4. Calibration Mode
        var modeSec = new StackPanel { Spacing = 6 };
        var modeSwitchSp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _modeOriginalBtn = new Button
        {
            Content = Loc.T("作者原始曲线"),
            FontSize = 11.5,
            FontWeight = FontWeight.Medium,
            Padding = new Thickness(11, 5, 11, 5),
            CornerRadius = new CornerRadius(7),
            BorderThickness = new Thickness(1)
        };
        _modeOriginalBtn.Click += (_, _) => SetCalibrationMode("original");

        _modeListeningBtn = new Button
        {
            Content = Loc.T("听感调整"),
            FontSize = 11.5,
            FontWeight = FontWeight.Medium,
            Padding = new Thickness(11, 5, 11, 5),
            CornerRadius = new CornerRadius(7),
            BorderThickness = new Thickness(1)
        };
        _modeListeningBtn.Click += (_, _) => SetCalibrationMode("listening");

        modeSwitchSp.Children.Add(_modeOriginalBtn);
        modeSwitchSp.Children.Add(_modeListeningBtn);
        modeSec.Children.Add(modeSwitchSp);

        _modeDescTb = new TextBlock
        {
            Text = Loc.T("保留作者频段与前级。校正独立运行，可与个人 EQ 叠加。"),
            FontSize = 10.5,
            TextWrapping = TextWrapping.Wrap
        };
        _mutedTexts.Add(_modeDescTb);
        modeSec.Children.Add(_modeDescTb);
        detailSp.Children.Add(modeSec);

        // 5. Preamp Slider & Restore
        var preampSec = new StackPanel { Spacing = 4 };
        var preampHead = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto") };
        var preampLabel = new TextBlock
        {
            Text = Loc.T("前级"),
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _subHeaderTexts.Add(preampLabel);
        preampHead.Children.Add(preampLabel);

        _preampValueTb = new TextBlock
        {
            Text = "-6.4 dB",
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            Foreground = new SolidColorBrush(Color.FromRgb(99, 102, 241)),
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 8, 0)
        };
        Grid.SetColumn(_preampValueTb, 1);
        preampHead.Children.Add(_preampValueTb);

        _restorePreampBtn = new Button
        {
            Content = Loc.T("恢复默认"),
            FontSize = 10.5,
            Padding = new Thickness(8, 3, 8, 3),
            CornerRadius = new CornerRadius(5),
            BorderThickness = new Thickness(1)
        };
        _softButtons.Add(_restorePreampBtn);
        _restorePreampBtn.Click += (_, _) =>
        {
            if (_currentPreset == null) return;
            _userPreampDb = _currentPreset.PreampDb;
            _suppressUiEvents = true;
            try
            {
                if (_preampSlider != null) _preampSlider.Value = _userPreampDb.Value;
            }
            finally
            {
                _suppressUiEvents = false;
            }
            UpdatePreampDisplay();
        };
        Grid.SetColumn(_restorePreampBtn, 2);
        preampHead.Children.Add(_restorePreampBtn);
        preampSec.Children.Add(preampHead);

        _preampSlider = new Slider
        {
            Minimum = -15.0,
            Maximum = 6.0,
            TickFrequency = 0.1,
            IsSnapToTickEnabled = true,
            Value = -6.4
        };
        _preampSlider.ValueChanged += (_, e) =>
        {
            if (_suppressUiEvents) return;
            _userPreampDb = Math.Round(e.NewValue, 1);
            UpdatePreampDisplay();
        };
        preampSec.Children.Add(_preampSlider);
        detailSp.Children.Add(preampSec);

        // 6. Metrics & Bit-perfect Hint
        var metricsGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*") };
        var m1Sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        var m1Lbl = new TextBlock { Text = Loc.T("OPRA 滤波器:"), FontSize = 11 };
        _mutedTexts.Add(m1Lbl);
        _metricsFiltersTb = new TextBlock { Text = "6/6", FontSize = 11, FontWeight = FontWeight.SemiBold };
        _primaryTexts.Add(_metricsFiltersTb);
        m1Sp.Children.Add(m1Lbl);
        m1Sp.Children.Add(_metricsFiltersTb);
        Grid.SetColumn(m1Sp, 0);
        metricsGrid.Children.Add(m1Sp);

        var m2Sp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            HorizontalAlignment = HorizontalAlignment.Right
        };
        var m2Lbl = new TextBlock { Text = Loc.T("调整:"), FontSize = 11 };
        _mutedTexts.Add(m2Lbl);
        _metricsAdjustedTb = new TextBlock { Text = "0", FontSize = 11, FontWeight = FontWeight.SemiBold };
        _primaryTexts.Add(_metricsAdjustedTb);
        m2Sp.Children.Add(m2Lbl);
        m2Sp.Children.Add(_metricsAdjustedTb);
        Grid.SetColumn(m2Sp, 1);
        metricsGrid.Children.Add(m2Sp);
        detailSp.Children.Add(metricsGrid);

        var bpHintTb = new TextBlock
        {
            Text = Loc.T("开启后将使用 EQ，Bit-perfect 会暂停"),
            FontSize = 10.5,
            Margin = new Thickness(0, 2, 0, 0)
        };
        _mutedTexts.Add(bpHintTb);
        detailSp.Children.Add(bpHintTb);

        _detailPanel.Children.Add(new ScrollViewer
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Content = detailSp
        });
        mainGrid.Children.Add(_detailPanel);

        panelBorder.Child = mainGrid;
        return panelBorder;
    }

    // ============================================================
    // SELECTION & APPLY LOGIC
    // ============================================================

    private void SelectModel(OpraProduct prod)
    {
        _currentProduct = prod;
        UpdateBreadcrumbs();
        RefreshModelSelectionHighlight();

        if (_emptyDetailPanel != null) _emptyDetailPanel.IsVisible = false;
        if (_detailPanel != null) _detailPanel.IsVisible = true;
        if (_detailVendorTb != null) _detailVendorTb.Text = prod.VendorName;
        if (_detailProductTb != null) _detailProductTb.Text = prod.Name;

        RefreshDetailFavoriteStar();

        if (_sourcesStack != null)
        {
            _sourcesStack.Children.Clear();
            bool hasMatchingPreset = _currentPreset != null && prod.Eqs.Any(x => x.Id == _currentPreset.Id);
            if (!hasMatchingPreset) _currentPreset = null;

            for (int i = 0; i < prod.Eqs.Count; i++)
            {
                OpraHeadphonePreset eq = prod.Eqs[i];
                bool isSelected = hasMatchingPreset ? (_currentPreset?.Id == eq.Id) : (i == 0);
                if (isSelected) _currentPreset = eq;
                _sourcesStack.Children.Add(CreateSourcePresetRow(eq, isSelected));
            }
        }

        if (_currentPreset != null)
        {
            SelectPreset(_currentPreset);
        }
        else if (_curveCanvas != null)
        {
            _curveCanvas.SetCurve(null, _calibrationMode, null);
        }
    }

    private Button CreateSourcePresetRow(OpraHeadphonePreset eq, bool isSelected)
    {
        var btn = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(10, 7, 10, 7),
            CornerRadius = new CornerRadius(7),
            BorderThickness = new Thickness(1),
            Tag = eq
        };

        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var sp = new StackPanel { Spacing = 2 };
        sp.Children.Add(new TextBlock
        {
            Text = eq.MeasurementSource,
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        sp.Children.Add(new TextBlock
        {
            Text = Loc.F("{0} · {1} 个 OPRA 滤波器", eq.TargetCurve, eq.Filters.Count),
            FontSize = 10.5,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        Grid.SetColumn(sp, 0);
        g.Children.Add(sp);

        var check = new TextBlock
        {
            Text = "\u2713",
            FontSize = 12,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center,
            IsVisible = isSelected
        };
        Grid.SetColumn(check, 1);
        g.Children.Add(check);

        btn.Content = g;
        ApplySourcePresetRowStyle(btn, isSelected, IsDarkTheme);
        btn.Click += (_, _) => SelectPreset(eq);
        return btn;
    }

    private static void ApplySourcePresetRowStyle(Button btn, bool isSelected, bool isDark)
    {
        btn.Background = isSelected
            ? new SolidColorBrush(isDark ? Color.FromArgb(95, 99, 102, 241) : Color.FromRgb(238, 242, 255))
            : new SolidColorBrush(isDark ? Color.FromArgb(115, 30, 41, 59) : Color.FromArgb(225, 241, 245, 249));
        btn.BorderBrush = isSelected
            ? new SolidColorBrush(Color.FromRgb(129, 140, 248))
            : new SolidColorBrush(isDark ? Color.FromArgb(65, 255, 255, 255) : Color.FromRgb(226, 232, 240));

        var titleFg = isSelected
            ? new SolidColorBrush(isDark ? Color.FromRgb(199, 210, 254) : Color.FromRgb(79, 70, 229))
            : new SolidColorBrush(isDark ? Colors.White : Color.FromRgb(15, 23, 42));
        var subFg = new SolidColorBrush(isDark ? Color.FromRgb(203, 213, 225) : Color.FromRgb(100, 116, 139));
        var checkFg = new SolidColorBrush(isDark ? Color.FromRgb(199, 210, 254) : Color.FromRgb(79, 70, 229));

        if (btn.Content is Grid g)
        {
            if (g.Children.Count > 0 && g.Children[0] is StackPanel sp)
            {
                if (sp.Children.Count > 0 && sp.Children[0] is TextBlock t1) t1.Foreground = titleFg;
                if (sp.Children.Count > 1 && sp.Children[1] is TextBlock t2) t2.Foreground = subFg;
            }
            if (g.Children.Count > 1 && g.Children[1] is TextBlock check)
            {
                check.IsVisible = isSelected;
                check.Foreground = checkFg;
            }
        }
    }

    private void SelectPreset(OpraHeadphonePreset preset)
    {
        _currentPreset = preset;
        _userPreampDb = preset.PreampDb;

        if (_curveAuthorTb != null) _curveAuthorTb.Text = preset.MeasurementSource;

        _suppressUiEvents = true;
        try
        {
            if (_preampSlider != null) _preampSlider.Value = Math.Clamp(preset.PreampDb, -15.0, 6.0);
        }
        finally
        {
            _suppressUiEvents = false;
        }

        if (_metricsFiltersTb != null) _metricsFiltersTb.Text = $"{preset.Filters.Count}/{preset.Filters.Count}";
        UpdateAdjustedMetricsCount();
        UpdateSourcePresetRowsStyles(IsDarkTheme);
        UpdateApplyButtonState();
        UpdatePreampDisplay();
        UpdateCurveView();
    }

    private void ApplyCurrentPreset()
    {
        if (_currentPreset == null) return;

        bool isSame = _appliedPresetId == _currentPreset.Id;
        if (isSame && _isCalibrationEnabled)
        {
            ToggleCalibration(false);
            return;
        }

        _appliedPresetId = _currentPreset.Id;
        _isCalibrationEnabled = true;

        _vm?.ApplyHeadphoneCalibration(
            _currentPreset,
            _userPreampDb,
            enabled: true,
            listeningMode: _calibrationMode == "listening");

        _suppressUiEvents = true;
        try
        {
            _masterSwitch.IsChecked = true;
        }
        finally
        {
            _suppressUiEvents = false;
        }

        if (_currentProduct != null)
        {
            _recents.RemoveAll(id => string.Equals(id, _currentProduct.Id, StringComparison.OrdinalIgnoreCase));
            _recents.Insert(0, _currentProduct.Id);
            if (_recents.Count > 20) _recents.RemoveAt(_recents.Count - 1);
        }

        UpdateBannerWithPreset(_currentPreset);
        UpdateApplyButtonState();
        UpdateFavoritesAndRecentsBadges();
        SaveHeadphoneState();
    }

    private void ToggleCalibration(bool enabled)
    {
        _isCalibrationEnabled = enabled;

        if (_vm != null)
        {
            _vm.CalibrationEnabled = enabled;
        }

        _suppressUiEvents = true;
        try
        {
            if (_masterSwitch.IsChecked != enabled) _masterSwitch.IsChecked = enabled;
        }
        finally
        {
            _suppressUiEvents = false;
        }

        UpdateApplyButtonState();

        if (_currentPreset != null && _appliedPresetId == _currentPreset.Id)
        {
            UpdateBannerWithPreset(_currentPreset);
        }
        else
        {
            SyncBannerFromVmIfExternal();
        }

        SaveHeadphoneState();
    }

    private void SetCalibrationMode(string mode)
    {
        _calibrationMode = mode;
        UpdateCalibrationModeButtonStyles();
        UpdateAdjustedMetricsCount();
        UpdateCurveView();

        if (_isCalibrationEnabled && _currentPreset != null && _appliedPresetId == _currentPreset.Id)
        {
            _vm?.ApplyHeadphoneCalibration(
                _currentPreset,
                _userPreampDb,
                enabled: true,
                listeningMode: _calibrationMode == "listening");
        }
        SaveHeadphoneState();
    }

    private void UpdatePreampDisplay()
    {
        double p = _userPreampDb ?? (_currentPreset?.PreampDb ?? 0.0);
        if (_preampValueTb != null)
        {
            _preampValueTb.Text = $"{p:+0.0;-0.0;0.0} dB";
        }
        UpdateAdjustedMetricsCount();
        UpdateCurveView();

        if (_isCalibrationEnabled && _currentPreset != null && _appliedPresetId == _currentPreset.Id && _vm != null)
        {
            _vm.CalibrationPreampDb = p;
            UpdateBannerWithPreset(_currentPreset);
        }
    }

    private void UpdateAdjustedMetricsCount()
    {
        if (_metricsAdjustedTb == null || _currentPreset == null) return;
        int adjusted = 0;
        if (_calibrationMode == "listening")
        {
            adjusted += _currentPreset.Filters.Count(f => f.GainDb < -2.0 && f.FrequencyHz >= 500.0 && f.FrequencyHz <= 4000.0);
        }
        if (_userPreampDb.HasValue && Math.Abs(_userPreampDb.Value - _currentPreset.PreampDb) > 0.05)
        {
            adjusted++;
        }
        _metricsAdjustedTb.Text = adjusted.ToString(CultureInfo.InvariantCulture);
    }

    private void UpdateCurveView()
    {
        _curveCanvas?.SetCurve(_currentPreset, _calibrationMode, _userPreampDb);
    }

    private void UpdateBannerWithPreset(OpraHeadphonePreset preset)
    {
        _bannerTitleTb.Text = $"{preset.Brand} {preset.Model} ({preset.MeasurementSource})";
        double p = _userPreampDb ?? preset.PreampDb;
        _bannerSubtitleTb.Text = Loc.F("{0} · {1} 个滤波器 · 前级 {2:+0.0;-0.0;0.0} dB",
            preset.TargetCurve, preset.Filters.Count, p);
        _bannerStatsTb.Text = _isCalibrationEnabled
            ? Loc.T("校正已启用并在音频管道中生效")
            : Loc.T("校正已就绪 (已旁路)");
    }

    private void ToggleFavorite(string productId)
    {
        if (!_favorites.Add(productId))
        {
            _favorites.Remove(productId);
        }
        SaveHeadphoneState();
    }

    // ============================================================
    // SOURCE / TAB / BREADCRUMB NAVIGATION
    // ============================================================

    private void SwitchTab(string tab)
    {
        _activeTab = tab;
        if (!string.IsNullOrEmpty(_searchQuery))
        {
            _suppressUiEvents = true;
            try
            {
                _searchQuery = string.Empty;
                _searchBox.Text = string.Empty;
            }
            finally
            {
                _suppressUiEvents = false;
            }
        }
        UpdateTabButtonStyles();
        RefreshCurrentView();
    }

    private void SwitchSource(string source)
    {
        _activeSource = source;
        UpdateSourcePillStyles();
        RefreshCurrentView();
    }

    private void RefreshCurrentView()
    {
        if (!string.IsNullOrWhiteSpace(_searchQuery))
        {
            OnSearchChanged();
            return;
        }

        if (_activeTab == "catalog")
        {
            if (_currentVendor != null) ShowVendorModelsView(_currentVendor);
            else ShowAllVendorsView();
        }
        else if (_activeTab == "favorites")
        {
            ShowFavoritesListView();
        }
        else
        {
            ShowRecentListView();
        }
    }

    // ============================================================
    // THEME & STATE UPDATES
    // ============================================================

    private void ApplyThemePalette()
    {
        if (!_isBuilt) return;
        bool isDark = IsDarkTheme;

        var primaryFg = new SolidColorBrush(isDark ? Colors.White : Color.FromRgb(15, 23, 42));
        var subHeaderFg = new SolidColorBrush(isDark ? Color.FromRgb(226, 232, 240) : Color.FromRgb(51, 65, 85));
        var mutedFg = new SolidColorBrush(isDark ? Color.FromRgb(148, 163, 184) : Color.FromRgb(100, 116, 139));

        var rootBg = new SolidColorBrush(isDark ? Color.FromArgb(140, 12, 18, 32) : Color.FromArgb(150, 255, 255, 255));
        var rimBrush = new SolidColorBrush(isDark ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(190, 226, 232, 240));
        var cardBg = new SolidColorBrush(isDark ? Color.FromArgb(165, 30, 41, 59) : Color.FromArgb(205, 255, 255, 255));
        var softBg = new SolidColorBrush(isDark ? Color.FromArgb(135, 30, 41, 59) : Color.FromArgb(230, 241, 245, 249));
        var accentSoftBg = new SolidColorBrush(isDark ? Color.FromArgb(95, 99, 102, 241) : Color.FromRgb(238, 242, 255));
        var accentSoftFg = new SolidColorBrush(isDark ? Color.FromRgb(199, 210, 254) : Color.FromRgb(79, 70, 229));

        _rootSurface.Background = rootBg;
        _rootSurface.BorderBrush = rimBrush;

        _titleBadge.Background = accentSoftBg;
        _sourceContainer.Background = isDark ? new SolidColorBrush(Color.FromRgb(30, 41, 59)) : new SolidColorBrush(Color.FromRgb(241, 245, 249));
        _sourceContainer.BorderBrush = rimBrush;

        _searchBox.Background = isDark ? new SolidColorBrush(Color.FromArgb(150, 30, 41, 59)) : new SolidColorBrush(Color.FromArgb(215, 255, 255, 255));
        _searchBox.BorderBrush = rimBrush;
        _searchBox.Foreground = primaryFg;

        _refreshBtn.Background = softBg;
        _refreshBtn.BorderBrush = rimBrush;
        _refreshBtn.Foreground = mutedFg;

        _importAutoEqBtn.Background = softBg;
        _importAutoEqBtn.BorderBrush = rimBrush;
        _importAutoEqBtn.Foreground = primaryFg;

        _bannerBorder.Background = isDark ? new SolidColorBrush(Color.FromArgb(165, 30, 41, 59)) : new SolidColorBrush(Color.FromArgb(195, 255, 255, 255));
        _bannerBorder.BorderBrush = rimBrush;
        _bannerIconBox.Background = isDark ? new SolidColorBrush(Color.FromRgb(49, 46, 129)) : new SolidColorBrush(Color.FromRgb(241, 245, 249));

        _tabFavoritesBadge.Background = accentSoftBg;
        _tabFavoritesCountTb.Foreground = accentSoftFg;
        _tabRecentBadge.Background = accentSoftBg;
        _tabRecentCountTb.Foreground = accentSoftFg;

        foreach (var tb in _rootPrimaryTexts) tb.Foreground = primaryFg;
        foreach (var tb in _rootSubHeaderTexts) tb.Foreground = subHeaderFg;
        foreach (var tb in _rootMutedTexts) tb.Foreground = mutedFg;
        foreach (var tb in _primaryTexts) tb.Foreground = primaryFg;
        foreach (var tb in _subHeaderTexts) tb.Foreground = subHeaderFg;
        foreach (var tb in _mutedTexts) tb.Foreground = mutedFg;
        _chevron1.Foreground = mutedFg;
        _chevron2.Foreground = mutedFg;

        foreach (var card in _vendorCards)
        {
            card.Background = new SolidColorBrush(isDark ? Color.FromArgb(155, 30, 41, 59) : Color.FromArgb(185, 255, 255, 255));
            card.BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(80, 255, 255, 255) : Color.FromArgb(215, 226, 232, 240));
        }

        foreach (var tc in _themedCards)
        {
            tc.Background = softBg;
            tc.BorderBrush = rimBrush;
        }

        foreach (var ctrl in _softButtons)
        {
            if (ctrl is Button b)
            {
                b.Background = softBg;
                b.BorderBrush = rimBrush;
                b.Foreground = primaryFg;
            }
        }

        RefreshModelSelectionHighlight();

        if (_detailPanelBorder != null)
        {
            _detailPanelBorder.Background = cardBg;
            _detailPanelBorder.BorderBrush = rimBrush;
        }
        if (_curveBorder != null)
        {
            _curveBorder.Background = isDark
                ? new SolidColorBrush(Color.FromArgb(175, 15, 23, 42))
                : new SolidColorBrush(Color.FromRgb(248, 250, 252));
            _curveBorder.BorderBrush = rimBrush;
        }
        _curveCanvas?.SetDarkTheme(isDark);

        if (_preampValueTb != null)
        {
            _preampValueTb.Foreground = accentSoftFg;
        }

        UpdateSourcePillStyles();
        UpdateBreadcrumbs();
        UpdateTabButtonStyles();
        UpdateCalibrationModeButtonStyles();
        UpdateSourcePresetRowsStyles(isDark);
        UpdateApplyButtonState();
    }

    private void RefreshModelSelectionHighlight()
    {
        bool isDark = IsDarkTheme;
        foreach (var (row, prod) in _modelRows)
        {
            bool isSelected = _currentProduct != null && string.Equals(prod.Id, _currentProduct.Id, StringComparison.OrdinalIgnoreCase);
            row.Background = isSelected
                ? new SolidColorBrush(isDark ? Color.FromArgb(135, 49, 46, 129) : Color.FromRgb(238, 242, 255))
                : new SolidColorBrush(isDark ? Color.FromArgb(145, 30, 41, 59) : Color.FromArgb(200, 255, 255, 255));
            row.BorderBrush = isSelected
                ? new SolidColorBrush(Color.FromRgb(129, 140, 248))
                : new SolidColorBrush(isDark ? Color.FromArgb(65, 255, 255, 255) : Color.FromArgb(205, 226, 232, 240));
        }
    }

    private void RefreshDetailFavoriteStar()
    {
        if (_favPresetStarTb == null || _currentProduct == null) return;
        bool isFav = _favorites.Contains(_currentProduct.Id);
        _favPresetStarTb.Text = isFav ? "\u2605" : "\u2606";
        _favPresetStarTb.Foreground = isFav
            ? new SolidColorBrush(Color.FromRgb(234, 179, 8))
            : new SolidColorBrush(Color.FromRgb(148, 163, 184));
    }

    private void RefreshModelRowsFavoriteStars()
    {
        foreach (var (row, prod) in _modelRows)
        {
            if (row.Child is Grid g && g.Children.Count > 2 && g.Children[2] is StackPanel sp &&
                sp.Children.Count > 0 && sp.Children[0] is Button btn && btn.Content is TextBlock star)
            {
                bool fav = _favorites.Contains(prod.Id);
                star.Text = fav ? "\u2605" : "\u2606";
                star.Foreground = fav
                    ? new SolidColorBrush(Color.FromRgb(234, 179, 8))
                    : new SolidColorBrush(Color.FromRgb(148, 163, 184));
            }
        }
    }

    private void UpdateSourcePillStyles()
    {
        bool isOpra = _activeSource == "opra";
        bool isDark = IsDarkTheme;
        var mutedFg = new SolidColorBrush(isDark ? Color.FromRgb(148, 163, 184) : Color.FromRgb(100, 116, 139));
        var activeBg = new SolidColorBrush(Color.FromRgb(79, 70, 229));

        _btnSourceOpra.Background = isOpra ? activeBg : Brushes.Transparent;
        _btnSourceOpra.Foreground = isOpra ? Brushes.White : mutedFg;

        _btnSourceAutoEq.Background = !isOpra ? activeBg : Brushes.Transparent;
        _btnSourceAutoEq.Foreground = !isOpra ? Brushes.White : mutedFg;
    }

    private void UpdateBreadcrumbs()
    {
        bool isDark = IsDarkTheme;
        bool inVendor = _currentVendor != null;
        bool inModel = _currentProduct != null;
        var activeFg = new SolidColorBrush(isDark ? Color.FromRgb(147, 197, 253) : Color.FromRgb(37, 99, 235));
        var mutedFg = new SolidColorBrush(isDark ? Color.FromRgb(148, 163, 184) : Color.FromRgb(100, 116, 139));

        ApplyBreadcrumbButtonStyle(_btnBreadcrumbVendor, true, activeFg, mutedFg);
        ApplyBreadcrumbButtonStyle(_btnBreadcrumbModel, inVendor, activeFg, mutedFg);
        ApplyBreadcrumbButtonStyle(_btnBreadcrumbSource, inModel, activeFg, mutedFg);
    }

    private static void ApplyBreadcrumbButtonStyle(Button btn, bool active, IBrush activeFg, IBrush mutedFg)
    {
        btn.Foreground = active ? activeFg : mutedFg;
        btn.FontWeight = active ? FontWeight.SemiBold : FontWeight.Normal;
    }

    private void UpdateTabButtonStyles()
    {
        bool isDark = IsDarkTheme;
        ApplyTabStyle(_btnTabCatalog, _activeTab == "catalog", isDark);
        ApplyTabStyle(_btnTabFavorites, _activeTab == "favorites", isDark);
        ApplyTabStyle(_btnTabRecent, _activeTab == "recent", isDark);
    }

    private static void ApplyTabStyle(Button btn, bool active, bool isDark)
    {
        btn.Background = active
            ? new SolidColorBrush(isDark ? Color.FromArgb(75, 99, 102, 241) : Color.FromRgb(238, 242, 255))
            : Brushes.Transparent;
        btn.Foreground = active
            ? new SolidColorBrush(isDark ? Color.FromRgb(224, 231, 255) : Color.FromRgb(79, 70, 229))
            : new SolidColorBrush(isDark ? Color.FromRgb(148, 163, 184) : Color.FromRgb(100, 116, 139));
        btn.FontWeight = active ? FontWeight.SemiBold : FontWeight.Normal;
    }

    private void UpdateCalibrationModeButtonStyles()
    {
        if (_modeOriginalBtn == null || _modeListeningBtn == null) return;
        bool isDark = IsDarkTheme;
        bool isOrig = _calibrationMode == "original";

        var activeBg = new SolidColorBrush(Color.FromRgb(99, 102, 241));
        var activeBorder = new SolidColorBrush(Color.FromRgb(129, 140, 248));
        var inactiveBg = new SolidColorBrush(isDark ? Color.FromArgb(115, 30, 41, 59) : Color.FromRgb(241, 245, 249));
        var inactiveBorder = new SolidColorBrush(isDark ? Color.FromArgb(70, 255, 255, 255) : Color.FromRgb(226, 232, 240));
        var inactiveFg = new SolidColorBrush(isDark ? Color.FromRgb(226, 232, 240) : Color.FromRgb(71, 85, 105));

        _modeOriginalBtn.Background = isOrig ? activeBg : inactiveBg;
        _modeOriginalBtn.BorderBrush = isOrig ? activeBorder : inactiveBorder;
        _modeOriginalBtn.Foreground = isOrig ? Brushes.White : inactiveFg;

        _modeListeningBtn.Background = !isOrig ? activeBg : inactiveBg;
        _modeListeningBtn.BorderBrush = !isOrig ? activeBorder : inactiveBorder;
        _modeListeningBtn.Foreground = !isOrig ? Brushes.White : inactiveFg;

        if (_modeDescTb != null)
        {
            _modeDescTb.Text = isOrig
                ? Loc.T("保留作者频段与前级。校正独立运行，可与个人 EQ 叠加。")
                : Loc.T("可选调整：减轻宽中频下切、收回部分提升并重算前级，偏离作者曲线。");
        }
    }

    private void UpdateSourcePresetRowsStyles(bool isDark)
    {
        if (_sourcesStack == null) return;
        foreach (Control child in _sourcesStack.Children)
        {
            if (child is Button btn && btn.Tag is OpraHeadphonePreset eq)
            {
                bool isSelected = _currentPreset != null && string.Equals(_currentPreset.Id, eq.Id, StringComparison.OrdinalIgnoreCase);
                ApplySourcePresetRowStyle(btn, isSelected, isDark);
            }
        }
    }

    private void UpdateApplyButtonState()
    {
        if (_btnApplyPreset == null) return;
        bool isApplied = _currentPreset != null && string.Equals(_appliedPresetId, _currentPreset.Id, StringComparison.OrdinalIgnoreCase);
        if (isApplied && _isCalibrationEnabled)
        {
            _btnApplyPreset.Content = Loc.T("已应用 (点击关闭)");
            _btnApplyPreset.Background = new SolidColorBrush(Color.FromRgb(22, 163, 74));
        }
        else if (isApplied)
        {
            _btnApplyPreset.Content = Loc.T("开启校正");
            _btnApplyPreset.Background = new SolidColorBrush(Color.FromRgb(99, 102, 241));
        }
        else
        {
            _btnApplyPreset.Content = Loc.T("应用");
            _btnApplyPreset.Background = new SolidColorBrush(Color.FromRgb(99, 102, 241));
        }
    }

    private void UpdateFavoritesAndRecentsBadges()
    {
        _tabFavoritesCountTb.Text = _favorites.Count.ToString(CultureInfo.InvariantCulture);
        _tabFavoritesBadge.IsVisible = _favorites.Count > 0;

        _tabRecentCountTb.Text = _recents.Count.ToString(CultureInfo.InvariantCulture);
        _tabRecentBadge.IsVisible = _recents.Count > 0;
    }

    private void ClearDynamicContentReferences()
    {
        _vendorCards.Clear();
        _modelRows.Clear();
        _themedCards.Clear();
        _primaryTexts.Clear();
        _subHeaderTexts.Clear();
        _mutedTexts.Clear();
        _softButtons.Clear();
        _emptyDetailPanel = null;
        _detailPanel = null;
        _detailPanelBorder = null;
        _detailVendorTb = null;
        _detailProductTb = null;
        _btnApplyPreset = null;
        _btnFavPreset = null;
        _favPresetStarTb = null;
        _curveAuthorTb = null;
        _curveBorder = null;
        _curveCanvas = null;
        _sourcesStack = null;
        _modeOriginalBtn = null;
        _modeListeningBtn = null;
        _modeDescTb = null;
        _preampValueTb = null;
        _restorePreampBtn = null;
        _preampSlider = null;
        _metricsFiltersTb = null;
        _metricsAdjustedTb = null;
        _contentHost.Children.Clear();
    }

    // ============================================================
    // CONTROL FACTORIES
    // ============================================================

    private static Button CreatePillToggleButton(string text) => new()
    {
        Content = text,
        FontSize = 11.5,
        FontWeight = FontWeight.SemiBold,
        Padding = new Thickness(14, 4, 14, 4),
        CornerRadius = new CornerRadius(14),
        BorderThickness = new Thickness(0)
    };

    private static Button CreateBreadcrumbButton(string glyph, string text, bool useFluentHeadphoneIcon = false)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5 };
        if (useFluentHeadphoneIcon)
        {
            sp.Children.Add(new FluentIcon { Kind = FluentIconKind.Headphones, IconSize = 12, VerticalAlignment = VerticalAlignment.Center });
        }
        else
        {
            sp.Children.Add(new TextBlock { Text = glyph, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });
        }
        sp.Children.Add(new TextBlock { Text = text, FontSize = 12, VerticalAlignment = VerticalAlignment.Center });

        return new Button
        {
            Padding = new Thickness(7, 4, 7, 4),
            CornerRadius = new CornerRadius(6),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Content = sp
        };
    }

    private static Button CreateCategoryTabButton(
        string glyph,
        string text,
        out Border badgeBorder,
        out TextBlock badgeCountTb)
    {
        badgeCountTb = new TextBlock
        {
            Text = "0",
            FontSize = 10.5,
            FontWeight = FontWeight.SemiBold
        };
        badgeBorder = new Border
        {
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(6, 1, 6, 1),
            IsVisible = false,
            Child = badgeCountTb
        };

        var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        sp.Children.Add(new TextBlock { Text = glyph, FontSize = 13, VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(new TextBlock { Text = text, FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center });
        sp.Children.Add(badgeBorder);

        return new Button
        {
            Padding = new Thickness(12, 6, 12, 6),
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(0),
            Content = sp
        };
    }

    // ============================================================
    // STATE PERSISTENCE
    // ============================================================

    private static string StateFilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FurinaPlayer",
        "headphone_correction_state.json");

    private void LoadHeadphoneState()
    {
        _recents.Clear();
        _recents.Add("sennheiser::hd_650");
        _recents.Add("moondrop::blessing2");

        try
        {
            if (!File.Exists(StateFilePath)) return;
            string json = File.ReadAllText(StateFilePath);
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (root.TryGetProperty("appliedPresetId", out var ap)) _appliedPresetId = ap.GetString();
            if (root.TryGetProperty("enabled", out var en)) _isCalibrationEnabled = en.GetBoolean();
            if (root.TryGetProperty("mode", out var m)) _calibrationMode = m.GetString() ?? "original";
            if (root.TryGetProperty("customPreamp", out var cp) && cp.ValueKind == JsonValueKind.Number)
            {
                _userPreampDb = cp.GetDouble();
            }

            if (root.TryGetProperty("favorites", out var favs) && favs.ValueKind == JsonValueKind.Array)
            {
                _favorites.Clear();
                foreach (var f in favs.EnumerateArray())
                {
                    string? s = f.GetString();
                    if (!string.IsNullOrEmpty(s)) _favorites.Add(s);
                }
            }

            if (root.TryGetProperty("recents", out var recs) && recs.ValueKind == JsonValueKind.Array)
            {
                _recents.Clear();
                foreach (var r in recs.EnumerateArray())
                {
                    string? s = r.GetString();
                    if (!string.IsNullOrEmpty(s)) _recents.Add(s);
                }
            }
        }
        catch
        {
            // Ignore malformed state files
        }
    }

    private void SaveHeadphoneState()
    {
        try
        {
            string? dir = Path.GetDirectoryName(StateFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            var payload = new
            {
                appliedPresetId = _appliedPresetId,
                enabled = _isCalibrationEnabled,
                mode = _calibrationMode,
                customPreamp = _userPreampDb,
                favorites = _favorites.ToList(),
                recents = _recents.ToList()
            };
            string json = JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(StateFilePath, json);
        }
        catch
        {
            // Best-effort persistence
        }
    }

    // ============================================================
    // EQ FREQUENCY RESPONSE CURVE CANVAS
    // ============================================================

    private sealed class HeadphoneCurveCanvas : Control
    {
        private OpraHeadphonePreset? _preset;
        private string _mode = "original";
        private double? _customPreamp;
        private bool _isDark;
        private readonly List<FurinaPlayerBiquadFilter> _filters = new();

        public void SetDarkTheme(bool isDark)
        {
            if (_isDark == isDark) return;
            _isDark = isDark;
            InvalidateVisual();
        }

        public void SetCurve(OpraHeadphonePreset? preset, string mode, double? customPreamp)
        {
            _preset = preset;
            _mode = mode;
            _customPreamp = customPreamp;
            _filters.Clear();

            if (preset != null)
            {
                foreach (var f in preset.Filters)
                {
                    var filter = new FurinaPlayerBiquadFilter
                    {
                        FilterType = f.Type,
                        FrequencyHz = f.FrequencyHz,
                        GainDb = f.GainDb,
                        Q = f.Q,
                        Enabled = true
                    };
                    filter.UpdateCoefficients(48000.0);
                    _filters.Add(filter);
                }
            }

            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            base.Render(context);
            double w = Bounds.Width;
            double h = Bounds.Height;
            if (w <= 20 || h <= 20) return;

            bool isDark = _isDark;
            double padLeft = 18;
            double padRight = 44;
            double padTop = 12;
            double padBottom = 22;
            double plotW = Math.Max(1.0, w - padLeft - padRight);
            double plotH = Math.Max(1.0, h - padTop - padBottom);

            double logMin = Math.Log10(20.0);
            double logMax = Math.Log10(20000.0);

            var gridPen = new Pen(new SolidColorBrush(isDark ? Color.FromArgb(30, 255, 255, 255) : Color.FromRgb(226, 232, 240)), 1.0);
            var zeroPen = new Pen(new SolidColorBrush(isDark ? Color.FromArgb(80, 255, 255, 255) : Color.FromRgb(203, 213, 225)), 1.2);
            var labelBrush = new SolidColorBrush(isDark ? Color.FromRgb(148, 163, 184) : Color.FromRgb(100, 116, 139));

            int[] freqs = { 20, 64, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };
            string[] freqLabels = { "20", "64", "125", "250", "500", "1k", "2k", "4k", "8k", "16k" };
            for (int i = 0; i < freqs.Length; i++)
            {
                double normX = (Math.Log10(freqs[i]) - logMin) / (logMax - logMin);
                double x = padLeft + normX * plotW;
                context.DrawLine(gridPen, new Point(x, padTop), new Point(x, padTop + plotH));

                var ft = new FormattedText(
                    freqLabels[i],
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    Typeface.Default,
                    9.5,
                    labelBrush);
                context.DrawText(ft, new Point(x - ft.Width * 0.5, padTop + plotH + 4));
            }

            int[] gains = { 12, 6, 0, -6, -12 };
            foreach (int g in gains)
            {
                double normY = (18.0 - g) / 36.0;
                double y = padTop + normY * plotH;
                context.DrawLine(g == 0 ? zeroPen : gridPen, new Point(padLeft, y), new Point(padLeft + plotW, y));

                var ft = new FormattedText(
                    $"{g:+0;-0;0} dB",
                    CultureInfo.InvariantCulture,
                    FlowDirection.LeftToRight,
                    Typeface.Default,
                    9.5,
                    labelBrush);
                context.DrawText(ft, new Point(padLeft + plotW + 6, y - ft.Height * 0.5));
            }

            if (_preset == null || _filters.Count == 0) return;

            double origPreamp = _preset.PreampDb;
            double effPreamp = _customPreamp ?? origPreamp;

            const int points = 96;
            var curvePts = new Point[points];
            var origPts = new Point[points];

            for (int i = 0; i < points; i++)
            {
                double freq = 20.0 * Math.Pow(1000.0, (double)i / (points - 1));
                double normX = (Math.Log10(freq) - logMin) / (logMax - logMin);
                double x = padLeft + normX * plotW;

                double origResp = origPreamp;
                foreach (var f in _filters) origResp += f.CalculateResponseDb(freq, 48000.0);
                origResp = Math.Clamp(origResp, -18.0, 18.0);
                origPts[i] = new Point(x, padTop + ((18.0 - origResp) / 36.0) * plotH);

                double curResp = effPreamp;
                if (_mode == "listening")
                {
                    foreach (var f in _filters)
                    {
                        double r = f.CalculateResponseDb(freq, 48000.0);
                        if (r < -2.0 && freq >= 500.0 && freq <= 4000.0) r *= 0.65;
                        curResp += r;
                    }
                }
                else
                {
                    foreach (var f in _filters) curResp += f.CalculateResponseDb(freq, 48000.0);
                }
                curResp = Math.Clamp(curResp, -18.0, 18.0);
                curvePts[i] = new Point(x, padTop + ((18.0 - curResp) / 36.0) * plotH);
            }

            bool showOrigComparison = _mode == "listening" ||
                (_customPreamp.HasValue && Math.Abs(_customPreamp.Value - origPreamp) > 0.05);

            if (showOrigComparison)
            {
                var origGeom = new StreamGeometry();
                using (var ctx = origGeom.Open())
                {
                    ctx.BeginFigure(origPts[0], isFilled: false);
                    for (int i = 1; i < points; i++) ctx.LineTo(origPts[i]);
                    ctx.EndFigure(false);
                }

                var dashedPen = new Pen(
                    new SolidColorBrush(Color.FromArgb(isDark ? (byte)195 : (byte)170, 148, 163, 184)),
                    1.5,
                    new DashStyle(new[] { 4.0, 3.0 }, 0));
                context.DrawGeometry(null, dashedPen, origGeom);
            }

            double zeroY = padTop + 0.5 * plotH;
            var fillGeom = new StreamGeometry();
            using (var ctx = fillGeom.Open())
            {
                ctx.BeginFigure(new Point(curvePts[0].X, zeroY), isFilled: true);
                for (int i = 0; i < points; i++) ctx.LineTo(curvePts[i]);
                ctx.LineTo(new Point(curvePts[points - 1].X, zeroY));
                ctx.EndFigure(true);
            }

            context.DrawGeometry(
                new SolidColorBrush(isDark ? Color.FromArgb(62, 129, 140, 248) : Color.FromArgb(38, 99, 102, 241)),
                null,
                fillGeom);

            var strokeGeom = new StreamGeometry();
            using (var ctx = strokeGeom.Open())
            {
                ctx.BeginFigure(curvePts[0], isFilled: false);
                for (int i = 1; i < points; i++) ctx.LineTo(curvePts[i]);
                ctx.EndFigure(false);
            }

            var curveColor = isDark ? Color.FromRgb(129, 140, 248) : Color.FromRgb(99, 102, 241);
            context.DrawGeometry(null, new Pen(new SolidColorBrush(curveColor), 2.4, lineCap: PenLineCap.Round), strokeGeom);
        }
    }
}
