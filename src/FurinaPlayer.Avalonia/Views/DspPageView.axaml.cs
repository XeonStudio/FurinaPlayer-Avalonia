using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using FurinaPlayer.Audio.Dsp;
using FurinaPlayer.Avalonia.ViewModels;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.Views;

public partial class DspPageView : UserControl
{
    private DspViewModel? _boundVm;
    private bool _suppressEqEvents;

    public DspPageView()
    {
        InitializeComponent();

        DataContextChanged += OnDataContextChanged;
        Loaded += OnViewLoaded;
        Unloaded += OnViewUnloaded;

        WireDspEqWorkbench();
        HeadphoneWorkbench.ImportAutoEqRequested += () => OnImportAutoEqClick(this, new RoutedEventArgs());
        RoomCorrectionWorkbench.ImportIrRequested += () => OnLoadConvolutionIrClick(this, new RoutedEventArgs());
        DspNeoverbWorkbench.ParametersChanged += () =>
        {
            if (_boundVm != null) _boundVm.SyncFromNeoverbProcessor(_boundVm.ActiveNeoverbProcessor);
        };
        DspNeoverbWorkbench.ActiveEqTabChanged += tab =>
        {
            if (_boundVm != null) _boundVm.NeoverbActiveEqTab = tab;
        };
        DspNeoverbWorkbench.AdvancedExpandedChanged += exp =>
        {
            if (_boundVm != null) _boundVm.NeoverbAdvancedExpanded = exp;
        };
        DspNeoverbWorkbench.AssistantOpenChanged += open =>
        {
            if (_boundVm != null) _boundVm.NeoverbAssistantOpen = open;
        };
        Vst3RackWorkbench.ScanRequested += () => OnScanVst3Click(this, new RoutedEventArgs());
        Vst3RackWorkbench.LoadFileRequested += () => OnLoadVst3FileClick(this, new RoutedEventArgs());
        Vst3RackWorkbench.AddFolderRequested += OnAddVst3FolderClick;

        // Tunnel pointer handlers ensure Hold-to-Listen buttons reliably fire even when Button handles clicks internally.
        BtnHoldHeadroomBypass.AddHandler(InputElement.PointerPressedEvent, OnHoldHeadroomBypassPressed, RoutingStrategies.Tunnel);
        BtnHoldHeadroomBypass.AddHandler(InputElement.PointerReleasedEvent, OnHoldHeadroomBypassReleased, RoutingStrategies.Tunnel);
        BtnHoldHeadroomBypass.PointerExited += OnHoldHeadroomBypassExited;
        BtnHoldHeadroomBypass.PointerCaptureLost += OnHoldHeadroomBypassCaptureLost;
    }

    private DspViewModel? Vm => DataContext as DspViewModel;

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_boundVm != null)
        {
            _boundVm.PropertyChanged -= OnVmPropertyChanged;
            _boundVm.EqSpectrumTicked -= OnEqSpectrumTicked;
            _boundVm.ParametricEqStateSynced -= SyncEqWorkbenchFromVm;
            _boundVm.NeoverbStateSynced -= SyncNeoverbWorkbenchFromVm;
        }

        _boundVm = Vm;
        CompressorWorkbench.BindViewModel(_boundVm);
        MultibandWorkbench.BindViewModel(_boundVm);
        DeEsserWorkbench.BindViewModel(_boundVm);
        HeadphoneWorkbench.BindViewModel(_boundVm);
        SoundEffectsWorkbench.BindViewModel(_boundVm);
        RoomCorrectionWorkbench.BindViewModel(_boundVm);
        OutputSafetyWorkbench.BindViewModel(_boundVm);
        VolumeEqualizationWorkbench.BindViewModel(_boundVm);
        CrossfeedWorkbench.BindViewModel(_boundVm);
        StereoFieldWorkbench.BindViewModel(_boundVm);
        ChannelMatrixWorkbench.BindViewModel(_boundVm);
        SrcUpsamplingWorkbench.BindViewModel(_boundVm);
        SdmDsdWorkbench.BindViewModel(_boundVm);
        Vst3RackWorkbench.BindViewModel(_boundVm);
        if (_boundVm != null)
        {
            _boundVm.PropertyChanged += OnVmPropertyChanged;
            _boundVm.EqSpectrumTicked += OnEqSpectrumTicked;
            _boundVm.ParametricEqStateSynced += SyncEqWorkbenchFromVm;
            _boundVm.NeoverbStateSynced += SyncNeoverbWorkbenchFromVm;
            SyncEqWorkbenchFromVm();
            DspNeoverbWorkbench.BindProcessor(_boundVm.ActiveNeoverbProcessor);
            DspNeoverbWorkbench.ActiveEqTab = _boundVm.NeoverbActiveEqTab;
            DspNeoverbWorkbench.AdvancedExpanded = _boundVm.NeoverbAdvancedExpanded;
            DspNeoverbWorkbench.AssistantOpen = _boundVm.NeoverbAssistantOpen;
            IntPtr ownerHwnd = TopLevel.GetTopLevel(this)?.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
            if (ownerHwnd != IntPtr.Zero)
            {
                _boundVm.SetVst3OwnerHwnd(ownerHwnd);
            }
        }
    }

    private void SyncNeoverbWorkbenchFromVm()
    {
        if (_boundVm == null) return;
        DspNeoverbWorkbench.BindProcessor(_boundVm.ActiveNeoverbProcessor);
        DspNeoverbWorkbench.ActiveEqTab = _boundVm.NeoverbActiveEqTab;
        DspNeoverbWorkbench.AdvancedExpanded = _boundVm.NeoverbAdvancedExpanded;
        DspNeoverbWorkbench.AssistantOpen = _boundVm.NeoverbAssistantOpen;
    }

    private void OnViewLoaded(object? sender, RoutedEventArgs e)
    {
        Vm?.SetViewActive(true);
        IntPtr ownerHwnd = TopLevel.GetTopLevel(this)?.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero;
        if (ownerHwnd != IntPtr.Zero)
        {
            Vm?.SetVst3OwnerHwnd(ownerHwnd);
        }
        SyncEqWorkbenchFromVm();
        CompressorWorkbench.RefreshVisuals();
        MultibandWorkbench.RefreshVisuals();
        DeEsserWorkbench.RefreshVisuals();
        HeadphoneWorkbench.RefreshVisuals();
        SoundEffectsWorkbench.RefreshVisuals();
        RoomCorrectionWorkbench.RefreshVisuals();
        OutputSafetyWorkbench.RefreshVisuals();
        VolumeEqualizationWorkbench.RefreshVisuals();
        CrossfeedWorkbench.RefreshVisuals();
        StereoFieldWorkbench.RefreshVisuals();
        ChannelMatrixWorkbench.RefreshVisuals();
        SrcUpsamplingWorkbench.RefreshVisuals();
        SdmDsdWorkbench.RefreshVisuals();
        Vst3RackWorkbench.RefreshVisuals();
        DspNeoverbWorkbench.RefreshVisuals();
    }

    private void OnViewUnloaded(object? sender, RoutedEventArgs e)
    {
        Vm?.EndHoldBypass();
        Vm?.EndDeEsserAudition();
        Vm?.SetViewActive(false);
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_boundVm == null) return;

        if (e.PropertyName == nameof(DspViewModel.IsEqGraphicMode))
        {
            _suppressEqEvents = true;
            try
            {
                DspEqWorkbench.IsGraphicAssistantMode = _boundVm.IsEqGraphicMode;
            }
            finally
            {
                _suppressEqEvents = false;
            }
        }
        else if (e.PropertyName is nameof(DspViewModel.CalibrationEnabled)
                 or nameof(DspViewModel.CalibrationPreampDb)
                 or nameof(DspViewModel.SelectedHeadphone))
        {
            var cal = _boundVm.GetCalibrationContext();
            DspEqWorkbench.SetActiveHeadphoneCalibration(cal.Preset, cal.Enabled, cal.PreampDb, cal.PeakBoostDb);
        }
        else if (e.PropertyName == nameof(DspViewModel.NeoverbActiveEqTab))
        {
            DspNeoverbWorkbench.ActiveEqTab = _boundVm.NeoverbActiveEqTab;
        }
        else if (e.PropertyName == nameof(DspViewModel.NeoverbAdvancedExpanded))
        {
            DspNeoverbWorkbench.AdvancedExpanded = _boundVm.NeoverbAdvancedExpanded;
        }
        else if (e.PropertyName == nameof(DspViewModel.NeoverbAssistantOpen))
        {
            DspNeoverbWorkbench.AssistantOpen = _boundVm.NeoverbAssistantOpen;
        }
    }

    private void WireDspEqWorkbench()
    {
        DspEqWorkbench.ShowApplyOfflineDspButton = false;
        DspEqWorkbench.ShowAnalyzeTrackButton = true;

        DspEqWorkbench.BandsChanged += bands =>
        {
            if (Vm == null || _suppressEqEvents) return;
            Vm.ApplyParametricEq(bands, DspEqWorkbench.PreampDb, DspEqWorkbench.IsEqEnabled);
        };
        DspEqWorkbench.PreampChanged += preampDb =>
        {
            if (Vm == null || _suppressEqEvents) return;
            Vm.ApplyParametricEq(DspEqWorkbench.Bands, preampDb, DspEqWorkbench.IsEqEnabled);
        };
        DspEqWorkbench.EnabledChanged += enabled =>
        {
            if (Vm == null || _suppressEqEvents) return;
            Vm.ApplyParametricEq(DspEqWorkbench.Bands, DspEqWorkbench.PreampDb, enabled);
        };
        DspEqWorkbench.AbCompareToggled += isOriginal =>
        {
            Vm?.SetEqAbBypass(isOriginal);
        };
        DspEqWorkbench.ModeChanged += isGraphic =>
        {
            if (Vm != null && !_suppressEqEvents)
            {
                Vm.IsEqGraphicMode = isGraphic;
            }
        };
        DspEqWorkbench.ImportAutoEqRequested += OnImportParametricAutoEqClick;
        DspEqWorkbench.MixAssistantAnalyzeAudioRequested += () =>
        {
            if (Vm == null) return;
            DspEqWorkbench.SetMixAssistantProgress(isLearning: false, progress01: 0.2, statusText: Loc.T("正在分析当前播放流实时频响平衡..."));
            MixAssistantProfile profile = Vm.AnalyzeMixAssistantLiveAudio();
            if (profile.AnalyzedFrames > 0)
            {
                DspEqWorkbench.SetMixAssistantProfile(profile, autoApply: true);
            }
            else
            {
                DspEqWorkbench.SetMixAssistantProgress(isLearning: false, progress01: 0.0, statusText: Loc.T("请先播放曲目后再运行实时 Mix Assistant 分析"));
            }
        };
        DspEqWorkbench.MixAssistantLearnRequested += isLearning =>
        {
            if (Vm == null || !isLearning) return;
            MixAssistantProfile profile = Vm.AnalyzeMixAssistantLiveAudio();
            if (profile.AnalyzedFrames > 0)
            {
                DspEqWorkbench.SetMixAssistantProfile(profile, autoApply: true);
            }
            else
            {
                DspEqWorkbench.SetMixAssistantProgress(isLearning: false, progress01: 0.0, statusText: Loc.T("等待曲目播放后进行频谱学习..."));
            }
        };
    }

    private void SyncEqWorkbenchFromVm()
    {
        if (Vm == null) return;
        _suppressEqEvents = true;
        try
        {
            DspEqWorkbench.IsGraphicAssistantMode = Vm.IsEqGraphicMode;
            DspEqWorkbench.SetBands(Vm.ParametricEqBands, Vm.EqPreampDb, Vm.EqEnabled);
            var cal = Vm.GetCalibrationContext();
            DspEqWorkbench.SetActiveHeadphoneCalibration(cal.Preset, cal.Enabled, cal.PreampDb, cal.PeakBoostDb);
            float[] spec64 = new float[64];
            DspEqWorkbench.UpdateSpectrum(Vm.TryGetCurrentSpectrum64(spec64) ? spec64 : null);
        }
        finally
        {
            _suppressEqEvents = false;
        }
    }

    private void OnEqSpectrumTicked(float[]? spectrum)
    {
        DspEqWorkbench.UpdateSpectrum(spectrum);
    }

    private async void OnImportParametricAutoEqClick()
    {
        if (Vm == null) return;
        TopLevel? top = TopLevel.GetTopLevel(this);
        if (top == null) return;

        var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择 AutoEq / EqualizerAPO ParametricEQ 文本",
            AllowMultiple = false,
            FileTypeFilter = new List<FilePickerFileType>
            {
                new("AutoEq 文本文件 (*.txt)") { Patterns = new[] { "*.txt", "*.csv" } },
                new("所有文件 (*.*)") { Patterns = new[] { "*.*" } }
            }
        });

        if (files != null && files.Count > 0)
        {
            string? path = files[0].TryGetLocalPath();
            if (!string.IsNullOrEmpty(path))
            {
                string content = await File.ReadAllTextAsync(path);
                if (Vm.ImportAutoEqToParametricBands(content))
                {
                    SyncEqWorkbenchFromVm();
                }
            }
        }
    }

    private async void OnAddVst3FolderClick()
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null || Vm == null) return;

        var folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "选择 VST3 插件扫描目录",
            AllowMultiple = false
        });

        if (folders != null && folders.Count > 0)
        {
            string? path = folders[0].TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(path) && Vm.AddVst3Folder(path))
            {
                await Vm.ScanVst3PluginsAsync();
            }
        }
    }

    private void OnSelectModuleClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string key })
        {
            Vm?.SelectModule(key);
        }
    }

    private void OnResetAllDspClick(object? sender, RoutedEventArgs e)
    {
        Vm?.ResetAllDsp();
    }

    // EQ Presets
    private void OnResetEqClick(object? sender, RoutedEventArgs e) => Vm?.ResetEq();
    private void OnBassBoostClick(object? sender, RoutedEventArgs e) => Vm?.ApplyBassBoost();
    private void OnVocalBoostClick(object? sender, RoutedEventArgs e) => Vm?.ApplyVocalBoost();
    private void OnPopEqClick(object? sender, RoutedEventArgs e) => Vm?.ApplyPopEqPreset();
    private void OnRockEqClick(object? sender, RoutedEventArgs e) => Vm?.ApplyRockEqPreset();

    // Headroom Hold-to-Listen Bypass & Presets
    private void OnHeadroomStepDownClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) Vm.HeadroomDb -= 0.5;
    }

    private void OnHeadroomStepUpClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) Vm.HeadroomDb += 0.5;
    }

    private void OnHeadroomPresetClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string s } && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double db))
        {
            Vm?.SetHeadroomPreset(db);
        }
    }

    private void OnHoldHeadroomBypassPressed(object? sender, PointerPressedEventArgs e) => Vm?.BeginHoldBypass();
    private void OnHoldHeadroomBypassReleased(object? sender, PointerReleasedEventArgs e) => Vm?.EndHoldBypass();
    private void OnHoldHeadroomBypassExited(object? sender, PointerEventArgs e) => Vm?.EndHoldBypass();
    private void OnHoldHeadroomBypassCaptureLost(object? sender, PointerCaptureLostEventArgs e) => Vm?.EndHoldBypass();

    // ReplayGain, Compressor, Multiband, De-Esser, Limiter, Safety
    private void OnReplayGainPresetClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string s } && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double lufs))
        {
            Vm?.SetReplayGainTargetPreset(lufs);
        }
    }

    private void OnScanReplayGainClick(object? sender, RoutedEventArgs e) => Vm?.ScanCurrentBufferLoudness();
    private void OnResetCompressorClick(object? sender, RoutedEventArgs e) => Vm?.ResetCompressor();

    private void OnMultibandPresetClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string id })
        {
            Vm?.ApplyMultibandPreset(id);
        }
    }

    private void OnResetLimiterHistoryClick(object? sender, RoutedEventArgs e) => Vm?.ResetLimiterHistory();

    private async void OnSoftResetEngineClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null)
        {
            await Vm.SoftResetEngineAsync();
        }
    }

    // AutoEq & FIR Convolution File Pickers
    private async void OnImportAutoEqClick(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择 AutoEq / EqualizerAPO ParametricEQ 文本",
            AllowMultiple = false,
            FileTypeFilter = new List<FilePickerFileType>
            {
                new("AutoEq 文本文件 (*.txt)") { Patterns = new[] { "*.txt" } },
                new("所有文件 (*.*)") { Patterns = new[] { "*.*" } }
            }
        });

        if (files != null && files.Count > 0)
        {
            Vm?.ImportAutoEqFile(files[0].Path.LocalPath);
        }
    }

    private async void OnLoadConvolutionIrClick(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择 FIR 脉冲响应文件 (IR)",
            AllowMultiple = false,
            FileTypeFilter = new List<FilePickerFileType>
            {
                new("脉冲响应与滤波器包 (*.wav, *.flac, *.aiff, *.zip, *.cfg)")
                {
                    Patterns = new[] { "*.wav", "*.flac", "*.aiff", "*.aif", "*.m4a", "*.zip", "*.cfg" }
                },
                new("所有文件 (*.*)") { Patterns = new[] { "*.*" } }
            }
        });

        if (files != null && files.Count > 0)
        {
            Vm?.LoadConvolutionFile(files[0].Path.LocalPath);
        }
    }

    private void OnClearConvolutionIrClick(object? sender, RoutedEventArgs e) => Vm?.ClearConvolution();

    // Sound Effects, Timbre, Neoverb, Spatial & Channel
    private void OnQuickTimbreClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string preset })
        {
            Vm?.ApplyQuickTimbrePreset(preset);
        }
    }

    private void OnNeoverbAssistantClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string style })
        {
            Vm?.ApplyNeoverbAssistant(style);
        }
    }

    private void OnCrossfeedPresetClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string tag })
        {
            switch (tag)
            {
                case "light": Vm?.ApplyCrossfeedPreset(0.25, 850.0); break;
                case "natural": Vm?.ApplyCrossfeedPreset(0.45, 700.0); break;
                case "strong": Vm?.ApplyCrossfeedPreset(0.70, 650.0); break;
                case "speaker": Vm?.ApplyCrossfeedPreset(0.85, 550.0); break;
            }
        }
    }

    private void OnStereoWidthPresetClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string s } && double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double width))
        {
            Vm?.ApplyStereoWidthPreset(width);
        }
    }

    private void OnTrimLeftChannelClick(object? sender, RoutedEventArgs e) => Vm?.TrimChannelSide(true);
    private void OnTrimRightChannelClick(object? sender, RoutedEventArgs e) => Vm?.TrimChannelSide(false);
    private void OnSwapChannelCompClick(object? sender, RoutedEventArgs e) => Vm?.SwapChannelCompensation();
    private void OnResetChannelToolClick(object? sender, RoutedEventArgs e) => Vm?.ResetChannelTool();

    // Device & Diagnostics
    private void OnRefreshDevicesClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null)
        {
            _ = Vm.RefreshDevicesAndDiagnosticsAsync(forceDeviceEnum: true);
        }
    }
    private void OnApplyOutputDeviceClick(object? sender, RoutedEventArgs e) => Vm?.ApplyOutputDevice();

    // VST3 Rack & Native Editor
    private async void OnScanVst3Click(object? sender, RoutedEventArgs e)
    {
        if (Vm != null)
        {
            await Vm.ScanVst3PluginsAsync();
        }
    }

    private async void OnLoadVst3FileClick(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择 VST3 插件 (.vst3)",
            AllowMultiple = false,
            FileTypeFilter = new List<FilePickerFileType>
            {
                new("VST3 插件 (*.vst3)") { Patterns = new[] { "*.vst3" } },
                new("所有文件 (*.*)") { Patterns = new[] { "*.*" } }
            }
        });

        if (files != null && files.Count > 0)
        {
            Vm?.LoadVst3PluginFile(files[0].Path.LocalPath);
        }
    }

    private void OnRemoveVst3PluginClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: Vst3PluginItemViewModel item })
        {
            Vm?.RemoveVst3Plugin(item);
        }
    }

    private void OnOpenVst3EditorClick(object? sender, RoutedEventArgs e) => Vm?.OpenSelectedVst3Editor();
    private void OnCloseVst3EditorClick(object? sender, RoutedEventArgs e) => Vm?.CloseVst3Editor();
}
