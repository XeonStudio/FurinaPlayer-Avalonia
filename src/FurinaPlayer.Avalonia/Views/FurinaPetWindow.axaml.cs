using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using FurinaPlayer.Audio;
using FurinaPlayer.Avalonia.Controls;
using FurinaPlayer.Core.Models;
using FurinaPlayer.Core.Services;
using SkiaSharp;

namespace FurinaPlayer.Avalonia.Views;

public enum PetAnimState
{
    Idle,
    Groove,
    Click
}

public partial class FurinaPetWindow : Window
{
    private const int DragThresholdPx = 4;
    private const int ClickStateDurationMs = 900;
    private const int HoverHideDelayMs = 1200;

    private sealed class DecodedGifFrame : IDisposable
    {
        public WriteableBitmap Bitmap { get; }
        public int DurationMs { get; }

        public DecodedGifFrame(WriteableBitmap bitmap, int durationMs)
        {
            Bitmap = bitmap;
            DurationMs = durationMs;
        }

        public void Dispose() => Bitmap.Dispose();
    }

    private sealed class DecodedGifAnimation : IDisposable
    {
        public List<DecodedGifFrame> Frames { get; } = new();

        public void Dispose()
        {
            foreach (DecodedGifFrame frame in Frames)
            {
                frame.Dispose();
            }
            Frames.Clear();
        }
    }

    private sealed record BubbleThemeSpec(
        string Key,
        string Prefix,
        string BorderHex,
        string TextHex);

    private static readonly BubbleThemeSpec[] BubbleThemes =
    {
        new("default", "pet_bubble", "#343993", "#232B5C"),
        new("angel", "pet_bubble_angel", "#6D80D6", "#232E68"),
        new("crown", "pet_bubble_crown", "#8896C6", "#2B356B"),
        new("ice", "pet_bubble_ice", "#3D424B", "#232B44"),
        new("umbrella", "pet_bubble_umbrella", "#7484BF", "#253168")
    };

    private readonly AudioEngine? _engine;
    private readonly SettingsService? _settingsService;

    private readonly DispatcherTimer _animTimer;
    private readonly DispatcherTimer _clickReturnTimer;
    private readonly DispatcherTimer _hoverHideTimer;

    private DecodedGifAnimation? _idleAnim;
    private DecodedGifAnimation? _grooveAnim;
    private DecodedGifAnimation? _clickAnim;

    private Bitmap? _cornerTl;
    private Bitmap? _cornerTr;
    private Bitmap? _cornerBl;
    private Bitmap? _cornerBr;

    private PetAnimState _state = PetAnimState.Idle;
    private bool _isPlaying;
    private int _frameIndex;
    private int _gifSpeedPercent = 100;
    private bool _lyricsEnabled = true;
    private string _currentThemeKey = "default";

    private bool _isPointerDown;
    private bool _isDragging;
    private PixelPoint _dragStartScreenPoint;
    private PixelPoint _dragStartWindowPosition;
    private bool _disposed;

    public event Action? HideRequested;

    public FurinaPetWindow()
        : this(App.AudioEngine, App.SettingsService)
    {
    }

    public FurinaPetWindow(AudioEngine? engine, SettingsService? settingsService = null)
    {
        _engine = engine;
        _settingsService = settingsService;

        InitializeComponent();

        _animTimer = new DispatcherTimer();
        _animTimer.Tick += OnAnimTimerTick;

        _clickReturnTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(ClickStateDurationMs)
        };
        _clickReturnTimer.Tick += OnClickReturnTimerTick;

        _hoverHideTimer = new DispatcherTimer
        {
            Interval = TimeSpan.FromMilliseconds(HoverHideDelayMs)
        };
        _hoverHideTimer.Tick += OnHoverHideTimerTick;

        Opened += OnWindowOpened;
        Closed += OnWindowClosed;

        LoadSettingsAndAssets();
        SubscribeEngine();
    }

    public void SetBubbleTheme(string theme)
    {
        if (_disposed) return;

        BubbleThemeSpec spec = ResolveBubbleTheme(theme);
        _currentThemeKey = spec.Key;

        BubbleBorder.BorderBrush = Brush.Parse(spec.BorderHex);
        BubbleText.Foreground = Brush.Parse(spec.TextHex);

        LoadBubbleCornerAssets(spec.Prefix);
    }

    public void SetBubbleText(string? text)
    {
        if (_disposed) return;

        string? normalized = string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        BubbleText.Text = normalized ?? string.Empty;
        BubbleContainer.IsVisible = _lyricsEnabled && !string.IsNullOrEmpty(normalized);
    }

    public void SetLyricsEnabled(bool enabled)
    {
        if (_disposed) return;
        _lyricsEnabled = enabled;
        BubbleContainer.IsVisible = _lyricsEnabled && !string.IsNullOrWhiteSpace(BubbleText.Text);
    }

    public void ResetPosition()
    {
        if (_disposed) return;
        ApplyClampedPosition(null, null);
        _settingsService?.Update(s =>
        {
            s.PetLeft = Position.X;
            s.PetTop = Position.Y;
        });
    }

    private void LoadSettingsAndAssets()
    {
        AppSettings? settings = _settingsService?.Load();
        string? customIdle = settings?.PetCustomIdleGifPath;
        string? customGroove = settings?.PetCustomGrooveGifPath;
        string? customClick = settings?.PetCustomClickGifPath;

        _gifSpeedPercent = Math.Clamp(settings?.PetGifSpeedPercent ?? 100, 50, 200);
        _lyricsEnabled = settings?.PetLyricsEnabled ?? true;

        _idleAnim = DecodeGifAnimation(ResolveGifPath(customIdle, "furina_pet_idle.gif"));
        _grooveAnim = DecodeGifAnimation(ResolveGifPath(customGroove, "furina_pet_groove.gif"));
        _clickAnim = DecodeGifAnimation(ResolveGifPath(customClick, "furina_pet_click.gif"));

        SetBubbleTheme(settings?.PetBubbleStyle ?? "default");
        RenderCurrentFrame();
    }

    private void SubscribeEngine()
    {
        if (_engine == null) return;

        _engine.StateChanged += OnEngineStateChanged;
        _engine.TrackChanged += OnEngineTrackChanged;

        _isPlaying = _engine.State == PlaybackState.Playing;
        _state = _isPlaying ? PetAnimState.Groove : PetAnimState.Idle;
        UpdateTransportIcon();
        UpdateBubbleForTrack(_engine.CurrentTrack);
    }

    private void UnsubscribeEngine()
    {
        if (_engine == null) return;

        _engine.StateChanged -= OnEngineStateChanged;
        _engine.TrackChanged -= OnEngineTrackChanged;
    }

    private void OnWindowOpened(object? sender, EventArgs e)
    {
        AppSettings? settings = _settingsService?.Load();
        ApplyClampedPosition(settings?.PetLeft, settings?.PetTop);
        RenderCurrentFrame();
        ScheduleNextAnimTick();
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        if (_disposed) return;
        _disposed = true;

        _animTimer.Stop();
        _clickReturnTimer.Stop();
        _hoverHideTimer.Stop();

        _animTimer.Tick -= OnAnimTimerTick;
        _clickReturnTimer.Tick -= OnClickReturnTimerTick;
        _hoverHideTimer.Tick -= OnHoverHideTimerTick;

        UnsubscribeEngine();

        PetImage.Source = null;
        _idleAnim?.Dispose();
        _grooveAnim?.Dispose();
        _clickAnim?.Dispose();
        _idleAnim = null;
        _grooveAnim = null;
        _clickAnim = null;

        DisposeCornerAssets();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);

        if (change.Property == IsVisibleProperty && !_disposed)
        {
            if (IsVisible)
            {
                _frameIndex = 0;
                RenderCurrentFrame();
                ScheduleNextAnimTick();
            }
            else
            {
                _animTimer.Stop();
                _clickReturnTimer.Stop();
            }
        }
    }

    private void OnEngineStateChanged(PlaybackState state)
    {
        if (_disposed) return;

        if (Dispatcher.UIThread.CheckAccess())
        {
            ApplyPlaybackState(state);
        }
        else
        {
            Dispatcher.UIThread.Post(() => ApplyPlaybackState(state));
        }
    }

    private void ApplyPlaybackState(PlaybackState state)
    {
        if (_disposed) return;

        _isPlaying = state == PlaybackState.Playing;
        UpdateTransportIcon();

        if (_state != PetAnimState.Click)
        {
            PetAnimState next = _isPlaying ? PetAnimState.Groove : PetAnimState.Idle;
            if (_state != next)
            {
                _state = next;
                _frameIndex = 0;
                RenderCurrentFrame();
                ScheduleNextAnimTick();
            }
        }
    }

    private void OnEngineTrackChanged(Track? track)
    {
        if (_disposed) return;

        if (Dispatcher.UIThread.CheckAccess())
        {
            UpdateBubbleForTrack(track);
        }
        else
        {
            Dispatcher.UIThread.Post(() => UpdateBubbleForTrack(track));
        }
    }

    private void UpdateBubbleForTrack(Track? track)
    {
        if (track == null)
        {
            SetBubbleText(null);
            return;
        }

        string text = string.IsNullOrWhiteSpace(track.Artist)
            ? track.DisplayTitle
            : $"{track.DisplayTitle} · {track.Artist}";
        SetBubbleText(text);
    }

    private void UpdateTransportIcon()
    {
        IconPlayPause.Kind = _isPlaying ? FluentIconKind.Pause : FluentIconKind.Play;
    }

    private void OnAnimTimerTick(object? sender, EventArgs e)
    {
        if (_disposed || !IsVisible)
        {
            _animTimer.Stop();
            return;
        }

        DecodedGifAnimation? anim = GetActiveAnimation();
        if (anim == null || anim.Frames.Count <= 1)
        {
            _animTimer.Stop();
            return;
        }

        _frameIndex = (_frameIndex + 1) % anim.Frames.Count;
        RenderCurrentFrame();
        ScheduleNextAnimTick();
    }

    private void OnClickReturnTimerTick(object? sender, EventArgs e)
    {
        _clickReturnTimer.Stop();
        if (_disposed) return;

        if (_state == PetAnimState.Click)
        {
            _state = _isPlaying ? PetAnimState.Groove : PetAnimState.Idle;
            _frameIndex = 0;
            RenderCurrentFrame();
            ScheduleNextAnimTick();
        }
    }

    private void OnHoverHideTimerTick(object? sender, EventArgs e)
    {
        _hoverHideTimer.Stop();
        if (_disposed || _isPointerDown || _isDragging) return;

        TransportPill.Opacity = 0;
        TransportPill.IsHitTestVisible = false;
    }

    private DecodedGifAnimation? GetActiveAnimation() => _state switch
    {
        PetAnimState.Click => _clickAnim ?? _grooveAnim ?? _idleAnim,
        PetAnimState.Groove => _grooveAnim ?? _idleAnim,
        _ => _idleAnim ?? _grooveAnim
    };

    private void RenderCurrentFrame()
    {
        DecodedGifAnimation? anim = GetActiveAnimation();
        if (anim == null || anim.Frames.Count == 0)
        {
            PetImage.Source = null;
            return;
        }

        int idx = _frameIndex % anim.Frames.Count;
        PetImage.Source = anim.Frames[idx].Bitmap;
    }

    private void ScheduleNextAnimTick()
    {
        if (_disposed || !IsVisible) return;

        DecodedGifAnimation? anim = GetActiveAnimation();
        if (anim == null || anim.Frames.Count <= 1)
        {
            _animTimer.Stop();
            return;
        }

        int idx = _frameIndex % anim.Frames.Count;
        int delay = Math.Clamp(anim.Frames[idx].DurationMs, 20, 2000);
        int scaledDelay = Math.Clamp(
            (int)Math.Round(delay * 100.0 / Math.Clamp(_gifSpeedPercent, 50, 200)),
            20,
            4000);

        _animTimer.Stop();
        _animTimer.Interval = TimeSpan.FromMilliseconds(scaledDelay);
        _animTimer.Start();
    }

    private void TriggerClickAnimation()
    {
        _state = PetAnimState.Click;
        _frameIndex = 0;
        RenderCurrentFrame();
        ScheduleNextAnimTick();

        _clickReturnTimer.Stop();
        _clickReturnTimer.Start();
    }

    private void OnRootPointerEntered(object? sender, PointerEventArgs e)
    {
        _hoverHideTimer.Stop();
        TransportPill.Opacity = 1;
        TransportPill.IsHitTestVisible = true;
    }

    private void OnRootPointerExited(object? sender, PointerEventArgs e)
    {
        _hoverHideTimer.Stop();
        _hoverHideTimer.Start();
    }

    private void OnPetPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _isPointerDown = true;
        _isDragging = false;
        _dragStartScreenPoint = this.PointToScreen(e.GetPosition(this));
        _dragStartWindowPosition = Position;
        e.Pointer.Capture(PetHitArea);
        e.Handled = true;
    }

    private void OnPetPointerMoved(object? sender, PointerEventArgs e)
    {
        if (!_isPointerDown) return;

        PixelPoint currentScreen = this.PointToScreen(e.GetPosition(this));
        int dx = currentScreen.X - _dragStartScreenPoint.X;
        int dy = currentScreen.Y - _dragStartScreenPoint.Y;

        if (!_isDragging && (dx * dx + dy * dy) >= DragThresholdPx * DragThresholdPx)
        {
            _isDragging = true;
        }

        if (_isDragging)
        {
            int rawLeft = _dragStartWindowPosition.X + dx;
            int rawTop = _dragStartWindowPosition.Y + dy;

            Screen? screen = Screens.ScreenFromPoint(currentScreen)
                ?? Screens.ScreenFromWindow(this)
                ?? Screens.Primary;

            if (screen != null)
            {
                (int pixelW, int pixelH) = GetWindowPixelSize(screen.Scaling);
                PixelRect work = screen.WorkingArea;
                (int left, int top) = DesktopPetLayout.ClampPetBoundsToWorkArea(
                    rawLeft,
                    rawTop,
                    pixelW,
                    pixelH,
                    work.X,
                    work.Y,
                    work.Right,
                    work.Bottom);
                Position = new PixelPoint(left, top);
            }
            else
            {
                Position = new PixelPoint(rawLeft, rawTop);
            }
        }
    }

    private void OnPetPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isPointerDown) return;

        bool wasDragging = _isDragging;
        _isPointerDown = false;
        _isDragging = false;
        e.Pointer.Capture(null);

        if (wasDragging)
        {
            PersistWindowPosition();
        }
        else
        {
            TriggerClickAnimation();
        }

        e.Handled = true;
    }

    private void OnPreviousClick(object? sender, RoutedEventArgs e)
    {
        _engine?.Previous();
    }

    private void OnPlayPauseClick(object? sender, RoutedEventArgs e)
    {
        _engine?.TogglePlayPause();
    }

    private void OnNextClick(object? sender, RoutedEventArgs e)
    {
        _engine?.Next();
    }

    private void OnHideClick(object? sender, RoutedEventArgs e)
    {
        Hide();
        HideRequested?.Invoke();
    }

    private void ApplyClampedPosition(int? savedLeft, int? savedTop)
    {
        Screen? screen = null;
        if (savedLeft.HasValue && savedTop.HasValue)
        {
            screen = Screens.ScreenFromPoint(new PixelPoint(savedLeft.Value + 80, savedTop.Value + 80));
        }
        screen ??= Screens.ScreenFromWindow(this) ?? Screens.Primary;
        if (screen == null) return;

        (int pixelW, int pixelH) = GetWindowPixelSize(screen.Scaling);
        PixelRect work = screen.WorkingArea;
        (int left, int top) = DesktopPetLayout.ClampPetBoundsToWorkArea(
            savedLeft,
            savedTop,
            pixelW,
            pixelH,
            work.X,
            work.Y,
            work.Right,
            work.Bottom);
        Position = new PixelPoint(left, top);
    }

    private (int WidthPx, int HeightPx) GetWindowPixelSize(double scaling)
    {
        double scale = scaling > 0 ? scaling : 1.0;
        double logicalW = Bounds.Width > 0 ? Bounds.Width : Width;
        double logicalH = Bounds.Height > 0 ? Bounds.Height : Height;
        return (
            Math.Max(1, (int)Math.Round(logicalW * scale)),
            Math.Max(1, (int)Math.Round(logicalH * scale)));
    }

    private void PersistWindowPosition()
    {
        if (_settingsService == null) return;
        PixelPoint pos = Position;
        _settingsService.Update(s =>
        {
            s.PetLeft = pos.X;
            s.PetTop = pos.Y;
        });
    }

    private static BubbleThemeSpec ResolveBubbleTheme(string? theme)
    {
        if (string.IsNullOrWhiteSpace(theme) ||
            string.Equals(theme, "classic", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(theme, "default", StringComparison.OrdinalIgnoreCase))
        {
            return BubbleThemes[0];
        }

        foreach (BubbleThemeSpec spec in BubbleThemes)
        {
            if (string.Equals(spec.Key, theme.Trim(), StringComparison.OrdinalIgnoreCase))
            {
                return spec;
            }
        }

        return BubbleThemes[0];
    }

    private void LoadBubbleCornerAssets(string prefix)
    {
        DisposeCornerAssets();

        string petDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Pet");
        _cornerTl = TryLoadAvaloniaBitmap(Path.Combine(petDir, $"{prefix}_tl.png"))
            ?? TryLoadAvaloniaBitmap(Path.Combine(petDir, "pet_bubble_tl.png"));
        _cornerTr = TryLoadAvaloniaBitmap(Path.Combine(petDir, $"{prefix}_tr.png"))
            ?? TryLoadAvaloniaBitmap(Path.Combine(petDir, "pet_bubble_tr.png"));
        _cornerBl = TryLoadAvaloniaBitmap(Path.Combine(petDir, $"{prefix}_bl.png"))
            ?? TryLoadAvaloniaBitmap(Path.Combine(petDir, "pet_bubble_bl.png"));
        _cornerBr = TryLoadAvaloniaBitmap(Path.Combine(petDir, $"{prefix}_br.png"))
            ?? TryLoadAvaloniaBitmap(Path.Combine(petDir, "pet_bubble_br.png"));

        BubbleTlImage.Source = _cornerTl;
        BubbleTrImage.Source = _cornerTr;
        BubbleBlImage.Source = _cornerBl;
        BubbleBrImage.Source = _cornerBr;

        BubbleTlImage.IsVisible = _cornerTl != null;
        BubbleTrImage.IsVisible = _cornerTr != null;
        BubbleBlImage.IsVisible = _cornerBl != null;
        BubbleBrImage.IsVisible = _cornerBr != null;
    }

    private void DisposeCornerAssets()
    {
        BubbleTlImage.Source = null;
        BubbleTrImage.Source = null;
        BubbleBlImage.Source = null;
        BubbleBrImage.Source = null;

        _cornerTl?.Dispose();
        _cornerTr?.Dispose();
        _cornerBl?.Dispose();
        _cornerBr?.Dispose();

        _cornerTl = null;
        _cornerTr = null;
        _cornerBl = null;
        _cornerBr = null;
    }

    private static Bitmap? TryLoadAvaloniaBitmap(string path)
    {
        try
        {
            return File.Exists(path) ? new Bitmap(path) : null;
        }
        catch
        {
            return null;
        }
    }

    private static string ResolveGifPath(string? customPath, string defaultFileName)
    {
        if (!string.IsNullOrWhiteSpace(customPath) && File.Exists(customPath))
        {
            return customPath;
        }
        return Path.Combine(AppContext.BaseDirectory, "Assets", "Pet", defaultFileName);
    }

    private static DecodedGifAnimation? DecodeGifAnimation(string path)
    {
        SKBitmap?[]? decodedSkBitmaps = null;
        try
        {
            if (!File.Exists(path)) return null;

            using SKCodec? codec = SKCodec.Create(path);
            if (codec == null || codec.Info.Width <= 0 || codec.Info.Height <= 0)
            {
                return null;
            }

            var info = new SKImageInfo(codec.Info.Width, codec.Info.Height, SKColorType.Bgra8888, SKAlphaType.Premul);
            SKCodecFrameInfo[]? frameInfos = codec.FrameInfo;
            var anim = new DecodedGifAnimation();

            if (frameInfos == null || frameInfos.Length == 0)
            {
                using var skBmp = new SKBitmap(info);
                if (codec.GetPixels(info, skBmp.GetPixels()) == SKCodecResult.Success)
                {
                    anim.Frames.Add(new DecodedGifFrame(ConvertToWriteableBitmap(skBmp, info), 100));
                }
                return anim;
            }

            decodedSkBitmaps = new SKBitmap?[frameInfos.Length];
            for (int i = 0; i < frameInfos.Length; i++)
            {
                SKCodecFrameInfo fi = frameInfos[i];
                var skBmp = new SKBitmap(info);
                if (fi.RequiredFrame >= 0 &&
                    fi.RequiredFrame < i &&
                    decodedSkBitmaps[fi.RequiredFrame] is SKBitmap prevBmp)
                {
                    using var canvas = new SKCanvas(skBmp);
                    canvas.Clear(SKColors.Transparent);
                    canvas.DrawBitmap(prevBmp, 0, 0);
                }

                var opts = new SKCodecOptions(i, fi.RequiredFrame);
                SKCodecResult res = codec.GetPixels(info, skBmp.GetPixels(), opts);
                if (res == SKCodecResult.Success || res == SKCodecResult.IncompleteInput)
                {
                    decodedSkBitmaps[i] = skBmp;
                    int dur = fi.Duration > 0 ? fi.Duration : 100;
                    anim.Frames.Add(new DecodedGifFrame(ConvertToWriteableBitmap(skBmp, info), dur));
                }
                else
                {
                    skBmp.Dispose();
                }
            }

            return anim;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[FurinaPetWindow] Failed to decode GIF ({path}): {ex.Message}");
            return null;
        }
        finally
        {
            if (decodedSkBitmaps != null)
            {
                foreach (SKBitmap? skBmp in decodedSkBitmaps)
                {
                    skBmp?.Dispose();
                }
            }
        }
    }

    private static WriteableBitmap ConvertToWriteableBitmap(SKBitmap skBmp, SKImageInfo info)
    {
        var wb = new WriteableBitmap(
            new PixelSize(info.Width, info.Height),
            new Vector(96, 96),
            PixelFormats.Bgra8888,
            AlphaFormat.Premul);

        using ILockedFramebuffer fb = wb.Lock();
        int srcStride = skBmp.RowBytes;
        int dstStride = fb.RowBytes;
        int copyBytes = Math.Min(srcStride, dstStride);
        byte[] rowBuffer = new byte[copyBytes];
        IntPtr srcBase = skBmp.GetPixels();
        IntPtr dstBase = fb.Address;

        for (int row = 0; row < info.Height; row++)
        {
            Marshal.Copy(IntPtr.Add(srcBase, row * srcStride), rowBuffer, 0, copyBytes);
            Marshal.Copy(rowBuffer, 0, IntPtr.Add(dstBase, row * dstStride), copyBytes);
        }

        return wb;
    }
}
