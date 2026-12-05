using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using FurinaPlayer.Audio.Dsp;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Avalonia.ViewModels;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.Controls;

/// <summary>
/// Full studio Sound Effects (32-effect matrix) &amp; Timbre Shaper workbench
/// (1:1 port of WinUI 3 DspPage.SoundEffects plus secondary 6-band Timbre Shaper view),
/// with category filter pills, live Intensity slider, One-Click Bypass, and dual Light/Dark theme adaptation.
/// </summary>
public sealed class SoundEffectsWorkbenchControl : UserControl
{
    private static readonly string[] CategoryKeys =
    {
        "全部",
        "人声与空间",
        "复古与模拟",
        "调制与创意",
        "母带与动态",
        "音色塑形"
    };

    private DspViewModel? _vm;
    private bool _suppressUiEvents;
    private string _selectedCategory = "全部";

    // Fixed chrome controls
    private TextBlock _titleTb = null!;
    private Border _engineBadgeBorder = null!;
    private TextBlock _engineBadgeTb = null!;
    private TextBlock _subtitleTb = null!;
    private Border _activeBadgeBorder = null!;
    private TextBlock _activeBadgeTb = null!;
    private Border _controlsBarBorder = null!;
    private Border _catSeparator = null!;
    private TextBlock _intensityLabelTb = null!;
    private Slider _intensitySlider = null!;
    private TextBlock _intensityValueTb = null!;
    private Button _bypassBtn = null!;
    private Grid _contentHost = null!;

    private readonly Dictionary<string, Button> _categoryButtons = new();

    // Dynamic Timbre controls (active when _selectedCategory == "音色塑形")
    private Slider? _bassSlider;
    private TextBlock? _bassValTb;
    private Slider? _midSlider;
    private TextBlock? _midValTb;
    private Slider? _trebleSlider;
    private TextBlock? _trebleValTb;
    private Slider? _thickSlider;
    private TextBlock? _thickValTb;
    private Slider? _claritySlider;
    private TextBlock? _clarityValTb;
    private Slider? _stageSlider;
    private TextBlock? _stageValTb;

    public SoundEffectsWorkbenchControl()
    {
        BuildChrome();
        RebuildContentView();
        ApplyThemePalette();
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        ThemeService.ThemeChanged += OnGlobalThemeChanged;
        ApplyThemePalette();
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
            ApplyThemePalette();
            RebuildContentView();
        });
    }

    private static bool IsDarkTheme =>
        !string.Equals(ThemeService.CurrentThemeMode, ThemeService.WhiteAcrylicMode, StringComparison.OrdinalIgnoreCase);

    public void BindViewModel(DspViewModel? vm)
    {
        if (_vm != null)
        {
            _vm.PropertyChanged -= OnVmPropertyChanged;
            _vm.SoundEffectStateSynced -= OnVmSoundEffectSynced;
        }

        _vm = vm;
        if (_vm != null)
        {
            _vm.PropertyChanged += OnVmPropertyChanged;
            _vm.SoundEffectStateSynced += OnVmSoundEffectSynced;
            SyncFromViewModel(rebuildCards: true);
        }
    }

    public void RefreshVisuals()
    {
        SyncFromViewModel(rebuildCards: true);
        ApplyThemePalette();
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_vm == null) return;

        if (e.PropertyName == nameof(DspViewModel.SelectedSoundEffectCategory))
        {
            string cat = _vm.SelectedSoundEffectCategory;
            if (!string.Equals(_selectedCategory, cat, StringComparison.Ordinal))
            {
                _selectedCategory = cat;
                Dispatcher.UIThread.Post(() =>
                {
                    UpdateCategoryButtonStyles();
                    RebuildContentView();
                });
            }
        }
        else if (e.PropertyName is nameof(DspViewModel.SelectedSoundEffect)
                 or nameof(DspViewModel.SoundEffectIntensity))
        {
            Dispatcher.UIThread.Post(() => SyncFromViewModel(rebuildCards: true));
        }
        else if (e.PropertyName is nameof(DspViewModel.TimbreBass)
                 or nameof(DspViewModel.TimbreMidrange)
                 or nameof(DspViewModel.TimbreTreble)
                 or nameof(DspViewModel.TimbreThickness)
                 or nameof(DspViewModel.TimbreClarity)
                 or nameof(DspViewModel.TimbreSoundstage))
        {
            Dispatcher.UIThread.Post(SyncTimbreSlidersFromVm);
        }
    }

    private void OnVmSoundEffectSynced()
    {
        Dispatcher.UIThread.Post(() => SyncFromViewModel(rebuildCards: true));
    }

    private void BuildChrome()
    {
        var mainStack = new StackPanel
        {
            Spacing = 14,
            Margin = new Thickness(4, 2, 4, 14)
        };

        // 1. Header
        var headerGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };

        var titleStack = new StackPanel { Spacing = 4 };
        var titleRow = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center
        };
        _titleTb = new TextBlock
        {
            Text = Loc.T("音效"),
            FontSize = 23,
            FontWeight = FontWeight.Bold,
            VerticalAlignment = VerticalAlignment.Center
        };
        titleRow.Children.Add(_titleTb);

        _engineBadgeTb = new TextBlock
        {
            Text = Loc.T("FurinaPlayer 32 项实时音效引擎"),
            FontSize = 11,
            FontWeight = FontWeight.SemiBold
        };
        _engineBadgeBorder = new Border
        {
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(8, 3, 8, 3),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _engineBadgeTb
        };
        titleRow.Children.Add(_engineBadgeBorder);
        titleStack.Children.Add(titleRow);

        _subtitleTb = new TextBlock
        {
            Text = Loc.T("完整兼容适配 22 项经典音效与 10 项 Audition 工作室级扩展音效，支持全局实时强度调节。"),
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap
        };
        titleStack.Children.Add(_subtitleTb);
        Grid.SetColumn(titleStack, 0);
        headerGrid.Children.Add(titleStack);

        _activeBadgeTb = new TextBlock
        {
            Text = $"{Loc.T("当前")}: {FurinaSoundEffectsProcessor.Catalog[0].Name}",
            FontSize = 12,
            FontWeight = FontWeight.SemiBold
        };
        _activeBadgeBorder = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 6, 12, 6),
            VerticalAlignment = VerticalAlignment.Center,
            Child = _activeBadgeTb
        };
        Grid.SetColumn(_activeBadgeBorder, 1);
        headerGrid.Children.Add(_activeBadgeBorder);
        mainStack.Children.Add(headerGrid);

        // 2. Controls Bar (Category Filter + Secondary Timbre Tab + Intensity + One-Click Bypass)
        _controlsBarBorder = new Border
        {
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(14, 10, 14, 10)
        };

        var barGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,Auto")
        };

        var catPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 7,
            VerticalAlignment = VerticalAlignment.Center
        };

        for (int i = 0; i < CategoryKeys.Length; i++)
        {
            string cat = CategoryKeys[i];
            if (cat == "音色塑形")
            {
                _catSeparator = new Border
                {
                    Width = 1,
                    Height = 18,
                    Margin = new Thickness(3, 0, 3, 0),
                    VerticalAlignment = VerticalAlignment.Center
                };
                catPanel.Children.Add(_catSeparator);
            }

            var btn = new Button
            {
                Content = Loc.T(cat),
                CornerRadius = new CornerRadius(8),
                Padding = new Thickness(12, 6, 12, 6),
                BorderThickness = new Thickness(1),
                FontSize = 12,
                FontWeight = FontWeight.SemiBold
            };
            string capturedCat = cat;
            btn.Click += (_, _) => SelectCategory(capturedCat);
            _categoryButtons[cat] = btn;
            catPanel.Children.Add(btn);
        }
        Grid.SetColumn(catPanel, 0);
        barGrid.Children.Add(catPanel);

        var intensityPanel = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 10,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0)
        };

        _intensityLabelTb = new TextBlock
        {
            Text = Loc.T("效果强度"),
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            VerticalAlignment = VerticalAlignment.Center
        };
        intensityPanel.Children.Add(_intensityLabelTb);

        _intensitySlider = new Slider
        {
            Minimum = 0,
            Maximum = 150,
            TickFrequency = 1,
            IsSnapToTickEnabled = true,
            Value = 100,
            Width = 148,
            VerticalAlignment = VerticalAlignment.Center
        };
        _intensitySlider.ValueChanged += (_, e) =>
        {
            if (_suppressUiEvents) return;
            double intensity = Math.Clamp(e.NewValue / 100.0, 0.0, 1.5);
            _intensityValueTb.Text = $"{Math.Round(e.NewValue):0}%";
            if (_vm != null)
            {
                _vm.SoundEffectIntensity = intensity;
            }
        };
        intensityPanel.Children.Add(_intensitySlider);

        _intensityValueTb = new TextBlock
        {
            Text = "100%",
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            Width = 42,
            VerticalAlignment = VerticalAlignment.Center
        };
        intensityPanel.Children.Add(_intensityValueTb);

        _bypassBtn = new Button
        {
            Content = Loc.T("一键直通"),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12, 6, 12, 6),
            BorderThickness = new Thickness(1),
            FontSize = 12,
            FontWeight = FontWeight.Medium
        };
        _bypassBtn.Click += (_, _) =>
        {
            if (_vm != null)
            {
                _vm.SelectSoundEffectById("off");
            }
        };
        intensityPanel.Children.Add(_bypassBtn);

        Grid.SetColumn(intensityPanel, 1);
        barGrid.Children.Add(intensityPanel);
        _controlsBarBorder.Child = barGrid;
        mainStack.Children.Add(_controlsBarBorder);

        // 3. Content Host (3-column Sound Effects cards grid OR secondary Timbre Shaper view)
        _contentHost = new Grid();
        mainStack.Children.Add(_contentHost);

        Content = mainStack;
    }

    private void SelectCategory(string category)
    {
        _selectedCategory = category;
        if (_vm != null)
        {
            _vm.SelectedSoundEffectCategory = category;
        }
        UpdateCategoryButtonStyles();
        RebuildContentView();
    }

    private void SyncFromViewModel(bool rebuildCards)
    {
        if (_vm == null) return;

        _suppressUiEvents = true;
        try
        {
            if (!string.IsNullOrEmpty(_vm.SelectedSoundEffectCategory) &&
                !string.Equals(_selectedCategory, _vm.SelectedSoundEffectCategory, StringComparison.Ordinal))
            {
                _selectedCategory = _vm.SelectedSoundEffectCategory;
            }

            double pct = Math.Round(Math.Clamp(_vm.SoundEffectIntensity, 0.0, 1.5) * 100.0);
            _intensitySlider.Value = pct;
            _intensityValueTb.Text = $"{pct:0}%";

            string activeName = _vm.SelectedSoundEffect?.Name ?? FurinaSoundEffectsProcessor.Catalog[0].Name;
            _activeBadgeTb.Text = $"{Loc.T("当前")}: {Loc.T(activeName)}";
        }
        finally
        {
            _suppressUiEvents = false;
        }

        UpdateCategoryButtonStyles();
        if (rebuildCards)
        {
            RebuildContentView();
        }
        else
        {
            SyncTimbreSlidersFromVm();
        }
    }

    private void ApplyThemePalette()
    {
        bool isDark = IsDarkTheme;
        Color accentColor = isDark ? Color.FromRgb(96, 165, 250) : Color.FromRgb(37, 99, 235);

        _titleTb.Foreground = new SolidColorBrush(isDark ? Color.FromRgb(241, 245, 249) : Color.FromRgb(22, 26, 36));
        _subtitleTb.Foreground = new SolidColorBrush(isDark ? Color.FromRgb(148, 163, 184) : Color.FromRgb(92, 98, 114));

        _engineBadgeBorder.Background = new SolidColorBrush(Color.FromArgb((byte)(isDark ? 40 : 24), 37, 99, 235));
        _engineBadgeTb.Foreground = new SolidColorBrush(accentColor);

        _activeBadgeBorder.Background = new SolidColorBrush(Color.FromArgb((byte)(isDark ? 40 : 22), 37, 99, 235));
        _activeBadgeBorder.BorderBrush = new SolidColorBrush(Color.FromArgb((byte)(isDark ? 105 : 70), 37, 99, 235));
        _activeBadgeTb.Foreground = new SolidColorBrush(accentColor);

        _controlsBarBorder.Background = new SolidColorBrush(isDark ? Color.FromArgb(145, 30, 41, 59) : Color.FromArgb(175, 255, 255, 255));
        _controlsBarBorder.BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(42, 15, 23, 42));

        _catSeparator.Background = new SolidColorBrush(isDark ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(35, 15, 23, 42));

        _intensityLabelTb.Foreground = new SolidColorBrush(isDark ? Color.FromRgb(226, 232, 240) : Color.FromRgb(55, 65, 81));
        _intensityValueTb.Foreground = new SolidColorBrush(accentColor);

        _bypassBtn.Background = new SolidColorBrush(isDark ? Color.FromArgb(45, 255, 255, 255) : Color.FromArgb(205, 255, 255, 255));
        _bypassBtn.BorderBrush = new SolidColorBrush(isDark ? Color.FromArgb(65, 255, 255, 255) : Color.FromArgb(38, 15, 23, 42));
        _bypassBtn.Foreground = new SolidColorBrush(isDark ? Color.FromRgb(226, 232, 240) : Color.FromRgb(45, 52, 64));

        UpdateCategoryButtonStyles();
    }

    private void UpdateCategoryButtonStyles()
    {
        bool isDark = IsDarkTheme;
        foreach (var kv in _categoryButtons)
        {
            bool selected = string.Equals(kv.Key, _selectedCategory, StringComparison.Ordinal);
            kv.Value.Background = new SolidColorBrush(selected
                ? Color.FromRgb(37, 99, 235)
                : (isDark ? Color.FromArgb(40, 255, 255, 255) : Color.FromArgb(22, 15, 23, 42)));
            kv.Value.BorderBrush = new SolidColorBrush(selected
                ? Color.FromRgb(37, 99, 235)
                : (isDark ? Color.FromArgb(60, 255, 255, 255) : Color.FromArgb(34, 15, 23, 42)));
            kv.Value.Foreground = new SolidColorBrush(selected
                ? Colors.White
                : (isDark ? Color.FromRgb(226, 232, 240) : Color.FromRgb(45, 52, 64)));
        }
    }

    private void RebuildContentView()
    {
        _bassSlider = null;
        _midSlider = null;
        _trebleSlider = null;
        _thickSlider = null;
        _claritySlider = null;
        _stageSlider = null;
        _contentHost.Children.Clear();

        if (string.Equals(_selectedCategory, "音色塑形", StringComparison.Ordinal))
        {
            _contentHost.Children.Add(BuildTimbreShaperView());
            SyncTimbreSlidersFromVm();
        }
        else
        {
            _contentHost.Children.Add(BuildSoundEffectsCardsGrid());
        }
    }

    // ============================================================
    // PRIMARY VIEW: 32-EFFECT 3-COLUMN STUDIO MATRIX
    // ============================================================

    private Control BuildSoundEffectsCardsGrid()
    {
        bool isDark = IsDarkTheme;
        string activeId = _vm?.SelectedSoundEffect?.Id ?? "off";

        var items = FurinaSoundEffectsProcessor.Catalog
            .Where(p => _selectedCategory == "全部" || p.Id == "off" || p.Category == _selectedCategory)
            .ToList();

        const int cols = 3;
        int rows = Math.Max(1, (items.Count + cols - 1) / cols);

        var grid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*,*"),
            RowDefinitions = new RowDefinitions(string.Join(",", Enumerable.Repeat("Auto", rows)))
        };

        for (int i = 0; i < items.Count; i++)
        {
            SoundEffectPresetInfo preset = items[i];
            int row = i / cols;
            int col = i % cols;
            bool isSelected = string.Equals(preset.Id, activeId, StringComparison.OrdinalIgnoreCase);

            var cardBtn = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                VerticalAlignment = VerticalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Top,
                Margin = new Thickness(0, 0, col < cols - 1 ? 12 : 0, row < rows - 1 ? 11 : 0),
                Padding = new Thickness(14, 11, 14, 11),
                CornerRadius = new CornerRadius(12),
                BorderThickness = new Thickness(isSelected ? 1.8 : 1.0),
                Cursor = new Cursor(StandardCursorType.Hand),
                Background = new SolidColorBrush(isSelected
                    ? Color.FromArgb((byte)(isDark ? 64 : 32), 37, 99, 235)
                    : (isDark ? Color.FromArgb(145, 30, 41, 59) : Color.FromArgb(180, 255, 255, 255))),
                BorderBrush = new SolidColorBrush(isSelected
                    ? (isDark ? Color.FromArgb(235, 59, 130, 246) : Color.FromArgb(225, 37, 99, 235))
                    : (isDark ? Color.FromArgb(72, 255, 255, 255) : Color.FromArgb(40, 15, 23, 42)))
            };

            var content = new StackPanel { Spacing = 5 };

            var topRow = new Grid
            {
                ColumnDefinitions = new ColumnDefinitions("*,Auto")
            };

            var nameTb = new TextBlock
            {
                Text = Loc.T(preset.Name),
                FontSize = 13.5,
                FontWeight = FontWeight.SemiBold,
                Foreground = new SolidColorBrush(isSelected
                    ? (isDark ? Color.FromRgb(147, 197, 253) : Color.FromRgb(29, 78, 216))
                    : (isDark ? Color.FromRgb(241, 245, 249) : Color.FromRgb(22, 26, 36))),
                TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center
            };
            Grid.SetColumn(nameTb, 0);
            topRow.Children.Add(nameTb);

            string tagText = preset.OriginTag == "ECHO" ? "Furina · Classic" : preset.OriginTag;
            Color tagColor = isDark
                ? (preset.OriginTag == "Audition"
                    ? Color.FromRgb(192, 132, 252)
                    : (preset.OriginTag == "系统" ? Color.FromRgb(148, 163, 184) : Color.FromRgb(96, 165, 250)))
                : (preset.OriginTag == "Audition"
                    ? Color.FromRgb(124, 58, 237)
                    : (preset.OriginTag == "系统" ? Color.FromRgb(100, 116, 139) : Color.FromRgb(37, 99, 235)));

            var tagBorder = new Border
            {
                Background = new SolidColorBrush(Color.FromArgb((byte)(isDark ? 38 : 22), tagColor.R, tagColor.G, tagColor.B)),
                CornerRadius = new CornerRadius(5),
                Padding = new Thickness(7, 2, 7, 2),
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock
                {
                    Text = tagText,
                    FontSize = 10,
                    FontWeight = FontWeight.SemiBold,
                    Foreground = new SolidColorBrush(tagColor)
                }
            };
            Grid.SetColumn(tagBorder, 1);
            topRow.Children.Add(tagBorder);

            content.Children.Add(topRow);
            content.Children.Add(new TextBlock
            {
                Text = Loc.T(preset.Description),
                FontSize = 11.5,
                Foreground = new SolidColorBrush(isSelected
                    ? (isDark ? Color.FromRgb(203, 213, 225) : Color.FromRgb(71, 85, 105))
                    : (isDark ? Color.FromRgb(148, 163, 184) : Color.FromRgb(92, 98, 114))),
                TextWrapping = TextWrapping.Wrap,
                MaxLines = 2
            });

            cardBtn.Content = content;
            string capturedId = preset.Id;
            cardBtn.Click += (_, _) => _vm?.SelectSoundEffectById(capturedId);

            Grid.SetRow(cardBtn, row);
            Grid.SetColumn(cardBtn, col);
            grid.Children.Add(cardBtn);
        }

        return grid;
    }

    // ============================================================
    // SECONDARY VIEW: 6-BAND TIMBRE SHAPER STUDIO
    // ============================================================

    private Control BuildTimbreShaperView()
    {
        bool isDark = IsDarkTheme;
        var cardBg = new SolidColorBrush(isDark ? Color.FromArgb(145, 30, 41, 59) : Color.FromArgb(180, 255, 255, 255));
        var cardBorder = new SolidColorBrush(isDark ? Color.FromArgb(70, 255, 255, 255) : Color.FromArgb(40, 15, 23, 42));
        var primaryFg = new SolidColorBrush(isDark ? Color.FromRgb(241, 245, 249) : Color.FromRgb(22, 26, 36));
        var mutedFg = new SolidColorBrush(isDark ? Color.FromRgb(148, 163, 184) : Color.FromRgb(92, 98, 114));
        var accentFg = new SolidColorBrush(isDark ? Color.FromRgb(96, 165, 250) : Color.FromRgb(37, 99, 235));
        var pillBg = new SolidColorBrush(isDark ? Color.FromArgb(45, 255, 255, 255) : Color.FromArgb(205, 255, 255, 255));

        var outerStack = new StackPanel { Spacing = 12 };

        // Quick Timbre Presets Header Card
        var quickCard = new Border
        {
            Background = cardBg,
            BorderBrush = cardBorder,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(12),
            Padding = new Thickness(16, 12, 16, 12)
        };
        var qGrid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        var qTitleSp = new StackPanel { Spacing = 2, VerticalAlignment = VerticalAlignment.Center };
        qTitleSp.Children.Add(new TextBlock
        {
            Text = Loc.T("音色塑形矩阵 (6 段模拟染色)"),
            FontSize = 15,
            FontWeight = FontWeight.Bold,
            Foreground = primaryFg
        });
        qTitleSp.Children.Add(new TextBlock
        {
            Text = Loc.T("独立串联在 32 项实时音效之后，精细调整低频、人声、高频、胆味饱和与声场展宽。"),
            FontSize = 11.5,
            Foreground = mutedFg
        });
        Grid.SetColumn(qTitleSp, 0);
        qGrid.Children.Add(qTitleSp);

        var qBtnSp = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 6,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(12, 0, 0, 0)
        };
        var quickDefs = new (string Tag, string Label)[]
        {
            ("bass", "重低音"),
            ("clarity", "清晰解析"),
            ("exciter", "空气激励"),
            ("tube", "电子管暖声"),
            ("off", "直通归零")
        };
        foreach (var (tag, label) in quickDefs)
        {
            var btn = new Button
            {
                Content = Loc.T(label),
                Padding = new Thickness(11, 5, 11, 5),
                CornerRadius = new CornerRadius(8),
                BorderThickness = new Thickness(1),
                Background = pillBg,
                BorderBrush = cardBorder,
                Foreground = primaryFg,
                FontSize = 11.5,
                FontWeight = FontWeight.SemiBold
            };
            string capturedTag = tag;
            btn.Click += (_, _) => _vm?.ApplyQuickTimbrePreset(capturedTag);
            qBtnSp.Children.Add(btn);
        }
        Grid.SetColumn(qBtnSp, 1);
        qGrid.Children.Add(qBtnSp);
        quickCard.Child = qGrid;
        outerStack.Children.Add(quickCard);

        // 2-Column x 3-Row Sliders Grid
        var slidersGrid = new Grid
        {
            ColumnDefinitions = new ColumnDefinitions("*,*"),
            RowDefinitions = new RowDefinitions("Auto,Auto,Auto")
        };

        var specs = new (int Row, int Col, string Title, string Hint, Func<double> Get, Action<double> Set)[]
        {
            (0, 0, "低频量感 (Bass)", "增强或收敛 80–120 Hz 低频弹性与能量", () => _vm?.TimbreBass ?? 0, v => { if (_vm != null) _vm.TimbreBass = v; }),
            (1, 0, "中频人声 (Midrange)", "调节 1 kHz–2.5 kHz 人声贴耳度与口型密度", () => _vm?.TimbreMidrange ?? 0, v => { if (_vm != null) _vm.TimbreMidrange = v; }),
            (2, 0, "高频延展 (Treble)", "细腻控制高音明亮度与泛音延伸", () => _vm?.TimbreTreble ?? 0, v => { if (_vm != null) _vm.TimbreTreble = v; }),
            (0, 1, "温润厚度 / 胆味 (Thickness)", "模拟电子管偶次谐波饱暖与醇厚质感", () => _vm?.TimbreThickness ?? 0, v => { if (_vm != null) _vm.TimbreThickness = v; }),
            (1, 1, "解析度 / 激励清晰度 (Clarity)", "空气感高次谐波激励，提升乐器分离度", () => _vm?.TimbreClarity ?? 0, v => { if (_vm != null) _vm.TimbreClarity = v; }),
            (2, 1, "空间声场展宽 (Soundstage)", "Mid/Side 立体声场宽度扩展，拓展沉浸听感", () => _vm?.TimbreSoundstage ?? 0, v => { if (_vm != null) _vm.TimbreSoundstage = v; })
        };

        for (int i = 0; i < specs.Length; i++)
        {
            var spec = specs[i];
            var card = new Border
            {
                Background = cardBg,
                BorderBrush = cardBorder,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(12),
                Padding = new Thickness(16, 12, 16, 12),
                Margin = new Thickness(0, 0, spec.Col == 0 ? 12 : 0, spec.Row < 2 ? 12 : 0)
            };

            var sp = new StackPanel { Spacing = 6 };
            var head = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
            head.Children.Add(new TextBlock
            {
                Text = Loc.T(spec.Title),
                FontSize = 13,
                FontWeight = FontWeight.SemiBold,
                Foreground = primaryFg
            });
            var valTb = new TextBlock
            {
                Text = "0.0",
                FontSize = 13,
                FontWeight = FontWeight.Bold,
                Foreground = accentFg
            };
            Grid.SetColumn(valTb, 1);
            head.Children.Add(valTb);
            sp.Children.Add(head);

            sp.Children.Add(new TextBlock
            {
                Text = Loc.T(spec.Hint),
                FontSize = 11,
                Foreground = mutedFg
            });

            var slider = new Slider
            {
                Minimum = -10.0,
                Maximum = 10.0,
                TickFrequency = 0.1,
                IsSnapToTickEnabled = true,
                Value = spec.Get()
            };
            var setter = spec.Set;
            slider.ValueChanged += (_, e) =>
            {
                if (_suppressUiEvents) return;
                double rounded = Math.Round(e.NewValue, 1);
                valTb.Text = $"{rounded:+0.0;-0.0;0.0}";
                setter(rounded);
            };
            sp.Children.Add(slider);
            card.Child = sp;

            Grid.SetRow(card, spec.Row);
            Grid.SetColumn(card, spec.Col);
            slidersGrid.Children.Add(card);

            switch (i)
            {
                case 0: _bassSlider = slider; _bassValTb = valTb; break;
                case 1: _midSlider = slider; _midValTb = valTb; break;
                case 2: _trebleSlider = slider; _trebleValTb = valTb; break;
                case 3: _thickSlider = slider; _thickValTb = valTb; break;
                case 4: _claritySlider = slider; _clarityValTb = valTb; break;
                case 5: _stageSlider = slider; _stageValTb = valTb; break;
            }
        }

        outerStack.Children.Add(slidersGrid);
        return outerStack;
    }

    private void SyncTimbreSlidersFromVm()
    {
        if (_vm == null || _bassSlider == null) return;
        _suppressUiEvents = true;
        try
        {
            SetSliderAndLabel(_bassSlider, _bassValTb, _vm.TimbreBass);
            SetSliderAndLabel(_midSlider, _midValTb, _vm.TimbreMidrange);
            SetSliderAndLabel(_trebleSlider, _trebleValTb, _vm.TimbreTreble);
            SetSliderAndLabel(_thickSlider, _thickValTb, _vm.TimbreThickness);
            SetSliderAndLabel(_claritySlider, _clarityValTb, _vm.TimbreClarity);
            SetSliderAndLabel(_stageSlider, _stageValTb, _vm.TimbreSoundstage);
        }
        finally
        {
            _suppressUiEvents = false;
        }
    }

    private static void SetSliderAndLabel(Slider? slider, TextBlock? label, double value)
    {
        if (slider != null) slider.Value = value;
        if (label != null) label.Text = $"{value:+0.0;-0.0;0.0}";
    }
}
