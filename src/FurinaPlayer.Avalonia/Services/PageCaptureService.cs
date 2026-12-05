using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using FurinaPlayer.Avalonia.ViewModels;
using FurinaPlayer.Avalonia.Views;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.Services;

/// <summary>
/// Automated 1980x1080 offscreen/real-window visual capture pipeline for Phase 6 verification.
/// Enforces 1% internal audio engine safety volume and restores original theme/language without persisting.
/// </summary>
public static class PageCaptureService
{
    public const int CaptureWidth = 1980;
    public const int CaptureHeight = 1080;

    private sealed record CaptureStep(string FileName, string Description, Action Action);

    public static async Task<int> CaptureAllPagesAsync(
        IClassicDesktopStyleApplicationLifetime desktop,
        MainWindow mainWindow,
        MainViewModel mainVm,
        string outputDir)
    {
        ArgumentNullException.ThrowIfNull(desktop);
        ArgumentNullException.ThrowIfNull(mainWindow);
        ArgumentNullException.ThrowIfNull(mainVm);

        if (string.IsNullOrWhiteSpace(outputDir))
        {
            throw new ArgumentException("Output directory cannot be null or empty.", nameof(outputDir));
        }

        Directory.CreateDirectory(outputDir);

        string originalTheme = ThemeService.CurrentThemeMode;
        string originalLanguage = Loc.CurrentLanguage;
        int errors = 0;
        var report = new StringBuilder();
        var stopwatch = Stopwatch.StartNew();

        void Log(string message)
        {
            Console.WriteLine($"[CAPTURE] {message}");
        }

        void OnUnhandledException(object? sender, UnhandledExceptionEventArgs e)
        {
            errors++;
            string err = $"[CAPTURE UNHANDLED] {e.ExceptionObject}";
            Console.WriteLine(err);
            report.AppendLine(err);
        }

        // Enforce 1% internal engine volume safety cap without touching Windows system volume.
        if (App.AudioEngine != null)
        {
            App.AudioEngine.Volume = 1;
        }
        mainVm.MiniPlayerVm.Volume = 1;

        AppDomain.CurrentDomain.UnhandledException += OnUnhandledException;

        try
        {
            report.AppendLine("FurinaPlayer Avalonia - 1980x1080 Page Capture Verification Report");
            report.AppendLine($"Timestamp (UTC): {DateTime.UtcNow:O}");
            report.AppendLine($"Output Directory: {outputDir}");
            report.AppendLine($"Original Theme: {originalTheme} | Original Language: {originalLanguage}");
            report.AppendLine($"Safe Internal Volume: {App.AudioEngine?.Volume ?? mainVm.MiniPlayerVm.Volume}%");
            report.AppendLine(new string('-', 96));

            await Task.Delay(350);

            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                mainWindow.WindowState = WindowState.Normal;
                mainWindow.CanResize = true;
                mainWindow.Width = CaptureWidth;
                mainWindow.Height = CaptureHeight;
                mainWindow.Show();
                mainWindow.Measure(new Size(CaptureWidth, CaptureHeight));
                mainWindow.Arrange(new Rect(0, 0, CaptureWidth, CaptureHeight));
                mainWindow.UpdateLayout();
            }, DispatcherPriority.Render);

            await Dispatcher.UIThread.InvokeAsync(() => { }, DispatcherPriority.Render);
            await Task.Delay(250);

            var steps = new List<CaptureStep>
            {
                new("01_home.png", "PageKind.Home (liquid-glass)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.LiquidGlassMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.Home);
                }),
                new("02_albums.png", "PageKind.Albums", () =>
                {
                    mainVm.NavigateTo(PageKind.Albums);
                }),
                new("03_songs.png", "PageKind.Songs", () =>
                {
                    mainVm.NavigateTo(PageKind.Songs);
                }),
                new("04_favorites.png", "PageKind.Favorites", () =>
                {
                    mainVm.NavigateTo(PageKind.Favorites);
                }),
                new("05_streaming.png", "PageKind.Streaming", () =>
                {
                    mainVm.NavigateTo(PageKind.Streaming);
                }),
                new("06_nowplaying_classic.png", "PageKind.NowPlaying (Classic)", () =>
                {
                    mainVm.NavigateTo(PageKind.NowPlaying);
                    mainVm.NowPlayingVm.CurrentTheme = NowPlayingThemeMode.Classic;
                }),
                new("07_nowplaying_audition.png", "PageKind.NowPlaying (AuditionDaw)", () =>
                {
                    mainVm.NavigateTo(PageKind.NowPlaying);
                    mainVm.NowPlayingVm.CurrentTheme = NowPlayingThemeMode.AuditionDaw;
                }),
                new("08_nowplaying_powerpoint.png", "PageKind.NowPlaying (PowerPoint)", () =>
                {
                    mainVm.NavigateTo(PageKind.NowPlaying);
                    mainVm.NowPlayingVm.CurrentTheme = NowPlayingThemeMode.PowerPoint;
                }),
                new("09_editor.png", "PageKind.AudioEditor (Waveform)", () =>
                {
                    mainVm.NavigateTo(PageKind.AudioEditor);
                    mainVm.EditorVm.SelectCategory("waveform");
                }),
                new("09b_editor_insight.png", "PageKind.AudioEditor (InsightPro)", () =>
                {
                    mainVm.NavigateTo(PageKind.AudioEditor);
                    mainVm.EditorVm.SelectCategory("insight");
                }),
                new("09c_editor_eq.png", "PageKind.AudioEditor (ParametricEQ)", () =>
                {
                    mainVm.NavigateTo(PageKind.AudioEditor);
                    mainVm.EditorVm.SelectCategory("eq");
                    mainVm.EditorVm.IsEqGraphicMode = false;
                }),
                new("09d_editor_mix_assistant.png", "PageKind.AudioEditor (MixAssistant)", () =>
                {
                    mainVm.NavigateTo(PageKind.AudioEditor);
                    mainVm.EditorVm.SelectCategory("eq");
                    mainVm.EditorVm.IsEqGraphicMode = true;
                }),
                new("09e_editor_effects.png", "PageKind.AudioEditor (Effects)", () =>
                {
                    mainVm.NavigateTo(PageKind.AudioEditor);
                    mainVm.EditorVm.SelectCategory("effects");
                }),
                new("09f_editor_vst.png", "PageKind.AudioEditor (VST3 Rack)", () =>
                {
                    mainVm.NavigateTo(PageKind.AudioEditor);
                    mainVm.EditorVm.SelectCategory("vst");
                }),
                new("10_dsp_parameq.png", "PageKind.DspEffects (param_eq)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("param_eq");
                    mainVm.DspVm.IsEqGraphicMode = false;
                }),
                new("10b_dsp_mix_assistant.png", "PageKind.DspEffects (param_eq - Mix Assistant)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("param_eq");
                    mainVm.DspVm.IsEqGraphicMode = true;
                }),
                new("10c_dsp_headphone.png", "PageKind.DspEffects (headphone - Vendors Grid)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("headphone");
                    mainVm.DspVm.RequestHeadphoneViewNavigation(null, null);
                }),
                new("10e_dsp_sound_effects.png", "PageKind.DspEffects (sound_effects - 32 Matrix)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("sound_effects");
                    mainVm.DspVm.SelectedSoundEffectCategory = "全部";
                }),
                new("10f_dsp_neoverb.png", "PageKind.DspEffects (neoverb - Blend Pad + Pre EQ)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("neoverb");
                    mainVm.DspVm.NeoverbActiveEqTab = 0;
                    mainVm.DspVm.NeoverbAdvancedExpanded = false;
                    mainVm.DspVm.NeoverbAssistantOpen = false;
                }),
                new("10f2_dsp_neoverb_advanced.png", "PageKind.DspEffects (neoverb - Advanced Matrix)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("neoverb");
                    mainVm.DspVm.NeoverbActiveEqTab = 0;
                    mainVm.DspVm.NeoverbAdvancedExpanded = true;
                    mainVm.DspVm.NeoverbAssistantOpen = false;
                }),
                new("11_dsp_headroom.png", "PageKind.DspEffects (headroom)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("headroom");
                }),
                new("12_dsp_compressor.png", "PageKind.DspEffects (compressor)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("compressor");
                    mainVm.DspVm.IsCompressorAdvancedMode = false;
                }),
                new("12b_dsp_compressor_advanced.png", "PageKind.DspEffects (compressor - 高级检测与联动)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("compressor");
                    mainVm.DspVm.IsCompressorAdvancedMode = true;
                }),
                new("12c_dsp_multiband.png", "PageKind.DspEffects (multiband - 中频)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("multiband");
                    mainVm.DspVm.SelectedMultibandBandIndex = 1;
                }),
                new("12d_dsp_deesser.png", "PageKind.DspEffects (deesser)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("deesser");
                }),
                new("12e_dsp_room.png", "PageKind.DspEffects (room)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("room");
                }),
                new("12f_dsp_safety.png", "PageKind.DspEffects (safety)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("safety");
                }),
                new("12g_dsp_level_gain.png", "PageKind.DspEffects (level_gain)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("level_gain");
                }),
                new("12h_dsp_crossfeed.png", "PageKind.DspEffects (crossfeed)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("crossfeed");
                }),
                new("12i_dsp_stereo_field.png", "PageKind.DspEffects (stereo_field)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("stereo_field");
                }),
                new("12l_dsp_channel_matrix.png", "PageKind.DspEffects (channel_matrix)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("channel_matrix");
                }),
                new("12j_dsp_vst3.png", "PageKind.DspEffects (vst3)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("vst3");
                }),
                new("12k_dsp_resampler.png", "PageKind.DspEffects (resampler)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("resampler");
                    mainVm.DspVm.SrcAdvancedExpanded = false;
                }),
                new("13_dsp_dsd.png", "PageKind.DspEffects (dsd active)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("dsd");
                    mainVm.DspVm.SdmModeIndex = 2;
                    mainVm.DspVm.SdmOsrIndex = 1;
                    mainVm.DspVm.SdmQualityProfileIndex = 2;
                    mainVm.DspVm.SdmExtraLoopIndex = 2;
                    mainVm.DspVm.SdmAdvancedExpanded = false;
                }),
                new("12m_dsp_device.png", "PageKind.DspEffects (device)", () =>
                {
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("device");
                }),
                new("14_converter.png", "PageKind.Converter (Toolbox Converter, Mode=0)", () =>
                {
                    mainVm.NavigateTo(PageKind.Converter);
                    mainVm.ConverterVm.ActiveModeIndex = 0;
                }),
                new("14b_toolbox_workbench.png", "PageKind.Converter (Toolbox Workbench, Mode=1)", () =>
                {
                    mainVm.NavigateTo(PageKind.Converter);
                    mainVm.ConverterVm.ActiveModeIndex = 1;
                }),
                new("15_hearing_test.png", "PageKind.Converter (Toolbox Hearing Test, Mode=2)", () =>
                {
                    mainVm.NavigateTo(PageKind.Converter);
                    mainVm.ConverterVm.ActiveModeIndex = 2;
                }),
                new("16_settings_dark.png", "PageKind.Settings (liquid-glass)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.LiquidGlassMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.Settings);
                }),
                new("17_settings_white_acrylic.png", "PageKind.Settings (white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.Settings);
                }),
                new("18_dsp_white_acrylic.png", "PageKind.DspEffects (param_eq + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("param_eq");
                    mainVm.DspVm.IsEqGraphicMode = false;
                }),
                new("18b_dsp_compressor_white_acrylic.png", "PageKind.DspEffects (compressor + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("compressor");
                    mainVm.DspVm.IsCompressorAdvancedMode = false;
                }),
                new("18c_dsp_multiband_white_acrylic.png", "PageKind.DspEffects (multiband + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("multiband");
                    mainVm.DspVm.SelectedMultibandBandIndex = 1;
                }),
                new("18d_dsp_headphone_white_acrylic.png", "PageKind.DspEffects (headphone Vendors + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("headphone");
                    mainVm.DspVm.RequestHeadphoneViewNavigation(null, null);
                }),
                new("10d_dsp_headphone_detail.png", "PageKind.DspEffects (headphone Model + Curve + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("headphone");
                    mainVm.DspVm.RequestHeadphoneViewNavigation("Sennheiser", "HD 650");
                }),
                new("18e_dsp_sound_effects_white_acrylic.png", "PageKind.DspEffects (sound_effects + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("sound_effects");
                    mainVm.DspVm.SelectedSoundEffectCategory = "全部";
                }),
                new("18f_dsp_sound_effects_timbre_white_acrylic.png", "PageKind.DspEffects (sound_effects Timbre + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("sound_effects");
                    mainVm.DspVm.SelectedSoundEffectCategory = "音色塑形";
                }),
                new("18g_dsp_neoverb_white_acrylic.png", "PageKind.DspEffects (neoverb Blend Pad + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("neoverb");
                    mainVm.DspVm.NeoverbActiveEqTab = 0;
                    mainVm.DspVm.NeoverbAdvancedExpanded = false;
                    mainVm.DspVm.NeoverbAssistantOpen = true;
                }),
                new("18h_dsp_neoverb_reverb_eq_white_acrylic.png", "PageKind.DspEffects (neoverb Advanced + Reverb EQ + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("neoverb");
                    mainVm.DspVm.NeoverbActiveEqTab = 1;
                    mainVm.DspVm.NeoverbAdvancedExpanded = true;
                    mainVm.DspVm.NeoverbAssistantOpen = false;
                }),
                new("18i_dsp_deesser_white_acrylic.png", "PageKind.DspEffects (deesser + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("deesser");
                }),
                new("18j_dsp_room_white_acrylic.png", "PageKind.DspEffects (room + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("room");
                }),
                new("18k_dsp_safety_white_acrylic.png", "PageKind.DspEffects (safety + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("safety");
                }),
                new("18l_dsp_level_gain_white_acrylic.png", "PageKind.DspEffects (level_gain + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("level_gain");
                }),
                new("18m_dsp_crossfeed_white_acrylic.png", "PageKind.DspEffects (crossfeed + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("crossfeed");
                }),
                new("18n_dsp_stereo_field_white_acrylic.png", "PageKind.DspEffects (stereo_field + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("stereo_field");
                }),
                new("18o_dsp_vst3_white_acrylic.png", "PageKind.DspEffects (vst3 + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("vst3");
                }),
                new("18p_dsp_resampler_white_acrylic.png", "PageKind.DspEffects (resampler + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("resampler");
                    mainVm.DspVm.SrcAdvancedExpanded = false;
                }),
                new("18q_dsp_resampler_ladder_white_acrylic.png", "PageKind.DspEffects (resampler + Ladder + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("resampler");
                    mainVm.DspVm.SrcAdvancedExpanded = true;
                }),
                new("18r_dsp_dsd_white_acrylic.png", "PageKind.DspEffects (dsd + white-acrylic)", () =>
                {
                    mainVm.DspVm.SrcAdvancedExpanded = false;
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("dsd");
                    mainVm.DspVm.SdmModeIndex = 0;
                    mainVm.DspVm.SdmOsrIndex = 1;
                    mainVm.DspVm.SdmQualityProfileIndex = 0;
                    mainVm.DspVm.SdmExtraLoopIndex = 0;
                    mainVm.DspVm.SdmAdvancedExpanded = false;
                }),
                new("18s_dsp_dsd_advanced_white_acrylic.png", "PageKind.DspEffects (dsd + Active + Advanced + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("dsd");
                    mainVm.DspVm.SdmModeIndex = 2;
                    mainVm.DspVm.SdmOsrIndex = 1;
                    mainVm.DspVm.SdmQualityProfileIndex = 2;
                    mainVm.DspVm.SdmExtraLoopIndex = 2;
                    mainVm.DspVm.SdmAdvancedExpanded = true;
                }),
                new("18t_dsp_channel_matrix_white_acrylic.png", "PageKind.DspEffects (channel_matrix + white-acrylic)", () =>
                {
                    mainVm.DspVm.SdmModeIndex = 0;
                    mainVm.DspVm.SdmOsrIndex = 1;
                    mainVm.DspVm.SdmQualityProfileIndex = 0;
                    mainVm.DspVm.SdmExtraLoopIndex = 0;
                    mainVm.DspVm.SdmAdvancedExpanded = false;
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("channel_matrix");
                }),
                new("18u_dsp_device_white_acrylic.png", "PageKind.DspEffects (device + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.DspEffects);
                    mainVm.DspVm.SelectModule("device");
                }),
                new("18v_toolbox_converter_white_acrylic.png", "PageKind.Converter (Toolbox Converter + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.Converter);
                    mainVm.ConverterVm.ActiveModeIndex = 0;
                }),
                new("18w_toolbox_workbench_white_acrylic.png", "PageKind.Converter (Toolbox Workbench + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.Converter);
                    mainVm.ConverterVm.ActiveModeIndex = 1;
                }),
                new("18x_toolbox_hearing_white_acrylic.png", "PageKind.Converter (Toolbox Hearing + white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.Converter);
                    mainVm.ConverterVm.ActiveModeIndex = 2;
                }),
                new("19_home_white_acrylic.png", "PageKind.Home (white-acrylic)", () =>
                {
                    mainVm.DspVm.SrcAdvancedExpanded = false;
                    mainVm.DspVm.SdmAdvancedExpanded = false;
                    mainVm.DspVm.NeoverbAdvancedExpanded = false;
                    mainVm.DspVm.NeoverbAssistantOpen = false;
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.Home);
                }),
                new("20_streaming_white_acrylic.png", "PageKind.Streaming (white-acrylic)", () =>
                {
                    ThemeService.ApplyTheme(ThemeService.WhiteAcrylicMode, null, persist: false);
                    mainVm.NavigateTo(PageKind.Streaming);
                })
            };

            foreach (CaptureStep step in steps)
            {
                string filePath = Path.Combine(outputDir, step.FileName);
                try
                {
                    await Dispatcher.UIThread.InvokeAsync(step.Action, DispatcherPriority.Background);
                    await Task.Delay(step.FileName.Contains("home", StringComparison.OrdinalIgnoreCase) ? 350 : 180);

                    PixelSize renderedSize = default;
                    await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        mainWindow.WindowState = WindowState.Normal;
                        mainWindow.CanResize = true;
                        mainWindow.MaxWidth = 4096;
                        mainWindow.MaxHeight = 4096;
                        mainWindow.Width = CaptureWidth;
                        mainWindow.Height = CaptureHeight;

                        Visual captureTarget = mainWindow.Content as Control ?? (Visual)mainWindow;
                        if (captureTarget is Control rootCtrl)
                        {
                            rootCtrl.Measure(new Size(CaptureWidth, CaptureHeight));
                            rootCtrl.Arrange(new Rect(0, 0, CaptureWidth, CaptureHeight));
                            rootCtrl.UpdateLayout();
                        }
                        else
                        {
                            mainWindow.Measure(new Size(CaptureWidth, CaptureHeight));
                            mainWindow.Arrange(new Rect(0, 0, CaptureWidth, CaptureHeight));
                            mainWindow.UpdateLayout();
                        }

                        using var rtb = new RenderTargetBitmap(
                            new PixelSize(CaptureWidth, CaptureHeight),
                            new Vector(96, 96));
                        rtb.Render(captureTarget);
                        rtb.Save(filePath);
                        renderedSize = rtb.PixelSize;
                    }, DispatcherPriority.Render);

                    long fileBytes = File.Exists(filePath) ? new FileInfo(filePath).Length : 0;
                    bool sizeOk = renderedSize.Width == CaptureWidth && renderedSize.Height == CaptureHeight && fileBytes > 0;
                    if (!sizeOk)
                    {
                        errors++;
                    }

                    using Process proc = Process.GetCurrentProcess();
                    double wsMb = proc.WorkingSet64 / (1024.0 * 1024.0);
                    double privMb = proc.PrivateMemorySize64 / (1024.0 * 1024.0);

                    string status = sizeOk ? "OK" : "FAIL";
                    string line = $"{status,-4} | {step.FileName,-28} | PixelSize={renderedSize.Width}x{renderedSize.Height} | Bytes={fileBytes,9} | WS={wsMb,6:F1} MB | Priv={privMb,6:F1} MB | {step.Description}";
                    report.AppendLine(line);
                    Log(line);
                }
                catch (Exception ex)
                {
                    errors++;
                    string line = $"ERR  | {step.FileName,-28} | {step.Description} | {ex.GetType().Name}: {ex.Message}";
                    report.AppendLine(line);
                    Log(line);
                }
            }
        }
        catch (Exception ex)
        {
            errors++;
            string fatal = $"FATAL CAPTURE ERROR: {ex}";
            report.AppendLine(fatal);
            Log(fatal);
        }
        finally
        {
            // Restore original theme and language without persisting temporary capture state.
            try
            {
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    ThemeService.ApplyTheme(originalTheme, null, persist: false);
                    Loc.SetLanguageSilently(originalLanguage);
                    LocProxy.Instance.SetLanguage(originalLanguage, null);
                }, DispatcherPriority.Background);
                await Task.Delay(80);
            }
            catch (Exception restoreEx)
            {
                errors++;
                report.AppendLine($"RESTORE ERROR: {restoreEx.Message}");
            }

            stopwatch.Stop();

            try
            {
                using Process proc = Process.GetCurrentProcess();
                double finalWsMb = proc.WorkingSet64 / (1024.0 * 1024.0);
                double finalPrivMb = proc.PrivateMemorySize64 / (1024.0 * 1024.0);

                report.AppendLine(new string('-', 96));
                report.AppendLine($"Elapsed: {stopwatch.Elapsed.TotalSeconds:F2} s");
                report.AppendLine($"Final WorkingSet: {finalWsMb:F2} MB | Final PrivateMemory: {finalPrivMb:F2} MB");
                report.AppendLine($"Restored Theme: {ThemeService.CurrentThemeMode} | Restored Language: {Loc.CurrentLanguage}");
                report.AppendLine($"Total Errors: {errors}");

                string reportPath = Path.Combine(outputDir, "capture_report.txt");
                await File.WriteAllTextAsync(reportPath, report.ToString(), Encoding.UTF8);
                Log($"Report saved to {reportPath} (Errors={errors})");
            }
            catch (Exception reportEx)
            {
                errors++;
                Log($"Failed to write capture_report.txt: {reportEx.Message}");
            }

            AppDomain.CurrentDomain.UnhandledException -= OnUnhandledException;
            desktop.Shutdown(errors == 0 ? 0 : 1);
        }

        return errors;
    }
}
