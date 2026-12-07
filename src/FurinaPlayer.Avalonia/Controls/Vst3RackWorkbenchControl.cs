using System;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Avalonia.ViewModels;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// VST3 机架 / 插件管理器工作台控件，1:1 对齐 WinUI 3 DspPage.Vst3Rack 布局与交互。
/// 支持扫描目录管理、实时 5 节点宿主信号链遥测、搜索与状态筛选、编号插件槽位列表及原生 GUI 悬浮窗口。
/// </summary>
public sealed class Vst3RackWorkbenchControl : UserControl
{
    private DspViewModel? _vm;
    private int _filterMode; // 0=全部插件, 1=已启用
    private string _searchQuery = string.Empty;

    // Header
    private Border _headerIconBox = null!;
    private PathIcon _headerIcon = null!;
    private TextBlock _headerTitleText = null!;
    private TextBlock _headerSubtitleText = null!;
    private Button _btnTopScan = null!;
    private PathIcon _topScanIcon = null!;
    private TextBlock _topScanText = null!;
    private Button _btnTopLoad = null!;
    private PathIcon _topLoadIcon = null!;
    private TextBlock _topLoadText = null!;

    // Hero signal chain card
    private Border _heroCard = null!;
    private TextBlock _heroTitleText = null!;
    private Border _heroSpecBadge = null!;
    private TextBlock _heroSpecBadgeText = null!;
    private TextBlock _heroStatusText = null!;

    private Border _node1Box = null!;
    private PathIcon _node1Icon = null!;
    private TextBlock _node1Title = null!;
    private TextBlock _node1Sub = null!;
    private Border _node2Box = null!;
    private PathIcon _node2Icon = null!;
    private TextBlock _node2Title = null!;
    private TextBlock _node2Sub = null!;
    private Border _node3Box = null!;
    private PathIcon _node3Icon = null!;
    private TextBlock _node3Title = null!;
    private TextBlock _node3Sub = null!;
    private Border _node4Box = null!;
    private PathIcon _node4Icon = null!;
    private TextBlock _node4Title = null!;
    private TextBlock _node4Sub = null!;
    private Border _node5Box = null!;
    private PathIcon _node5Icon = null!;
    private TextBlock _node5Title = null!;
    private TextBlock _node5Sub = null!;
    private readonly PathIcon[] _chainArrows = new PathIcon[4];

    private Border _heroDivider = null!;
    private TextBlock _activeLabelText = null!;
    private TextBlock _activePluginNameText = null!;
    private Border _activeStatePill = null!;
    private TextBlock _activeStatePillText = null!;
    private TextBlock _activeMetaText = null!;
    private TextBlock _activePathText = null!;

    private Button _btnHeroOpenGui = null!;
    private PathIcon _heroOpenGuiIcon = null!;
    private TextBlock _heroOpenGuiText = null!;
    private Button _btnHeroBypass = null!;
    private PathIcon _heroBypassIcon = null!;
    private TextBlock _heroBypassText = null!;
    private Button _btnHeroUnloadAll = null!;
    private PathIcon _heroUnloadAllIcon = null!;
    private TextBlock _heroUnloadAllText = null!;

    // Left: Scan folder manager
    private Border _folderCard = null!;
    private TextBlock _folderTitleText = null!;
    private TextBlock _folderSubtitleText = null!;
    private Border _folderCountPill = null!;
    private TextBlock _folderCountText = null!;
    private Button _btnScanNow = null!;
    private PathIcon _scanNowIcon = null!;
    private TextBlock _scanNowText = null!;
    private Button _btnAddFolder = null!;
    private PathIcon _addFolderIcon = null!;
    private TextBlock _addFolderText = null!;
    private Button _btnRestoreFolders = null!;
    private TextBlock _restoreFoldersText = null!;
    private Border _folderDivider = null!;
    private StackPanel _foldersHost = null!;

    // Right: Plugin rack & search
    private Border _rackCard = null!;
    private TextBox _searchBox = null!;
    private Button _btnFilterAll = null!;
    private TextBlock _filterAllText = null!;
    private Button _btnFilterEnabled = null!;
    private TextBlock _filterEnabledText = null!;
    private TextBlock _rackCountText = null!;
    private Border _rackDivider = null!;
    private StackPanel _pluginsHost = null!;

    // Theme palette
    private bool _isLight;
    private IBrush _cardBg = Brushes.Transparent;
    private IBrush _cardBorder = Brushes.Transparent;
    private IBrush _subSurfaceBg = Brushes.Transparent;
    private IBrush _subSurfaceBorder = Brushes.Transparent;
    private IBrush _dividerBrush = Brushes.Transparent;
    private IBrush _primaryText = Brushes.White;
    private IBrush _secondaryText = Brushes.Gray;
    private IBrush _mutedText = Brushes.Gray;
    private IBrush _accentSolid = Brushes.Blue;
    private IBrush _accentSoftBg = Brushes.Transparent;
    private IBrush _accentSoftBorder = Brushes.Transparent;
    private IBrush _accentSoftText = Brushes.Blue;
    private IBrush _successSolid = Brushes.Green;
    private IBrush _successSoftBg = Brushes.Transparent;
    private IBrush _successSoftBorder = Brushes.Transparent;
    private IBrush _successSoftText = Brushes.Green;
    private IBrush _warnSolid = Brushes.Orange;
    private IBrush _warnSoftBg = Brushes.Transparent;
    private IBrush _warnSoftBorder = Brushes.Transparent;
    private IBrush _warnSoftText = Brushes.Orange;
    private IBrush _dangerSoftBg = Brushes.Transparent;
    private IBrush _dangerSoftBorder = Brushes.Transparent;
    private IBrush _dangerText = Brushes.Red;
    private IBrush _neutralBtnBg = Brushes.Transparent;
    private IBrush _neutralBtnBorder = Brushes.Transparent;
    private IBrush _pillInactiveBg = Brushes.Transparent;
    private IBrush _pillInactiveBorder = Brushes.Transparent;
    private IBrush _inputBg = Brushes.Transparent;
    private IBrush _inputBorder = Brushes.Transparent;

    public event Action? ScanRequested;
    public event Action? LoadFileRequested;
    public event Action? AddFolderRequested;

    public Vst3RackWorkbenchControl()
    {
        BuildUi();
        ApplyThemePalette();
        RefreshAll();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThemeService.ThemeChanged += OnThemeChanged;
        ApplyThemePalette();
        RefreshAll();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        ThemeService.ThemeChanged -= OnThemeChanged;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnThemeChanged(string _)
    {
        ApplyThemePalette();
        RefreshAll();
    }

    public void BindViewModel(DspViewModel? vm)
    {
        if (ReferenceEquals(_vm, vm))
        {
            RefreshAll();
            return;
        }

        if (_vm != null)
        {
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm.Vst3RackStateSynced -= OnRackStateSynced;
            _vm.Vst3Plugins.CollectionChanged -= OnVst3CollectionChanged;
            _vm.Vst3Folders.CollectionChanged -= OnVst3CollectionChanged;
        }

        _vm = vm;

        if (_vm != null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            _vm.Vst3RackStateSynced += OnRackStateSynced;
            _vm.Vst3Plugins.CollectionChanged += OnVst3CollectionChanged;
            _vm.Vst3Folders.CollectionChanged += OnVst3CollectionChanged;
        }

        RefreshAll();
    }

    public void RefreshVisuals()
    {
        ApplyThemePalette();
        RefreshAll();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(DspViewModel.Vst3StatusText)
            or nameof(DspViewModel.IsScanningVst3)
            or nameof(DspViewModel.SelectedVst3Plugin)
            or nameof(DspViewModel.IsVst3Selected))
        {
            RefreshAll();
        }
    }

    private void OnRackStateSynced() => RefreshAll();

    private void OnVst3CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e) => RefreshAll();

    private void BuildUi()
    {
        var root = new StackPanel { Spacing = 14 };

        // =========================================================================
        // Row 0: Header Bar
        // =========================================================================
        var headerGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto") };

        _headerIconBox = new Border
        {
            Width = 40,
            Height = 40,
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Margin = new Thickness(0, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        _headerIcon = CreateIcon("M6,4 H18 A2,2 0 0 1 20,6 V18 A2,2 0 0 1 18,20 H6 A2,2 0 0 1 4,18 V6 A2,2 0 0 1 6,4 Z M9,9 H11 V15 H9 Z M13,9 H15 V15 H13 Z", 18);
        _headerIconBox.Child = _headerIcon;
        Grid.SetColumn(_headerIconBox, 0);
        headerGrid.Children.Add(_headerIconBox);

        var titleStack = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        _headerTitleText = new TextBlock
        {
            Text = Loc.T("VST3 机架 / 插件管理器"),
            FontSize = 20,
            FontWeight = FontWeight.Bold
        };
        _headerSubtitleText = new TextBlock
        {
            Text = Loc.T("Steinberg VST3 64位原生宿主 · 支持实时音频流宿主渲染与原生插件 GUI 窗口交互"),
            FontSize = 12,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        titleStack.Children.Add(_headerTitleText);
        titleStack.Children.Add(_headerSubtitleText);
        Grid.SetColumn(titleStack, 1);
        headerGrid.Children.Add(titleStack);

        var headerActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };

        _btnTopScan = MakeActionButton(
            "M15.5,14 H14.71 L14.43,13.73 A6.5,6.5 0 1 0 13.73,14.43 L14,14.71 V15.5 L19,20.49 L20.49,19 L15.5,14 Z M9.5,14 A4.5,4.5 0 1 1 14,9.5 A4.5,4.5 0 0 1 9.5,14 Z",
            Loc.T("扫描目录"),
            new Thickness(14, 8),
            out _topScanIcon,
            out _topScanText);
        _btnTopScan.Click += (_, _) => ScanRequested?.Invoke();

        _btnTopLoad = MakeActionButton(
            "M19,13 H13 V19 H11 V13 H5 V11 H11 V5 H13 V11 H19 V13 Z",
            Loc.T("加载 .vst3 文件"),
            new Thickness(14, 8),
            out _topLoadIcon,
            out _topLoadText);
        _btnTopLoad.Click += (_, _) => LoadFileRequested?.Invoke();

        headerActions.Children.Add(_btnTopScan);
        headerActions.Children.Add(_btnTopLoad);
        Grid.SetColumn(headerActions, 2);
        headerGrid.Children.Add(headerActions);

        root.Children.Add(headerGrid);

        // =========================================================================
        // Row 1: Hero Signal Chain & Active Telemetry Card
        // =========================================================================
        _heroCard = new Border
        {
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(20, 16)
        };
        var heroStack = new StackPanel { Spacing = 14 };

        // Hero header row
        var heroHeader = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto") };
        _heroTitleText = new TextBlock
        {
            Text = Loc.T("实时 VST3 宿主信号链路 (Active VST3 Signal Chain)"),
            FontSize = 13.5,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(_heroTitleText, 0);
        heroHeader.Children.Add(_heroTitleText);

        _heroSpecBadge = new Border
        {
            CornerRadius = new CornerRadius(999),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(9, 2),
            Margin = new Thickness(10, 0, 12, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        _heroSpecBadgeText = new TextBlock
        {
            Text = "Steinberg IAudioProcessor / IEditController / IPlugView",
            FontSize = 11,
            FontWeight = FontWeight.SemiBold
        };
        _heroSpecBadge.Child = _heroSpecBadgeText;
        Grid.SetColumn(_heroSpecBadge, 1);
        heroHeader.Children.Add(_heroSpecBadge);

        _heroStatusText = new TextBlock
        {
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Right,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        Grid.SetColumn(_heroStatusText, 3);
        heroHeader.Children.Add(_heroStatusText);
        heroStack.Children.Add(heroHeader);

        // 5-Node Signal Flow Diagram
        var flowGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,*,Auto,*,Auto,*,Auto,*") };
        (_node1Box, _node1Icon, _node1Title, _node1Sub) = CreateChainNode(
            "M12,3 V13.55 A4,4 0 1 0 14,17 V7 H18 V3 H12 Z",
            Loc.T("音频解码输入"),
            "44100 Hz / Stereo");
        Grid.SetColumn(_node1Box, 0);
        flowGrid.Children.Add(_node1Box);

        _chainArrows[0] = CreateChevronIcon();
        Grid.SetColumn(_chainArrows[0], 1);
        flowGrid.Children.Add(_chainArrows[0]);

        (_node2Box, _node2Icon, _node2Title, _node2Sub) = CreateChainNode(
            "M3,17 V19 H9 V17 H3 Z M3,5 V7 H13 V5 H3 Z M13,21 V19 H21 V17 H13 V15 H11 V21 H13 Z M7,9 V11 H3 V13 H7 V15 H9 V9 H7 Z M21,13 V11 H11 V13 H21 Z M15,9 H17 V7 H21 V5 H17 V3 H15 V9 Z",
            Loc.T("FurinaPlayer DSP 前级链路"),
            Loc.T("EQ / 压缩 / 空间处理"));
        Grid.SetColumn(_node2Box, 2);
        flowGrid.Children.Add(_node2Box);

        _chainArrows[1] = CreateChevronIcon();
        Grid.SetColumn(_chainArrows[1], 3);
        flowGrid.Children.Add(_chainArrows[1]);

        (_node3Box, _node3Icon, _node3Title, _node3Sub) = CreateChainNode(
            "M6,4 H18 A2,2 0 0 1 20,6 V18 A2,2 0 0 1 18,20 H6 A2,2 0 0 1 4,18 V6 A2,2 0 0 1 6,4 Z M9,9 H11 V15 H9 Z M13,9 H15 V15 H13 Z",
            Loc.T("VST3 原生宿主插槽"),
            Loc.T("Active Slot (直通待命)"));
        Grid.SetColumn(_node3Box, 4);
        flowGrid.Children.Add(_node3Box);

        _chainArrows[2] = CreateChevronIcon();
        Grid.SetColumn(_chainArrows[2], 5);
        flowGrid.Children.Add(_chainArrows[2]);

        (_node4Box, _node4Icon, _node4Title, _node4Sub) = CreateChainNode(
            "M4,6 H20 V16 H4 Z M2,18 H22 V20 H2 Z",
            Loc.T("原生 GUI 编辑器"),
            Loc.T("点击 [界面] 随时唤起"));
        Grid.SetColumn(_node4Box, 6);
        flowGrid.Children.Add(_node4Box);

        _chainArrows[3] = CreateChevronIcon();
        Grid.SetColumn(_chainArrows[3], 7);
        flowGrid.Children.Add(_chainArrows[3]);

        (_node5Box, _node5Icon, _node5Title, _node5Sub) = CreateChainNode(
            "M12,2 L4,5 V11.09 C4,16.14 7.41,20.85 12,22 C16.59,20.85 20,16.14 20,11.09 V5 L12,2 Z",
            Loc.T("安全限幅输出"),
            Loc.T("防削波直通音频设备"));
        Grid.SetColumn(_node5Box, 8);
        flowGrid.Children.Add(_node5Box);

        heroStack.Children.Add(flowGrid);

        _heroDivider = new Border { Height = 1 };
        heroStack.Children.Add(_heroDivider);

        // Active telemetry & quick actions
        var telemetryGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var telemetryLeft = new StackPanel { Spacing = 4, Margin = new Thickness(0, 0, 16, 0) };

        var nameRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _activeLabelText = new TextBlock
        {
            Text = Loc.T("当前挂载插件："),
            FontSize = 12,
            VerticalAlignment = VerticalAlignment.Center
        };
        _activePluginNameText = new TextBlock
        {
            Text = Loc.T("未启用插件 (直通模式)"),
            FontSize = 16,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        _activeStatePill = new Border
        {
            CornerRadius = new CornerRadius(999),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 2),
            VerticalAlignment = VerticalAlignment.Center
        };
        _activeStatePillText = new TextBlock
        {
            Text = Loc.T("待命 (直通)"),
            FontSize = 11,
            FontWeight = FontWeight.SemiBold
        };
        _activeStatePill.Child = _activeStatePillText;
        nameRow.Children.Add(_activeLabelText);
        nameRow.Children.Add(_activePluginNameText);
        nameRow.Children.Add(_activeStatePill);
        telemetryLeft.Children.Add(nameRow);

        _activeMetaText = new TextBlock
        {
            FontSize = 11.5,
            TextWrapping = TextWrapping.Wrap
        };
        telemetryLeft.Children.Add(_activeMetaText);

        _activePathText = new TextBlock
        {
            FontSize = 11,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        telemetryLeft.Children.Add(_activePathText);

        Grid.SetColumn(telemetryLeft, 0);
        telemetryGrid.Children.Add(telemetryLeft);

        var telemetryActions = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            VerticalAlignment = VerticalAlignment.Center
        };

        _btnHeroOpenGui = MakeActionButton(
            "M4,6 H20 V16 H4 Z M2,18 H22 V20 H2 Z",
            Loc.T("打开选中/活动插件原生界面"),
            new Thickness(13, 8),
            out _heroOpenGuiIcon,
            out _heroOpenGuiText);
        _btnHeroOpenGui.Click += (_, _) => _vm?.OpenVst3EditorForPlugin(null);

        _btnHeroBypass = MakeActionButton(
            "M8,5 V19 H11 V5 H8 Z M13,5 V19 H16 V5 H13 Z",
            Loc.T("旁通当前插件"),
            new Thickness(12, 8),
            out _heroBypassIcon,
            out _heroBypassText);
        _btnHeroBypass.Click += (_, _) => _vm?.ToggleActiveVst3Bypass();

        _btnHeroUnloadAll = MakeActionButton(
            "M6,6 H18 V18 H6 Z",
            Loc.T("全部停用 (卸载宿主)"),
            new Thickness(12, 8),
            out _heroUnloadAllIcon,
            out _heroUnloadAllText);
        _btnHeroUnloadAll.Click += (_, _) => _vm?.UnloadAllVst3Plugins();

        telemetryActions.Children.Add(_btnHeroOpenGui);
        telemetryActions.Children.Add(_btnHeroBypass);
        telemetryActions.Children.Add(_btnHeroUnloadAll);
        Grid.SetColumn(telemetryActions, 1);
        telemetryGrid.Children.Add(telemetryActions);

        heroStack.Children.Add(telemetryGrid);
        _heroCard.Child = heroStack;
        root.Children.Add(_heroCard);

        // =========================================================================
        // Row 2: Two-column Main Content (Left: Scan Folder Manager, Right: Plugin Rack)
        // =========================================================================
        var mainGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("330,16,*") };

        // Left Card: Scan Folder Management
        _folderCard = new Border
        {
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16),
            VerticalAlignment = VerticalAlignment.Top
        };
        var folderStack = new StackPanel { Spacing = 12 };

        var folderHeader = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var folderTitleStack = new StackPanel { Spacing = 2 };
        _folderTitleText = new TextBlock
        {
            Text = Loc.T("扫描目录管理"),
            FontSize = 14.5,
            FontWeight = FontWeight.Bold
        };
        _folderSubtitleText = new TextBlock
        {
            Text = Loc.T("管理 VST3 插件搜索目录（无高度截断）"),
            FontSize = 11.5
        };
        folderTitleStack.Children.Add(_folderTitleText);
        folderTitleStack.Children.Add(_folderSubtitleText);
        Grid.SetColumn(folderTitleStack, 0);
        folderHeader.Children.Add(folderTitleStack);

        _folderCountPill = new Border
        {
            CornerRadius = new CornerRadius(999),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(9, 3),
            VerticalAlignment = VerticalAlignment.Center
        };
        _folderCountText = new TextBlock
        {
            FontSize = 11,
            FontWeight = FontWeight.SemiBold
        };
        _folderCountPill.Child = _folderCountText;
        Grid.SetColumn(_folderCountPill, 1);
        folderHeader.Children.Add(_folderCountPill);
        folderStack.Children.Add(folderHeader);

        _btnScanNow = MakeActionButton(
            "M13,2 L4,14 H11 L10,22 L20,10 H13 L13,2 Z",
            Loc.T("立即扫描全部目录"),
            new Thickness(14, 9),
            out _scanNowIcon,
            out _scanNowText);
        _btnScanNow.HorizontalAlignment = HorizontalAlignment.Stretch;
        _btnScanNow.HorizontalContentAlignment = HorizontalAlignment.Center;
        _btnScanNow.Click += (_, _) => ScanRequested?.Invoke();
        folderStack.Children.Add(_btnScanNow);

        var folderActionRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,8,*") };
        _btnAddFolder = MakeActionButton(
            "M10,4 H4 C2.89,4 2,4.89 2,6 V18 A2,2 0 0 0 4,20 H20 A2,2 0 0 0 22,18 V8 C22,6.89 21.1,6 20,6 H12 L10,4 Z",
            Loc.T("添加扫描目录"),
            new Thickness(8, 7),
            out _addFolderIcon,
            out _addFolderText);
        _btnAddFolder.HorizontalAlignment = HorizontalAlignment.Stretch;
        _btnAddFolder.HorizontalContentAlignment = HorizontalAlignment.Center;
        _btnAddFolder.Click += (_, _) => AddFolderRequested?.Invoke();
        Grid.SetColumn(_btnAddFolder, 0);
        folderActionRow.Children.Add(_btnAddFolder);

        _btnRestoreFolders = new Button
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(8, 7),
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Cursor = new Cursor(StandardCursorType.Hand)
        };
        _restoreFoldersText = new TextBlock
        {
            Text = Loc.T("恢复默认目录"),
            FontSize = 12,
            FontWeight = FontWeight.SemiBold
        };
        _btnRestoreFolders.Content = _restoreFoldersText;
        _btnRestoreFolders.Click += (_, _) => _vm?.RestoreDefaultVst3Folders();
        Grid.SetColumn(_btnRestoreFolders, 2);
        folderActionRow.Children.Add(_btnRestoreFolders);
        folderStack.Children.Add(folderActionRow);

        _folderDivider = new Border { Height = 1 };
        folderStack.Children.Add(_folderDivider);

        _foldersHost = new StackPanel { Spacing = 8 };
        folderStack.Children.Add(_foldersHost);

        _folderCard.Child = folderStack;
        Grid.SetColumn(_folderCard, 0);
        mainGrid.Children.Add(_folderCard);

        // Right Card: Plugin Rack & Search
        _rackCard = new Border
        {
            CornerRadius = new CornerRadius(14),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(16),
            VerticalAlignment = VerticalAlignment.Top
        };
        var rackStack = new StackPanel { Spacing = 12 };

        var filterGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto,Auto") };

        _searchBox = new TextBox
        {
            Watermark = Loc.T("搜索插件名称、厂商 (如 Insight, Melodyne, FabFilter, iZotope)..."),
            CornerRadius = new CornerRadius(8),
            FontSize = 12.5,
            Padding = new Thickness(11, 7),
            Margin = new Thickness(0, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
        _searchBox.TextChanged += (_, _) =>
        {
            _searchQuery = _searchBox.Text?.Trim() ?? string.Empty;
            RefreshPluginList();
        };
        Grid.SetColumn(_searchBox, 0);
        filterGrid.Children.Add(_searchBox);

        _btnFilterAll = new Button
        {
            CornerRadius = new CornerRadius(999),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 6),
            Margin = new Thickness(0, 0, 6, 0),
            Cursor = new Cursor(StandardCursorType.Hand),
            VerticalAlignment = VerticalAlignment.Center
        };
        _filterAllText = new TextBlock { FontSize = 11.5, FontWeight = FontWeight.SemiBold };
        _btnFilterAll.Content = _filterAllText;
        _btnFilterAll.Click += (_, _) =>
        {
            _filterMode = 0;
            UpdateFilterPillVisuals();
            RefreshPluginList();
        };
        Grid.SetColumn(_btnFilterAll, 1);
        filterGrid.Children.Add(_btnFilterAll);

        _btnFilterEnabled = new Button
        {
            CornerRadius = new CornerRadius(999),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(12, 6),
            Margin = new Thickness(0, 0, 10, 0),
            Cursor = new Cursor(StandardCursorType.Hand),
            VerticalAlignment = VerticalAlignment.Center
        };
        _filterEnabledText = new TextBlock { FontSize = 11.5, FontWeight = FontWeight.SemiBold };
        _btnFilterEnabled.Content = _filterEnabledText;
        _btnFilterEnabled.Click += (_, _) =>
        {
            _filterMode = 1;
            UpdateFilterPillVisuals();
            RefreshPluginList();
        };
        Grid.SetColumn(_btnFilterEnabled, 2);
        filterGrid.Children.Add(_btnFilterEnabled);

        _rackCountText = new TextBlock
        {
            FontSize = 11.5,
            VerticalAlignment = VerticalAlignment.Center
        };
        Grid.SetColumn(_rackCountText, 3);
        filterGrid.Children.Add(_rackCountText);

        rackStack.Children.Add(filterGrid);

        _rackDivider = new Border { Height = 1 };
        rackStack.Children.Add(_rackDivider);

        _pluginsHost = new StackPanel { Spacing = 8 };
        rackStack.Children.Add(_pluginsHost);

        _rackCard.Child = rackStack;
        Grid.SetColumn(_rackCard, 2);
        mainGrid.Children.Add(_rackCard);

        root.Children.Add(mainGrid);
        Content = root;
    }

    private (Border Box, PathIcon Icon, TextBlock Title, TextBlock Sub) CreateChainNode(
        string iconData, string title, string sub)
    {
        var box = new Border
        {
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 8)
        };
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        var icon = CreateIcon(iconData, 15);
        icon.Margin = new Thickness(0, 0, 8, 0);
        icon.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(icon, 0);
        row.Children.Add(icon);

        var textStack = new StackPanel { Spacing = 1, VerticalAlignment = VerticalAlignment.Center };
        var titleTb = new TextBlock
        {
            Text = title,
            FontSize = 12,
            FontWeight = FontWeight.Bold,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        var subTb = new TextBlock
        {
            Text = sub,
            FontSize = 10.5,
            TextTrimming = TextTrimming.CharacterEllipsis
        };
        textStack.Children.Add(titleTb);
        textStack.Children.Add(subTb);
        Grid.SetColumn(textStack, 1);
        row.Children.Add(textStack);

        box.Child = row;
        return (box, icon, titleTb, subTb);
    }

    private PathIcon CreateChevronIcon()
    {
        return new PathIcon
        {
            Data = Geometry.Parse("M8.59,16.58 L13.17,12 L8.59,7.41 L10,6 L16,12 L10,18 L8.59,16.58 Z"),
            Width = 11,
            Height = 11,
            Margin = new Thickness(4, 0),
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private static PathIcon CreateIcon(string pathData, double size)
    {
        return new PathIcon
        {
            Data = Geometry.Parse(pathData),
            Width = size,
            Height = size,
            VerticalAlignment = VerticalAlignment.Center
        };
    }

    private static Button MakeActionButton(
        string iconData,
        string label,
        Thickness padding,
        out PathIcon icon,
        out TextBlock text)
    {
        icon = CreateIcon(iconData, 13);
        text = new TextBlock
        {
            Text = label,
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        var row = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Center
        };
        row.Children.Add(icon);
        row.Children.Add(text);

        return new Button
        {
            CornerRadius = new CornerRadius(8),
            BorderThickness = new Thickness(1),
            Padding = padding,
            Cursor = new Cursor(StandardCursorType.Hand),
            Content = row
        };
    }

    private void ApplyThemePalette()
    {
        _isLight = string.Equals(ThemeService.CurrentThemeMode, ThemeService.WhiteAcrylicMode, StringComparison.OrdinalIgnoreCase);

        if (_isLight)
        {
            _cardBg = Brush.Parse("#DDF7FAFF");
            _cardBorder = Brush.Parse("#D0DCE8F7");
            _subSurfaceBg = Brush.Parse("#EBF3FAFF");
            _subSurfaceBorder = Brush.Parse("#CBD5E1");
            _dividerBrush = Brush.Parse("#DCE5F0");
            _primaryText = Brush.Parse("#0F172A");
            _secondaryText = Brush.Parse("#475569");
            _mutedText = Brush.Parse("#64748B");
            _accentSolid = Brush.Parse("#4F46E5");
            _accentSoftBg = Brush.Parse("#EEF2FF");
            _accentSoftBorder = Brush.Parse("#C7D2FE");
            _accentSoftText = Brush.Parse("#4338CA");
            _successSolid = Brush.Parse("#10B981");
            _successSoftBg = Brush.Parse("#ECFDF5");
            _successSoftBorder = Brush.Parse("#A7F3D0");
            _successSoftText = Brush.Parse("#047857");
            _warnSolid = Brush.Parse("#F59E0B");
            _warnSoftBg = Brush.Parse("#FFFBEB");
            _warnSoftBorder = Brush.Parse("#FDE68A");
            _warnSoftText = Brush.Parse("#B45309");
            _dangerSoftBg = Brush.Parse("#FEF2F2");
            _dangerSoftBorder = Brush.Parse("#FECACA");
            _dangerText = Brush.Parse("#DC2626");
            _neutralBtnBg = Brush.Parse("#FFFFFFFF");
            _neutralBtnBorder = Brush.Parse("#CBD5E1");
            _pillInactiveBg = Brush.Parse("#F1F5F9");
            _pillInactiveBorder = Brush.Parse("#CBD5E1");
            _inputBg = Brush.Parse("#FFFFFFFF");
            _inputBorder = Brush.Parse("#CBD5E1");
        }
        else
        {
            _cardBg = Brush.Parse("#CC182032");
            _cardBorder = Brush.Parse("#33FFFFFF");
            _subSurfaceBg = Brush.Parse("#80222B42");
            _subSurfaceBorder = Brush.Parse("#29FFFFFF");
            _dividerBrush = Brush.Parse("#22FFFFFF");
            _primaryText = Brush.Parse("#F1F5F9");
            _secondaryText = Brush.Parse("#CBD5E1");
            _mutedText = Brush.Parse("#94A3B8");
            _accentSolid = Brush.Parse("#6366F1");
            _accentSoftBg = Brush.Parse("#2B345E");
            _accentSoftBorder = Brush.Parse("#4F46E5");
            _accentSoftText = Brush.Parse("#C7D2FE");
            _successSolid = Brush.Parse("#10B981");
            _successSoftBg = Brush.Parse("#16382E");
            _successSoftBorder = Brush.Parse("#059669");
            _successSoftText = Brush.Parse("#6EE7B7");
            _warnSolid = Brush.Parse("#F59E0B");
            _warnSoftBg = Brush.Parse("#3A2C16");
            _warnSoftBorder = Brush.Parse("#D97706");
            _warnSoftText = Brush.Parse("#FCD34D");
            _dangerSoftBg = Brush.Parse("#3B1C22");
            _dangerSoftBorder = Brush.Parse("#991B1B");
            _dangerText = Brush.Parse("#FCA5A5");
            _neutralBtnBg = Brush.Parse("#263047");
            _neutralBtnBorder = Brush.Parse("#3B4766");
            _pillInactiveBg = Brush.Parse("#20293F");
            _pillInactiveBorder = Brush.Parse("#364261");
            _inputBg = Brush.Parse("#1A2236");
            _inputBorder = Brush.Parse("#364261");
        }

        // Static frame colors
        _headerIconBox.Background = _accentSoftBg;
        _headerIconBox.BorderBrush = _accentSoftBorder;
        _headerIcon.Foreground = _accentSoftText;
        _headerTitleText.Foreground = _primaryText;
        _headerSubtitleText.Foreground = _mutedText;

        _btnTopScan.Background = _neutralBtnBg;
        _btnTopScan.BorderBrush = _neutralBtnBorder;
        _topScanIcon.Foreground = _secondaryText;
        _topScanText.Foreground = _primaryText;

        _btnTopLoad.Background = _accentSolid;
        _btnTopLoad.BorderBrush = _accentSolid;
        _topLoadIcon.Foreground = Brushes.White;
        _topLoadText.Foreground = Brushes.White;

        _heroCard.Background = _cardBg;
        _heroCard.BorderBrush = _cardBorder;
        _heroTitleText.Foreground = _primaryText;
        _heroSpecBadge.Background = _accentSoftBg;
        _heroSpecBadge.BorderBrush = _accentSoftBorder;
        _heroSpecBadgeText.Foreground = _accentSoftText;
        _heroStatusText.Foreground = _mutedText;
        _heroDivider.Background = _dividerBrush;

        foreach (var arrow in _chainArrows)
        {
            arrow.Foreground = _mutedText;
        }

        _activeLabelText.Foreground = _mutedText;
        _activePluginNameText.Foreground = _primaryText;
        _activeMetaText.Foreground = _secondaryText;
        _activePathText.Foreground = _mutedText;

        _btnHeroOpenGui.Background = _accentSolid;
        _btnHeroOpenGui.BorderBrush = _accentSolid;
        _heroOpenGuiIcon.Foreground = Brushes.White;
        _heroOpenGuiText.Foreground = Brushes.White;

        _btnHeroBypass.Background = _neutralBtnBg;
        _btnHeroBypass.BorderBrush = _neutralBtnBorder;
        _heroBypassIcon.Foreground = _secondaryText;
        _heroBypassText.Foreground = _primaryText;

        _btnHeroUnloadAll.Background = _dangerSoftBg;
        _btnHeroUnloadAll.BorderBrush = _dangerSoftBorder;
        _heroUnloadAllIcon.Foreground = _dangerText;
        _heroUnloadAllText.Foreground = _dangerText;

        _folderCard.Background = _cardBg;
        _folderCard.BorderBrush = _cardBorder;
        _folderTitleText.Foreground = _primaryText;
        _folderSubtitleText.Foreground = _mutedText;
        _folderCountPill.Background = _accentSoftBg;
        _folderCountPill.BorderBrush = _accentSoftBorder;
        _folderCountText.Foreground = _accentSoftText;
        _folderDivider.Background = _dividerBrush;

        _btnScanNow.Background = _accentSolid;
        _btnScanNow.BorderBrush = _accentSolid;
        _scanNowIcon.Foreground = Brushes.White;
        _scanNowText.Foreground = Brushes.White;

        _btnAddFolder.Background = _neutralBtnBg;
        _btnAddFolder.BorderBrush = _neutralBtnBorder;
        _addFolderIcon.Foreground = _warnSolid;
        _addFolderText.Foreground = _primaryText;

        _btnRestoreFolders.Background = _neutralBtnBg;
        _btnRestoreFolders.BorderBrush = _neutralBtnBorder;
        _restoreFoldersText.Foreground = _secondaryText;

        _rackCard.Background = _cardBg;
        _rackCard.BorderBrush = _cardBorder;
        _searchBox.Background = _inputBg;
        _searchBox.BorderBrush = _inputBorder;
        _searchBox.Foreground = _primaryText;
        _rackCountText.Foreground = _mutedText;
        _rackDivider.Background = _dividerBrush;

        UpdateFilterPillVisuals();
    }

    private void UpdateFilterPillVisuals()
    {
        bool allSelected = _filterMode == 0;
        _btnFilterAll.Background = allSelected ? _accentSoftBg : _pillInactiveBg;
        _btnFilterAll.BorderBrush = allSelected ? _accentSoftBorder : _pillInactiveBorder;
        _filterAllText.Foreground = allSelected ? _accentSoftText : _secondaryText;

        _btnFilterEnabled.Background = !allSelected ? _accentSoftBg : _pillInactiveBg;
        _btnFilterEnabled.BorderBrush = !allSelected ? _accentSoftBorder : _pillInactiveBorder;
        _filterEnabledText.Foreground = !allSelected ? _accentSoftText : _secondaryText;
    }

    private void RefreshAll()
    {
        RefreshHeroTelemetry();
        RefreshFolderList();
        RefreshPluginList();
    }

    private void RefreshHeroTelemetry()
    {
        int sr = _vm?.EngineSampleRate ?? 44100;
        _heroStatusText.Text = _vm?.Vst3StatusText ?? Loc.T("Steinberg VST3 64位原生宿主就绪 · 扫描目录或加载 .vst3 插件即可实时渲染与交互");

        // Static flow nodes
        ApplyChainNodeStyle(_node1Box, _node1Icon, _node1Title, _node1Sub, _subSurfaceBg, _subSurfaceBorder, _accentSoftText, _primaryText, _mutedText);
        _node1Sub.Text = $"{sr} Hz / Stereo";

        ApplyChainNodeStyle(_node2Box, _node2Icon, _node2Title, _node2Sub, _subSurfaceBg, _subSurfaceBorder, _accentSoftText, _primaryText, _mutedText);
        ApplyChainNodeStyle(_node5Box, _node5Icon, _node5Title, _node5Sub, _subSurfaceBg, _subSurfaceBorder, _accentSoftText, _primaryText, _mutedText);

        var enabledPlugins = _vm?.Vst3Plugins.Where(p => p.Enabled).ToList()
            ?? new System.Collections.Generic.List<Vst3PluginItemViewModel>();
        var activePlugins = enabledPlugins.Where(p => !p.Bypass).ToList();
        int bypassedCount = enabledPlugins.Count - activePlugins.Count;

        string? editorPath = _vm?.ActiveVst3EditorPluginPath;
        bool hasEditorOpen = !string.IsNullOrEmpty(editorPath);

        if (activePlugins.Count > 1)
        {
            ApplyChainNodeStyle(_node3Box, _node3Icon, _node3Title, _node3Sub, _successSoftBg, _successSoftBorder, _successSoftText, _primaryText, _successSoftText);
            _node3Sub.Text = $"串联 {activePlugins.Count} 个插件 ({Loc.T("实时处理")})";

            _activePluginNameText.Text = string.Join(" → ", activePlugins.Select(p => p.Name));
            _activeStatePill.Background = _successSoftBg;
            _activeStatePill.BorderBrush = _successSoftBorder;
            _activeStatePillText.Foreground = _successSoftText;
            _activeStatePillText.Text = $"{Loc.T("实时运行中")} ({activePlugins.Count})";
            _heroBypassText.Text = Loc.T("全部旁通");

            string selectedName = _vm?.SelectedVst3Plugin?.Name ?? activePlugins[0].Name;
            _activeMetaText.Text = $"已串联 {activePlugins.Count} 个插件（已旁通 {bypassedCount} 个）   |   当前选中：{selectedName}   |   {Loc.T("采样率与声道：")}{sr} Hz / Stereo";
            _activePathText.Text = $"处理链顺序：{string.Join(" → ", activePlugins.Select(p => p.Name))}";
            _btnHeroBypass.IsEnabled = true;
            _btnHeroUnloadAll.IsEnabled = true;
        }
        else if (enabledPlugins.Count > 0)
        {
            Vst3PluginItemViewModel displayPlugin = activePlugins.FirstOrDefault() ?? enabledPlugins[0];
            bool allBypassed = activePlugins.Count == 0;

            if (allBypassed)
            {
                ApplyChainNodeStyle(_node3Box, _node3Icon, _node3Title, _node3Sub, _warnSoftBg, _warnSoftBorder, _warnSoftText, _primaryText, _warnSoftText);
                _node3Sub.Text = enabledPlugins.Count > 1
                    ? $"已旁通 {enabledPlugins.Count} 个插件"
                    : $"{displayPlugin.Name} ({Loc.T("已旁通")})";

                _activePluginNameText.Text = enabledPlugins.Count > 1
                    ? string.Join(" → ", enabledPlugins.Select(p => p.Name))
                    : displayPlugin.Name;
                _activeStatePill.Background = _warnSoftBg;
                _activeStatePill.BorderBrush = _warnSoftBorder;
                _activeStatePillText.Foreground = _warnSoftText;
                _activeStatePillText.Text = enabledPlugins.Count > 1
                    ? $"{Loc.T("已旁通 (Bypass)")} ({enabledPlugins.Count})"
                    : Loc.T("已旁通 (Bypass)");
                _heroBypassText.Text = Loc.T("恢复插件处理");
            }
            else
            {
                ApplyChainNodeStyle(_node3Box, _node3Icon, _node3Title, _node3Sub, _successSoftBg, _successSoftBorder, _successSoftText, _primaryText, _successSoftText);
                _node3Sub.Text = $"{displayPlugin.Name} ({Loc.T("实时处理")})";

                _activePluginNameText.Text = displayPlugin.Name;
                _activeStatePill.Background = _successSoftBg;
                _activeStatePill.BorderBrush = _successSoftBorder;
                _activeStatePillText.Foreground = _successSoftText;
                _activeStatePillText.Text = Loc.T("实时运行中");
                _heroBypassText.Text = Loc.T("旁通当前插件");
            }

            string vendor = string.IsNullOrWhiteSpace(displayPlugin.Vendor) ? "--" : displayPlugin.Vendor;
            string version = string.IsNullOrWhiteSpace(displayPlugin.Version) ? "--" : displayPlugin.Version;
            string hostState = allBypassed ? Loc.T("已旁通") : Loc.T("实时运行中");
            _activeMetaText.Text = $"{Loc.T("厂商 (Vendor)：")}{vendor}   |   {Loc.T("版本 (Version)：")}{version}   |   {Loc.T("宿主状态 (Host)：")}{hostState}   |   {Loc.T("采样率与声道：")}{sr} Hz / Stereo";
            _activePathText.Text = $"{Loc.T("插件路径：")}{displayPlugin.Path}";
            _btnHeroBypass.IsEnabled = true;
            _btnHeroUnloadAll.IsEnabled = true;
        }
        else
        {
            ApplyChainNodeStyle(_node3Box, _node3Icon, _node3Title, _node3Sub, _subSurfaceBg, _subSurfaceBorder, _accentSoftText, _primaryText, _mutedText);
            _node3Sub.Text = Loc.T("Active Slot (直通待命)");

            _activePluginNameText.Text = Loc.T("未启用插件 (直通模式)");
            _activeStatePill.Background = _pillInactiveBg;
            _activeStatePill.BorderBrush = _pillInactiveBorder;
            _activeStatePillText.Foreground = _secondaryText;
            _activeStatePillText.Text = Loc.T("待命 (直通)");
            _activeMetaText.Text = $"{Loc.T("厂商 (Vendor)：")}--   |   {Loc.T("版本 (Version)：")}--   |   {Loc.T("宿主状态 (Host)：")}{Loc.T("待命 (直通)")}   |   {Loc.T("采样率与声道：")}{sr} Hz / Stereo";
            _activePathText.Text = Loc.T("插件路径：可在下方机架列表中启用任意多个 VST3 插件串联处理，或直接点击 [界面] 一键挂载并打开原生窗口。");
            _heroBypassText.Text = Loc.T("旁通当前插件");
            _btnHeroBypass.IsEnabled = false;
            _btnHeroUnloadAll.IsEnabled = false;
        }

        if (hasEditorOpen)
        {
            ApplyChainNodeStyle(_node4Box, _node4Icon, _node4Title, _node4Sub, _accentSoftBg, _accentSoftBorder, _accentSoftText, _primaryText, _accentSoftText);
            _node4Sub.Text = Loc.T("原生窗口已打开 (Active)");
        }
        else
        {
            ApplyChainNodeStyle(_node4Box, _node4Icon, _node4Title, _node4Sub, _subSurfaceBg, _subSurfaceBorder, _accentSoftText, _primaryText, _mutedText);
            _node4Sub.Text = Loc.T("点击 [界面] 随时唤起");
        }

        bool isScanning = _vm?.IsScanningVst3 ?? false;
        _scanNowText.Text = isScanning ? Loc.T("正在扫描 VST3 目录...") : Loc.T("立即扫描全部目录");
        _btnScanNow.IsEnabled = !isScanning;
        _btnTopScan.IsEnabled = !isScanning;
    }

    private static void ApplyChainNodeStyle(
        Border box,
        PathIcon icon,
        TextBlock title,
        TextBlock sub,
        IBrush bg,
        IBrush border,
        IBrush iconFg,
        IBrush titleFg,
        IBrush subFg)
    {
        box.Background = bg;
        box.BorderBrush = border;
        icon.Foreground = iconFg;
        title.Foreground = titleFg;
        sub.Foreground = subFg;
    }

    private void RefreshFolderList()
    {
        _foldersHost.Children.Clear();
        var folders = _vm?.Vst3Folders;
        int count = folders?.Count ?? 0;
        _folderCountText.Text = $"{count} {Loc.T("个目录")}";

        if (folders == null || count == 0)
        {
            _foldersHost.Children.Add(new TextBlock
            {
                Text = Loc.T("暂未配置扫描目录，请点击上方“添加扫描目录”或“恢复默认目录”。"),
                FontSize = 11.5,
                Foreground = _mutedText,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(4, 6)
            });
            return;
        }

        foreach (string folder in folders)
        {
            var itemCard = new Border
            {
                Background = _subSurfaceBg,
                BorderBrush = _subSurfaceBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(11, 9)
            };

            var stack = new StackPanel { Spacing = 8 };
            var pathRow = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
            var folderIcon = CreateIcon("M10,4 H4 C2.89,4 2,4.89 2,6 V18 A2,2 0 0 0 4,20 H20 A2,2 0 0 0 22,18 V8 C22,6.89 21.1,6 20,6 H12 L10,4 Z", 14);
            folderIcon.Foreground = _warnSolid;
            folderIcon.Margin = new Thickness(0, 2, 8, 0);
            folderIcon.VerticalAlignment = VerticalAlignment.Top;
            Grid.SetColumn(folderIcon, 0);
            pathRow.Children.Add(folderIcon);

            var pathTb = new TextBlock
            {
                Text = folder,
                FontSize = 12,
                Foreground = _primaryText,
                TextWrapping = TextWrapping.Wrap,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(pathTb, 1);
            pathRow.Children.Add(pathTb);
            stack.Children.Add(pathRow);

            var btnRow = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                HorizontalAlignment = HorizontalAlignment.Right
            };

            var btnOpen = new Button
            {
                Background = _neutralBtnBg,
                BorderBrush = _neutralBtnBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(9, 4),
                Cursor = new Cursor(StandardCursorType.Hand),
                Content = new TextBlock
                {
                    Text = Loc.T("打开文件夹"),
                    FontSize = 11,
                    Foreground = _secondaryText
                }
            };
            string folderCopy = folder;
            btnOpen.Click += (_, _) => OpenFolderInExplorer(folderCopy);

            var btnRemove = MakeActionButton(
                "M6,19 C6,20.1 6.9,21 8,21 H16 C17.1,21 18,20.1 18,19 V7 H6 V19 Z M19,4 H15.5 L14.5,3 H9.5 L8.5,4 H5 V6 H19 V4 Z",
                Loc.T("移除"),
                new Thickness(9, 4),
                out var removeIcon,
                out var removeText);
            btnRemove.Background = _dangerSoftBg;
            btnRemove.BorderBrush = _dangerSoftBorder;
            btnRemove.CornerRadius = new CornerRadius(7);
            removeIcon.Width = 11;
            removeIcon.Height = 11;
            removeIcon.Foreground = _dangerText;
            removeText.FontSize = 11;
            removeText.Foreground = _dangerText;
            btnRemove.Click += (_, _) => _vm?.RemoveVst3Folder(folderCopy);

            btnRow.Children.Add(btnOpen);
            btnRow.Children.Add(btnRemove);
            stack.Children.Add(btnRow);

            itemCard.Child = stack;
            _foldersHost.Children.Add(itemCard);
        }
    }

    private void RefreshPluginList()
    {
        _pluginsHost.Children.Clear();
        var all = _vm?.Vst3Plugins.ToList() ?? new System.Collections.Generic.List<Vst3PluginItemViewModel>();
        int totalCount = all.Count;
        int enabledCount = all.Count(p => p.Enabled);

        _filterAllText.Text = $"{Loc.T("全部插件")} ({totalCount})";
        _filterEnabledText.Text = $"{Loc.T("已启用")} ({enabledCount})";

        var filtered = all.Where(p =>
        {
            if (_filterMode == 1 && !p.Enabled) return false;
            if (!string.IsNullOrEmpty(_searchQuery))
            {
                return p.Name.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase)
                    || p.Vendor.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase)
                    || p.Path.Contains(_searchQuery, StringComparison.OrdinalIgnoreCase);
            }
            return true;
        }).ToList();

        _rackCountText.Text = string.IsNullOrEmpty(_searchQuery) && _filterMode == 0
            ? $"{Loc.T("共发现")} {totalCount} {Loc.T("个 VST3 插件")}"
            : $"{Loc.T("匹配")} {filtered.Count} / {totalCount} {Loc.T("个 VST3 插件")}";

        if (filtered.Count == 0)
        {
            var emptyBox = new Border
            {
                Background = _subSurfaceBg,
                BorderBrush = _subSurfaceBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(10),
                Padding = new Thickness(20, 28)
            };
            var emptyStack = new StackPanel
            {
                Spacing = 6,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            emptyStack.Children.Add(new TextBlock
            {
                Text = totalCount == 0 ? Loc.T("尚未发现 VST3 插件") : Loc.T("没有匹配当前筛选条件的 VST3 插件"),
                FontSize = 14,
                FontWeight = FontWeight.SemiBold,
                Foreground = _primaryText,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            emptyStack.Children.Add(new TextBlock
            {
                Text = totalCount == 0
                    ? Loc.T("请点击左侧“立即扫描全部目录”，或点击右上角“加载 .vst3 文件”手动加载。")
                    : Loc.T("请尝试清空搜索关键词或切换“全部插件”筛选标签。"),
                FontSize = 12,
                Foreground = _mutedText,
                HorizontalAlignment = HorizontalAlignment.Center
            });
            emptyBox.Child = emptyStack;
            _pluginsHost.Children.Add(emptyBox);
            return;
        }

        string? activeEditorPath = _vm?.ActiveVst3EditorPluginPath;

        for (int i = 0; i < filtered.Count; i++)
        {
            Vst3PluginItemViewModel item = filtered[i];
            int slotNum = all.IndexOf(item) + 1;
            if (slotNum <= 0) slotNum = i + 1;

            bool isActive = item.IsActive;
            bool isBypassed = item.Enabled && item.Bypass;
            bool isEditorOpen = !string.IsNullOrEmpty(activeEditorPath)
                && string.Equals(activeEditorPath, item.Path, StringComparison.OrdinalIgnoreCase);

            var card = new Border
            {
                Background = isActive ? _accentSoftBg : _subSurfaceBg,
                BorderBrush = isActive ? _accentSoftBorder : _subSurfaceBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(11),
                Padding = new Thickness(14, 11)
            };

            var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,Auto,*,Auto") };

            // Slot #NN badge
            var indexBadge = new Border
            {
                Background = isActive ? _accentSolid : _pillInactiveBg,
                BorderBrush = isActive ? _accentSolid : _pillInactiveBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                MinWidth = 38,
                Padding = new Thickness(7, 4),
                Margin = new Thickness(0, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            indexBadge.Child = new TextBlock
            {
                Text = $"#{slotNum:00}",
                FontSize = 11,
                FontWeight = FontWeight.Bold,
                Foreground = isActive ? Brushes.White : _secondaryText,
                HorizontalAlignment = HorizontalAlignment.Center
            };
            Grid.SetColumn(indexBadge, 0);
            row.Children.Add(indexBadge);

            // Status LED dot
            var led = new Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = isActive ? _successSolid : (isBypassed ? _warnSolid : _mutedText),
                Margin = new Thickness(0, 0, 12, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(led, 1);
            row.Children.Add(led);

            // Info column
            var infoStack = new StackPanel
            {
                Spacing = 2,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 12, 0)
            };

            var titleRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            titleRow.Children.Add(new TextBlock
            {
                Text = item.Name,
                FontSize = 13.5,
                FontWeight = FontWeight.Bold,
                Foreground = _primaryText,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            if (isActive || isBypassed)
            {
                var statusBadge = new Border
                {
                    Background = isActive ? _successSoftBg : _warnSoftBg,
                    BorderBrush = isActive ? _successSoftBorder : _warnSoftBorder,
                    BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(999),
                    Padding = new Thickness(8, 1),
                    VerticalAlignment = VerticalAlignment.Center
                };
                statusBadge.Child = new TextBlock
                {
                    Text = isActive
                        ? (isEditorOpen ? Loc.T("运行中 · 界面已开") : Loc.T("运行中"))
                        : Loc.T("已旁通"),
                    FontSize = 10.5,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = isActive ? _successSoftText : _warnSoftText
                };
                titleRow.Children.Add(statusBadge);
            }
            infoStack.Children.Add(titleRow);

            string vendor = string.IsNullOrWhiteSpace(item.Vendor) ? "Unknown" : item.Vendor;
            string version = string.IsNullOrWhiteSpace(item.Version) ? "1.0.0" : item.Version;
            string fileName = System.IO.Path.GetFileName(item.Path);
            infoStack.Children.Add(new TextBlock
            {
                Text = $"{vendor} · v{version} · {fileName}",
                FontSize = 11,
                Foreground = _mutedText,
                TextTrimming = TextTrimming.CharacterEllipsis
            });

            Grid.SetColumn(infoStack, 2);
            row.Children.Add(infoStack);

            // Action buttons
            var actions = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Spacing = 6,
                VerticalAlignment = VerticalAlignment.Center
            };

            var btnEnable = new Button
            {
                Background = item.Enabled ? _successSoftBg : _neutralBtnBg,
                BorderBrush = item.Enabled ? _successSoftBorder : _neutralBtnBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(11, 5),
                Cursor = new Cursor(StandardCursorType.Hand),
                Content = new TextBlock
                {
                    Text = item.Enabled ? $"● {Loc.T("已启用")}" : $"○ {Loc.T("启用")}",
                    FontSize = 11.5,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = item.Enabled ? _successSoftText : _secondaryText
                }
            };
            btnEnable.Click += (_, _) => _vm?.ToggleVst3PluginEnabled(item);

            var btnBypass = new Button
            {
                Background = isBypassed ? _warnSoftBg : _neutralBtnBg,
                BorderBrush = isBypassed ? _warnSoftBorder : _neutralBtnBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(11, 5),
                Cursor = new Cursor(StandardCursorType.Hand),
                Content = new TextBlock
                {
                    Text = isBypassed ? Loc.T("已旁通") : Loc.T("旁通"),
                    FontSize = 11.5,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = isBypassed ? _warnSoftText : _secondaryText
                }
            };
            btnBypass.Click += (_, _) => _vm?.ToggleVst3PluginBypass(item);

            var btnGui = MakeActionButton(
                "M3,17 V19 H9 V17 H3 Z M3,5 V7 H13 V5 H3 Z M13,21 V19 H21 V17 H13 V15 H11 V21 H13 Z M7,9 V11 H3 V13 H7 V15 H9 V9 H7 Z M21,13 V11 H11 V13 H21 Z M15,9 H17 V7 H21 V5 H17 V3 H15 V9 Z",
                isEditorOpen ? Loc.T("界面已开") : Loc.T("界面"),
                new Thickness(12, 5),
                out var guiIcon,
                out var guiText);
            btnGui.CornerRadius = new CornerRadius(7);
            btnGui.Background = isEditorOpen ? _successSolid : _accentSolid;
            btnGui.BorderBrush = btnGui.Background;
            guiIcon.Width = 12;
            guiIcon.Height = 12;
            guiIcon.Foreground = Brushes.White;
            guiText.FontSize = 11.5;
            guiText.Foreground = Brushes.White;
            btnGui.Click += (_, _) => _vm?.OpenVst3EditorForPlugin(item);

            var btnMoveUp = new Button
            {
                Background = _neutralBtnBg,
                BorderBrush = _neutralBtnBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(7, 5),
                IsEnabled = slotNum > 1,
                Cursor = new Cursor(StandardCursorType.Hand),
                Content = new TextBlock
                {
                    Text = "↑",
                    FontSize = 11.5,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = _secondaryText
                }
            };
            ToolTip.SetTip(btnMoveUp, Loc.T("上移处理顺序"));
            btnMoveUp.Click += (_, _) => _vm?.MoveVst3Plugin(item, -1);

            var btnMoveDown = new Button
            {
                Background = _neutralBtnBg,
                BorderBrush = _neutralBtnBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(7),
                Padding = new Thickness(7, 5),
                IsEnabled = slotNum < totalCount,
                Cursor = new Cursor(StandardCursorType.Hand),
                Content = new TextBlock
                {
                    Text = "↓",
                    FontSize = 11.5,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = _secondaryText
                }
            };
            ToolTip.SetTip(btnMoveDown, Loc.T("下移处理顺序"));
            btnMoveDown.Click += (_, _) => _vm?.MoveVst3Plugin(item, 1);

            actions.Children.Add(btnMoveUp);
            actions.Children.Add(btnMoveDown);
            actions.Children.Add(btnEnable);
            actions.Children.Add(btnBypass);
            actions.Children.Add(btnGui);

            Grid.SetColumn(actions, 3);
            row.Children.Add(actions);

            card.PointerPressed += (_, _) =>
            {
                if (_vm != null) _vm.SelectedVst3Plugin = item;
            };

            card.Child = row;
            _pluginsHost.Children.Add(card);
        }
    }

    private void OpenFolderInExplorer(string folderPath)
    {
        try
        {
            if (Directory.Exists(folderPath))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", folderPath) { UseShellExecute = true });
            }
            else
            {
                _vm?.SetVst3StatusText($"目录不存在：{folderPath}");
            }
        }
        catch (Exception ex)
        {
            _vm?.SetVst3StatusText($"打开目录失败：{ex.Message}");
        }
    }
}
