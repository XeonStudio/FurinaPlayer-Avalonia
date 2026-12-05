using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Text;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using FurinaPlayer.Audio.Dsp;
using FurinaPlayer.Avalonia.ViewModels;

namespace FurinaPlayer.Avalonia.Views;

public partial class NowPlayingPageView : UserControl
{
    private NowPlayingViewModel? _subscribedVm;
    private bool _isSeeking;
    private Slider? _activeSeekSlider;

    public NowPlayingPageView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        if (DawWaveformSpectrogram != null)
        {
            DawWaveformSpectrogram.SeekRequested += ratio => Vm?.SeekByRatio(ratio);
        }
    }

    private NowPlayingViewModel? Vm => DataContext as NowPlayingViewModel;

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_subscribedVm != null)
        {
            _subscribedVm.PropertyChanged -= OnViewModelPropertyChanged;
            _subscribedVm = null;
        }

        if (DataContext is NowPlayingViewModel vm)
        {
            _subscribedVm = vm;
            _subscribedVm.PropertyChanged += OnViewModelPropertyChanged;
        }
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(NowPlayingViewModel.ActiveLyricIndex) && Vm != null)
        {
            int idx = Vm.ActiveLyricIndex;
            if (idx >= 0 && idx < Vm.Lyrics.Count)
            {
                ClassicLyricsListBox?.ScrollIntoView(Vm.Lyrics[idx]);
                DawLyricsListBox?.ScrollIntoView(Vm.Lyrics[idx]);
                PptLyricsListBox?.ScrollIntoView(Vm.Lyrics[idx]);
            }
        }
    }

    private void OnSelectClassicClick(object? sender, RoutedEventArgs e)
    {
        Vm?.SetTheme(NowPlayingThemeMode.Classic);
    }

    private void OnSelectAuditionClick(object? sender, RoutedEventArgs e)
    {
        Vm?.SetTheme(NowPlayingThemeMode.AuditionDaw);
    }

    private void OnSelectPowerPointClick(object? sender, RoutedEventArgs e)
    {
        Vm?.SetTheme(NowPlayingThemeMode.PowerPoint);
    }

    private void OnCycleModeClick(object? sender, RoutedEventArgs e)
    {
        Vm?.MiniPlayerVm.ToggleMode();
    }

    private void OnPreviousClick(object? sender, RoutedEventArgs e)
    {
        Vm?.MiniPlayerVm.Previous();
    }

    private void OnPlayPauseClick(object? sender, RoutedEventArgs e)
    {
        Vm?.MiniPlayerVm.TogglePlayPause();
    }

    private void OnNextClick(object? sender, RoutedEventArgs e)
    {
        Vm?.MiniPlayerVm.Next();
    }

    private void OnSpeedClick(object? sender, RoutedEventArgs e)
    {
        Vm?.CyclePlaybackSpeed();
    }

    private void OnEqQuickClick(object? sender, RoutedEventArgs e)
    {
        if (VisualRoot is MainWindow mw && mw.DataContext is MainViewModel mainVm)
        {
            mainVm.NavigateTo(PageKind.DspEffects);
        }
    }

    private void OnLyricItemTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: LyricDisplayItem item })
        {
            Vm?.SeekToLyric(item);
        }
    }

    private async void OnImportLyricsClick(object? sender, RoutedEventArgs e)
    {
        var topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null || Vm == null) return;

        var files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择本地歌词文件 (.lrc / .yrc / .txt)",
            AllowMultiple = false,
            FileTypeFilter = new List<FilePickerFileType>
            {
                new("歌词文件 (*.lrc, *.yrc, *.txt)")
                {
                    Patterns = new[] { "*.lrc", "*.yrc", "*.txt" }
                },
                new("所有文件 (*.*)")
                {
                    Patterns = new[] { "*.*" }
                }
            }
        });

        if (files == null || files.Count == 0) return;

        var file = files[0];
        string? localPath = file.TryGetLocalPath();
        if (!string.IsNullOrWhiteSpace(localPath) && File.Exists(localPath))
        {
            await Vm.ImportLocalLyricsAsync(localPath);
            return;
        }

        await using var stream = await file.OpenReadAsync();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        string content = await reader.ReadToEndAsync();
        string hint = file.Name.EndsWith(".yrc", StringComparison.OrdinalIgnoreCase) ? "yrc" : "local-lrc";
        Vm.ImportLyricsContent(content, hint);
    }

    private void OnPptStylePresetClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: PptStylePreset preset })
        {
            Vm?.SelectPptStyle(preset.Id);
        }
    }

    private void OnPptSlideItemTapped(object? sender, TappedEventArgs e)
    {
        if (sender is Control { DataContext: PptSlideItem slide })
        {
            Vm?.PlaySlideTrack(slide);
        }
    }

    private void OnSeekSliderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        _isSeeking = true;
        _activeSeekSlider = sender as Slider;
        Vm?.MiniPlayerVm.StartSeek();
    }

    private void OnSeekSliderPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        FinishSeek(sender as Slider);
    }

    private void OnSeekSliderPointerCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        FinishSeek(sender as Slider);
    }

    private void FinishSeek(Slider? slider)
    {
        if (!_isSeeking) return;
        _isSeeking = false;
        var target = slider ?? _activeSeekSlider;
        _activeSeekSlider = null;
        if (target != null)
        {
            Vm?.MiniPlayerVm.EndSeek(target.Value);
        }
    }

    private void OnDawTabTracksClick(object? sender, RoutedEventArgs e) => Vm?.SelectDawListTab("tracks");
    private void OnDawTabHistoryClick(object? sender, RoutedEventArgs e) => Vm?.SelectDawListTab("history");

    private void OnDawTrackDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (sender is ListBox { SelectedItem: DawTrackRowItem row })
        {
            Vm?.PlayDawTrack(row.Track);
        }
    }

    private void OnDawJumpStartClick(object? sender, RoutedEventArgs e) => Vm?.SeekByRatio(0.0);
    private void OnDawSeekBack5Click(object? sender, RoutedEventArgs e) => Vm?.SeekRelativeSeconds(-5.0);
    private void OnDawSeekForward5Click(object? sender, RoutedEventArgs e) => Vm?.SeekRelativeSeconds(5.0);
    private void OnDawZoomInClick(object? sender, RoutedEventArgs e) => Vm?.DawZoomIn();
    private void OnDawZoomOutClick(object? sender, RoutedEventArgs e) => Vm?.DawZoomOut();
    private void OnDawZoomResetClick(object? sender, RoutedEventArgs e) => Vm?.DawZoomReset();
    private void OnDawRealtimeModeClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.DawEnvelopeFineMode = false; }
    private void OnDawFineModeClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.DawEnvelopeFineMode = true; }
    private void OnToggleWaveScaleClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.DawUseDbScale = !Vm.DawUseDbScale; }
    private void OnDawResetLoudnessClick(object? sender, RoutedEventArgs e) => Vm?.ResetInsightLoudness();

    private void OnToggleDawSidebarClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.ShowDawLeftSidebar = !Vm.ShowDawLeftSidebar; }
    private void OnToggleDawInsightClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.ShowDawInsight = !Vm.ShowDawInsight; }
    private void OnToggleDawLyricsClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.ShowDawLyrics = !Vm.ShowDawLyrics; }

    private void OnDawViewBothClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        Vm.ShowDawWaveform = true;
        Vm.ShowDawSpectrogram = true;
    }

    private void OnDawViewWaveOnlyClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        Vm.ShowDawWaveform = true;
        Vm.ShowDawSpectrogram = false;
    }

    private void OnDawViewSpecOnlyClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        Vm.ShowDawWaveform = false;
        Vm.ShowDawSpectrogram = true;
    }

    private void OnSoundFieldPolarSampleClick(object? sender, RoutedEventArgs e) => Vm?.SelectSoundFieldMode("PolarSample");
    private void OnSoundFieldPolarLevelClick(object? sender, RoutedEventArgs e) => Vm?.SelectSoundFieldMode("PolarLevel");
    private void OnSoundFieldLissajousClick(object? sender, RoutedEventArgs e) => Vm?.SelectSoundFieldMode("Lissajous");

    private void OnSpectrumCurveClick(object? sender, RoutedEventArgs e) => Vm?.SelectSpectrumMode("Curve");
    private void OnSpectrumOctaveClick(object? sender, RoutedEventArgs e) => Vm?.SelectSpectrumMode("Octave");
    private void OnSpectrumAverageClick(object? sender, RoutedEventArgs e) => Vm?.SelectSpectrumMode("Average");
    private void OnToggleSpectrumPeakClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.InsightSpectrumPeakHold = !Vm.InsightSpectrumPeakHold; }
    private void OnToggleSpectrumTiltClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.InsightSpectrumTiltEnabled = !Vm.InsightSpectrumTiltEnabled; }

    private void OnOpenInsightSettingsClick(object? sender, RoutedEventArgs e) => Vm?.OpenDawDialog(DawSecondaryDialog.InsightSettings);
    private void OnOpenSignalChainClick(object? sender, RoutedEventArgs e) => Vm?.OpenDawDialog(DawSecondaryDialog.SignalChainDetails);
    private void OnOpenAboutDawClick(object? sender, RoutedEventArgs e) => Vm?.OpenDawDialog(DawSecondaryDialog.AboutDaw);
    private void OnCloseDawDialogClick(object? sender, RoutedEventArgs e) => Vm?.CloseDawDialog();

    private void OnTargetStreamingClick(object? sender, RoutedEventArgs e) => Vm?.SetInsightTargetPreset(InsightTargetPreset.StreamingMinus14);
    private void OnTargetAppleClick(object? sender, RoutedEventArgs e) => Vm?.SetInsightTargetPreset(InsightTargetPreset.AppleMinus16);
    private void OnTargetBroadcastClick(object? sender, RoutedEventArgs e) => Vm?.SetInsightTargetPreset(InsightTargetPreset.EbuR128Minus23);
    private void OnTargetAtscClick(object? sender, RoutedEventArgs e) => Vm?.SetInsightTargetPreset(InsightTargetPreset.AtscA85Minus24);
    private void OnTargetMasteringClick(object? sender, RoutedEventArgs e) => Vm?.SetInsightTargetPreset(InsightTargetPreset.CdLoudMinus9);

    // PowerPoint Ribbon, Workspace, Zoom & Secondary Dialog Handlers
    private void OnPptRibbonTabClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string tab })
        {
            Vm?.SelectPptRibbonTab(tab);
        }
    }

    private void OnTogglePptWorkspaceThemeClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) Vm.PptIsDarkWorkspace = !Vm.PptIsDarkWorkspace;
    }

    private void OnPptResetBackgroundClick(object? sender, RoutedEventArgs e) => Vm?.ResetPptBackground();
    private void OnPptZoomInClick(object? sender, RoutedEventArgs e) => Vm?.PptZoomIn();
    private void OnPptZoomOutClick(object? sender, RoutedEventArgs e) => Vm?.PptZoomOut();
    private void OnPptZoomFitClick(object? sender, RoutedEventArgs e) => Vm?.PptZoomFit();
    private void OnPptZoom100Click(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.PptZoomPercent = 100.0; }
    private void OnPptLyricFontUpClick(object? sender, RoutedEventArgs e) => Vm?.IncreasePptLyricFont();
    private void OnPptLyricFontDownClick(object? sender, RoutedEventArgs e) => Vm?.DecreasePptLyricFont();
    private void OnTogglePptSidebarClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.ShowPptSidebar = !Vm.ShowPptSidebar; }
    private void OnTogglePptNotesClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.ShowPptNotes = !Vm.ShowPptNotes; }
    private void OnTogglePptStageModeClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.PptStageModeEnabled = !Vm.PptStageModeEnabled; }
    private void OnPptClearSearchClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.PptSearchQuery = string.Empty; }
    private void OnMuteToggleClick(object? sender, RoutedEventArgs e) => Vm?.MiniPlayerVm.ToggleMute();

    private async void OnPptCopyTitleClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard != null)
        {
            await clipboard.SetTextAsync($"{Vm.DawActiveTitle} - {Vm.DawActiveArtist}");
        }
    }

    private void OnOpenPptBackstageClick(object? sender, RoutedEventArgs e) => Vm?.OpenPptBackstage("info");
    private void OnOpenPptBackstageQueuesClick(object? sender, RoutedEventArgs e) => Vm?.OpenPptBackstage("playlists");
    private void OnOpenPptBackstageOptionsClick(object? sender, RoutedEventArgs e) => Vm?.OpenPptBackstage("options");
    private void OnOpenPptBackstageAboutClick(object? sender, RoutedEventArgs e) => Vm?.OpenPptBackstage("about");
    private void OnOpenPptCommentsClick(object? sender, RoutedEventArgs e) => Vm?.OpenPptComments();
    private void OnClosePptDialogClick(object? sender, RoutedEventArgs e) => Vm?.ClosePptDialog();

    private void OnPptBackstageTabClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string tab })
        {
            Vm?.SelectPptBackstageTab(tab);
        }
    }

    private async void OnPptCopyLyricsClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard != null) await clipboard.SetTextAsync(Vm.BuildFullLyricsCopyText());
    }

    private async void OnPptCopyArtistClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard != null) await clipboard.SetTextAsync(Vm.DawActiveArtist);
    }

    private async void OnPptCopyMetaClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard != null) await clipboard.SetTextAsync(Vm.BuildTrackMetaJson());
    }

    private async void OnPptCopyTimecodeClick(object? sender, RoutedEventArgs e)
    {
        if (Vm == null) return;
        var clipboard = TopLevel.GetTopLevel(this)?.Clipboard;
        if (clipboard != null) await clipboard.SetTextAsync(Vm.DawTimecode);
    }

    private void OnPptResetLayoutClick(object? sender, RoutedEventArgs e) => Vm?.ResetPptLayout();
    private void OnPptToggleBoldClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.PptLyricBold = !Vm.PptLyricBold; }
    private void OnPptToggleItalicClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.PptLyricItalic = !Vm.PptLyricItalic; }
    private void OnPptToggleUnderlineClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.PptLyricUnderline = !Vm.PptLyricUnderline; }
    private void OnPptToggleShadowClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.PptLyricShadowEnabled = !Vm.PptLyricShadowEnabled; }
    private void OnPptAlignLeftClick(object? sender, RoutedEventArgs e) => Vm?.SetPptLyricAlign("left");
    private void OnPptAlignCenterClick(object? sender, RoutedEventArgs e) => Vm?.SetPptLyricAlign("center");
    private void OnPptAlignRightClick(object? sender, RoutedEventArgs e) => Vm?.SetPptLyricAlign("right");
    private void OnPptToggleTranslationClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.PptShowTranslation = !Vm.PptShowTranslation; }
    private void OnPptRefreshLyricsClick(object? sender, RoutedEventArgs e) => Vm?.RefreshCurrentLyrics();
    private void OnPptSeekEndNearClick(object? sender, RoutedEventArgs e) => Vm?.SeekToEndNear();
    private void OnPptToggleSlideshowClick(object? sender, RoutedEventArgs e) => Vm?.TogglePptSlideshow();
    private void OnOpenPptShortcutsClick(object? sender, RoutedEventArgs e) => Vm?.OpenPptShortcuts();
    private void OnPptLightThemeClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.PptIsDarkWorkspace = false; }
    private void OnPptDarkThemeClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.PptIsDarkWorkspace = true; }
    private void OnPptMaxVolumeClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.MiniPlayerVm.Volume = 100; }

    private void OnPptSetActiveColorClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string hex })
        {
            Vm?.SetPptLyricActiveColor(hex);
        }
    }

    private void OnPptSetTextColorClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string hex })
        {
            Vm?.SetPptLyricTextColor(hex);
        }
    }

    // Apple Music Classic View & Secondary Modal Handlers
    private void OnAmCoverTapped(object? sender, TappedEventArgs e) => Vm?.MiniPlayerVm.TogglePlayPause();

    private async void OnAmToggleFavoriteClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null)
        {
            await Vm.ToggleCurrentTrackFavoriteAsync();
        }
    }

    private void OnAmToggleShuffleClick(object? sender, RoutedEventArgs e) => Vm?.ToggleShuffleMode();
    private void OnAmCycleRepeatClick(object? sender, RoutedEventArgs e) => Vm?.CycleRepeatMode();
    private void OnOpenAmMoreClick(object? sender, RoutedEventArgs e) => Vm?.OpenAmDialog(AmSecondaryDialog.MoreMenu);
    private void OnOpenAmQueueClick(object? sender, RoutedEventArgs e) => Vm?.OpenAmDialog(AmSecondaryDialog.QueueDrawer);
    private void OnOpenAmAudioSpecClick(object? sender, RoutedEventArgs e) => Vm?.OpenAmDialog(AmSecondaryDialog.AudioSpec);
    private void OnCloseAmDialogClick(object? sender, RoutedEventArgs e) => Vm?.CloseAmDialog();
    private void OnAmFontUpClick(object? sender, RoutedEventArgs e) => Vm?.IncreaseAmLyricFont();
    private void OnAmFontDownClick(object? sender, RoutedEventArgs e) => Vm?.DecreaseAmLyricFont();
    private void OnAmToggleAlignClick(object? sender, RoutedEventArgs e) => Vm?.ToggleAmAlignLyrics();
    private void OnAmToggleTranslationClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.AmShowTranslation = !Vm.AmShowTranslation; }
    private void OnAmToggleFluidMotionClick(object? sender, RoutedEventArgs e) { if (Vm != null) Vm.AmFluidMotionEnabled = !Vm.AmFluidMotionEnabled; }

    private void OnAmSetSpeedClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { Tag: string raw } && double.TryParse(raw, out double speed))
        {
            Vm?.SetPlaybackSpeed(speed);
        }
    }
}
