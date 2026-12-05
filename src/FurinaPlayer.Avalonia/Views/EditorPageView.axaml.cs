using System;
using System.ComponentModel;
using System.IO;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using FurinaPlayer.Audio.Dsp;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Avalonia.ViewModels;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.Views;

public partial class EditorPageView : UserControl
{
    private EditorViewModel? _boundVm;
    private bool _suppressEqEvents;
    private Vst3EditorWindow? _editorVstWindow;
    private Vst3FallbackEditorWindow? _fallbackVstWindow;

    public EditorPageView()
    {
        InitializeComponent();

        WaveformCanvas.SelectionChanged += OnWaveformSelectionChanged;
        WaveformCanvas.SelectionCleared += OnWaveformSelectionCleared;
        InsightWorkbench.ResetRequested += () => Vm?.ResetEditorInsight();
        InsightWorkbench.TargetChanged += preset => Vm?.SetInsightTargetPreset(preset);
        EditorNeoverbWorkbench.ParametersChanged += () => Vm?.SyncFromLiveNeoverb();
        WireEditorEqWorkbench();
        DataContextChanged += OnEditorDataContextChanged;
        Unloaded += OnViewUnloaded;

        PreviewScrubSlider.AddHandler(
            PointerReleasedEvent,
            OnPreviewScrubReleased,
            RoutingStrategies.Tunnel | RoutingStrategies.Bubble,
            handledEventsToo: true);
    }

    private EditorViewModel? Vm => DataContext as EditorViewModel;

    private void WireEditorEqWorkbench()
    {
        EditorEqWorkbench.BandsChanged += bands =>
        {
            if (Vm == null || _suppressEqEvents) return;
            Vm.ApplyPreviewParametricEq(bands, EditorEqWorkbench.PreampDb, EditorEqWorkbench.IsEqEnabled);
        };
        EditorEqWorkbench.PreampChanged += preampDb =>
        {
            if (Vm == null || _suppressEqEvents) return;
            Vm.ApplyPreviewParametricEq(EditorEqWorkbench.Bands, preampDb, EditorEqWorkbench.IsEqEnabled);
        };
        EditorEqWorkbench.EnabledChanged += enabled =>
        {
            if (Vm == null || _suppressEqEvents) return;
            Vm.ApplyPreviewParametricEq(EditorEqWorkbench.Bands, EditorEqWorkbench.PreampDb, enabled);
        };
        EditorEqWorkbench.ApplyOfflineDspRequested += async () =>
        {
            if (Vm != null) await Vm.ApplyDspToLoadedAsync();
        };
        EditorEqWorkbench.ImportAutoEqRequested += OnImportAutoEqClick;
        EditorEqWorkbench.MixAssistantAnalyzeAudioRequested += async () =>
        {
            if (Vm == null) return;
            EditorEqWorkbench.SetMixAssistantProgress(isLearning: false, progress01: 0.15, statusText: Loc.T("正在分析音轨全曲频响平衡..."));
            MixAssistantProfile profile = await Vm.AnalyzeMixAssistantOnLoadedSamplesAsync();
            if (profile.AnalyzedFrames > 0)
            {
                EditorEqWorkbench.SetMixAssistantProfile(profile, autoApply: true);
            }
            else
            {
                EditorEqWorkbench.SetMixAssistantProgress(isLearning: false, progress01: 0.0, statusText: Loc.T("请先打开或加载音频文件后再分析音轨"));
            }
        };
        EditorEqWorkbench.MixAssistantLearnRequested += isLearning =>
        {
            if (Vm == null || !isLearning) return;
            if (Vm.HasLoadedAudio && !Vm.IsPreviewPlaying)
            {
                Vm.PreviewSelection();
            }
            else if (!Vm.HasLoadedAudio)
            {
                EditorEqWorkbench.SetMixAssistantProgress(isLearning: false, progress01: 0.0, statusText: Loc.T("请先加载音频文件后再开启学习监听"));
            }
        };
        EditorEqWorkbench.ModeChanged += isGraphic =>
        {
            if (Vm != null && !_suppressEqEvents)
            {
                Vm.IsEqGraphicMode = isGraphic;
            }
        };
    }

    private async void OnImportAutoEqClick()
    {
        if (Vm == null) return;
        TopLevel? top = TopLevel.GetTopLevel(this);
        if (top == null) return;

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "导入 AutoEQ / Equalizer APO 参数文件",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("EQ 预设文件") { Patterns = new[] { "*.txt", "*.csv" } },
                FilePickerFileTypes.All
            }
        });

        if (files.Count > 0)
        {
            string? path = files[0].TryGetLocalPath();
            if (!string.IsNullOrEmpty(path))
            {
                string content = await File.ReadAllTextAsync(path);
                if (Vm.ImportAutoEqToParametricBands(content))
                {
                    _suppressEqEvents = true;
                    try
                    {
                        EditorEqWorkbench.SetBands(Vm.ParametricEqBands, Vm.EditorEqPreampDb, Vm.EditorEqEnabled);
                    }
                    finally
                    {
                        _suppressEqEvents = false;
                    }
                }
            }
        }
    }

    private void OnEditorDataContextChanged(object? sender, EventArgs e)
    {
        if (_boundVm != null)
        {
            _boundVm.InsightSnapshotUpdated -= OnInsightSnapshotUpdated;
            _boundVm.EqSpectrumUpdated -= OnEqSpectrumUpdated;
            _boundVm.PropertyChanged -= OnVmPropertyChanged;
        }
        _boundVm = Vm;
        if (_boundVm != null)
        {
            _boundVm.InsightSnapshotUpdated += OnInsightSnapshotUpdated;
            _boundVm.EqSpectrumUpdated += OnEqSpectrumUpdated;
            _boundVm.PropertyChanged += OnVmPropertyChanged;
            InsightWorkbench.UpdateSnapshot(_boundVm.GetCurrentInsightSnapshot());
            EditorNeoverbWorkbench.BindProcessor(_boundVm.LiveNeoverb);
            SyncEqWorkbenchFromVm();
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_boundVm == null) return;
        if (e.PropertyName == nameof(EditorViewModel.IsEqGraphicMode))
        {
            EditorEqWorkbench.IsGraphicAssistantMode = _boundVm.IsEqGraphicMode;
        }
        else if (e.PropertyName == nameof(EditorViewModel.IsEqTab) && _boundVm.IsEqTab)
        {
            SyncEqWorkbenchFromVm();
        }
    }

    private void SyncEqWorkbenchFromVm()
    {
        if (Vm == null) return;
        _suppressEqEvents = true;
        try
        {
            EditorEqWorkbench.IsGraphicAssistantMode = Vm.IsEqGraphicMode;
            EditorEqWorkbench.SetBands(Vm.ParametricEqBands, Vm.EditorEqPreampDb, Vm.EditorEqEnabled);
            float[] spec64 = new float[64];
            EditorEqWorkbench.UpdateSpectrum(Vm.TryGetCurrentSpectrum64(spec64) ? spec64 : null);
        }
        finally
        {
            _suppressEqEvents = false;
        }
    }

    private void OnInsightSnapshotUpdated(InsightProSnapshot snapshot)
    {
        InsightWorkbench.UpdateSnapshot(snapshot);
    }

    private void OnEqSpectrumUpdated(float[]? spectrum)
    {
        EditorEqWorkbench.UpdateSpectrum(spectrum);
    }

    private async void OnOpenFileClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        TopLevel? top = TopLevel.GetTopLevel(this);
        if (top == null) return;

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择要编辑的音频文件",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("音频文件")
                {
                    Patterns = new[] { "*.flac", "*.wav", "*.mp3", "*.m4a", "*.aac", "*.ogg", "*.opus", "*.wma", "*.aiff", "*.aif" }
                },
                FilePickerFileTypes.All
            }
        });

        if (files.Count > 0)
        {
            string? path = files[0].TryGetLocalPath();
            if (!string.IsNullOrEmpty(path))
            {
                await Vm.LoadFileAsync(path);
            }
        }
    }

    private void OnLoadCurrentClick(object? sender, RoutedEventArgs e) => Vm?.LoadCurrentTrack();

    private void OnCategoryClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string category } && Vm != null)
        {
            Vm.SelectCategory(category);
            if (string.Equals(category, "insight", StringComparison.OrdinalIgnoreCase))
            {
                InsightWorkbench.UpdateSnapshot(Vm.GetCurrentInsightSnapshot());
            }
            else if (string.Equals(category, "eq", StringComparison.OrdinalIgnoreCase))
            {
                SyncEqWorkbenchFromVm();
            }
        }
    }

    private void OnUndoClick(object? sender, RoutedEventArgs e) => Vm?.Undo();
    private void OnRedoClick(object? sender, RoutedEventArgs e) => Vm?.Redo();
    private void OnTrimSelectionClick(object? sender, RoutedEventArgs e) => Vm?.TrimSelection();
    private void OnCutSelectionClick(object? sender, RoutedEventArgs e) => Vm?.CutSelection();
    private void OnApplyFadeClick(object? sender, RoutedEventArgs e) => Vm?.ApplyFadeToLoaded();
    private void OnNormalizePeakClick(object? sender, RoutedEventArgs e) => Vm?.NormalizeLoadedPeak();
    private void OnNormalizeRmsClick(object? sender, RoutedEventArgs e) => Vm?.NormalizeLoadedRms();
    private void OnClearSelectionClick(object? sender, RoutedEventArgs e) => Vm?.ClearSelection();

    private async void OnApplyDspClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null)
        {
            await Vm.ApplyDspToLoadedAsync();
        }
    }

    private void OnPreviewToggleClick(object? sender, RoutedEventArgs e) => Vm?.TogglePreview();
    private void OnPreviewStopClick(object? sender, RoutedEventArgs e) => Vm?.StopPreview();

    private void OnPreviewScrubReleased(object? sender, PointerReleasedEventArgs e)
    {
        Vm?.SeekPreview(PreviewScrubSlider.Value);
    }

    private void OnWaveformSelectionChanged(double startSeconds, double endSeconds)
    {
        Vm?.SetSelectionRange(startSeconds, endSeconds);
    }

    private void OnWaveformSelectionCleared()
    {
        Vm?.ClearSelection();
    }

    private void OnAnalyzeInsightClick(object? sender, RoutedEventArgs e) => Vm?.UpdateInsightFromLoadedSamples();
    private void OnResetInsightClick(object? sender, RoutedEventArgs e) => Vm?.ResetEditorInsight();

    private void OnEqCurveBandGainChanged(int bandIndex, double gainDb)
    {
        Vm?.SetEqBandGain(bandIndex, gainDb);
    }

    private void OnAutoMixClick(object? sender, RoutedEventArgs e) => Vm?.AutoMixAnalyzeTrack();
    private void OnResetEqClick(object? sender, RoutedEventArgs e) => Vm?.ResetEq();

    private void OnSpeed075Click(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.PlaybackSpeed = 0.75; }
    private void OnSpeed100Click(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.PlaybackSpeed = 1.00; }
    private void OnSpeed125Click(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.PlaybackSpeed = 1.25; }
    private void OnSpeed150Click(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.PlaybackSpeed = 1.50; }
    private void OnResetRadiusClick(object? sender, RoutedEventArgs e) => Vm?.ResetRadiusSpeedPitch();

    private async void OnScanVst3Click(object? sender, RoutedEventArgs e)
    {
        if (Vm != null)
        {
            await Vm.EnsureVst3CatalogLoadedAsync(forceRescan: true);
        }
    }

    private void OnOpenVst3EditorClick(object? sender, RoutedEventArgs e)
    {
        EditorVst3Item? item = (sender as Control)?.Tag as EditorVst3Item
            ?? (sender as Control)?.DataContext as EditorVst3Item;
        if (item == null || Vm == null) return;

        OpenVst3EditorForItem(item);
    }

    private void OpenVst3EditorForItem(EditorVst3Item item)
    {
        if (Vm == null) return;

        try
        {
            if (_editorVstWindow != null &&
                string.Equals(_editorVstWindow.PluginPath, item.FilePath, StringComparison.OrdinalIgnoreCase))
            {
                _editorVstWindow.BringToFront();
                return;
            }

            CloseEditorVstWindow();

            int sampleRate = Vm.LoadedSampleRate > 0 ? Vm.LoadedSampleRate : 48000;
            nint ownerHwnd = TopLevel.GetTopLevel(this)?.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            Vst3EditorWindow? opened = Vst3EditorWindow.Open(item.FilePath, sampleRate, 2, ownerHwnd, out string error);
            if (opened != null)
            {
                _editorVstWindow = opened;
                opened.Closed += () => Dispatcher.UIThread.Post(() => OnEditorVstWindowClosed(opened));
                Vm.NotifyVst3EditorOpened(item);
                return;
            }

            // Graceful secondary fallback parameter UI if plugin lacks a Win32 IPlugView or native UI fails.
            Vm.Vst3StatusText = string.IsNullOrWhiteSpace(error)
                ? $"已打开《{item.Name}》参数控制面板"
                : $"原生界面未就绪（{error}），已打开参数控制面板";

            var fallback = new Vst3FallbackEditorWindow(item, error, () => OpenVst3EditorForItem(item));
            _fallbackVstWindow = fallback;
            fallback.Closed += (_, _) =>
            {
                if (ReferenceEquals(_fallbackVstWindow, fallback))
                {
                    _fallbackVstWindow = null;
                }
            };

            if (TopLevel.GetTopLevel(this) is Window ownerWindow)
            {
                fallback.Show(ownerWindow);
            }
            else
            {
                fallback.Show();
            }
        }
        catch (Exception ex)
        {
            Vm.Vst3StatusText = $"打开插件界面异常：{ex.Message}";
        }
    }

    private void OnEditorVstWindowClosed(Vst3EditorWindow? window)
    {
        if (window == null)
        {
            window = _editorVstWindow;
        }
        if (ReferenceEquals(_editorVstWindow, window))
        {
            _editorVstWindow = null;
        }
        if (window != null)
        {
            Vm?.NotifyVst3EditorClosed(window.PluginPath);
        }
    }

    private void CloseEditorVstWindow()
    {
        Vst3EditorWindow? nativeWin = _editorVstWindow;
        _editorVstWindow = null;
        if (nativeWin != null)
        {
            try { nativeWin.Close(); } catch { }
        }

        Vst3FallbackEditorWindow? fallbackWin = _fallbackVstWindow;
        _fallbackVstWindow = null;
        if (fallbackWin != null)
        {
            try { fallbackWin.Close(); } catch { }
        }
    }

    private void OnViewUnloaded(object? sender, RoutedEventArgs e)
    {
        CloseEditorVstWindow();
    }

    private async void OnAddVst3Click(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        TopLevel? top = TopLevel.GetTopLevel(this);
        if (top == null) return;

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择 VST3 音效插件 (.vst3)",
            AllowMultiple = false,
            FileTypeFilter = new[]
            {
                new FilePickerFileType("VST3 插件") { Patterns = new[] { "*.vst3", "*.dll" } },
                FilePickerFileTypes.All
            }
        });

        if (files.Count > 0)
        {
            string? path = files[0].TryGetLocalPath();
            if (!string.IsNullOrEmpty(path))
            {
                Vm.AddVst3Plugin(path);
            }
        }
    }

    private void OnRemoveVst3Click(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: EditorVst3Item item })
        {
            Vm?.RemoveVst3Plugin(item);
        }
    }

    private async void OnExportClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        TopLevel? top = TopLevel.GetTopLevel(this);
        if (top == null) return;

        bool isFlac = Vm.IsFlacExport;
        string ext = isFlac ? "flac" : "wav";
        var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = isFlac ? "导出无损 FLAC 音频片段" : "导出无损 WAV 音频片段",
            SuggestedFileName = Vm.GetSuggestedExportFileName(),
            DefaultExtension = ext,
            FileTypeChoices = isFlac
                ? new[] { new FilePickerFileType("FLAC 无损音频 (*.flac)") { Patterns = new[] { "*.flac" } } }
                : new[] { new FilePickerFileType("WAV 波形音频 (*.wav)") { Patterns = new[] { "*.wav" } } }
        });

        if (file != null)
        {
            string? path = file.TryGetLocalPath();
            if (!string.IsNullOrEmpty(path))
            {
                await Vm.ExportSelectionAsync(path);
            }
        }
    }
}
