using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Media;
using Avalonia.Threading;
using FurinaPlayer.Audio;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Core.Models;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.ViewModels;

public sealed class HomeHeatmapCell
{
    public string DateLabel { get; init; } = string.Empty;
    public long PlayCount { get; init; }
    public string ToolTipText { get; init; } = string.Empty;
    public IBrush CellBrush { get; init; } = Brushes.Transparent;
}

public sealed class HomeAlbumCardItem
{
    public Album Album { get; init; } = null!;
    public string Name { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public string? CoverPath { get; init; }
    public int TrackCount { get; init; }
}

public sealed class HomeRankedTrackItem
{
    public Track Track { get; init; } = null!;
    public string RankText { get; init; } = "01";
    public string DisplayTitle { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public string? CoverPath { get; init; }
}

public sealed class HomeArtistRankItem
{
    public string RankText { get; init; } = "01";
    public string ArtistName { get; init; } = string.Empty;
    public string StatsText { get; init; } = string.Empty;
    public double Plays { get; init; }
    public double MaxPlays { get; init; } = 1.0;
}

public sealed class HomeViewModel : ViewModelBase
{
    private readonly LibraryService _library;
    private readonly AudioEngine _engine;
    private readonly SettingsService? _settings;
    private NowPlayingViewModel? _nowPlayingVm;
    private Action<PageKind>? _navigateTo;

    private readonly List<Track> _allTracks = new();
    private readonly List<Album> _allAlbums = new();

    private ObservableCollection<Track> _visibleTracks = new();
    private ObservableCollection<Album> _albums = new();
    private ObservableCollection<Track> _recentActivityTracks = new();
    private ObservableCollection<HomeHeatmapCell> _heatmapCells = new();
    private ObservableCollection<HomeAlbumCardItem> _recommendedAlbums = new();
    private ObservableCollection<Track> _longTimeNoListenTracks = new();
    private ObservableCollection<HomeRankedTrackItem> _topTracks = new();
    private ObservableCollection<HomeArtistRankItem> _topArtists = new();

    private bool _isAlbumGridView;
    private string _searchText = string.Empty;
    private bool _isScanning;
    private string _scanStatusText = string.Empty;
    private Track? _selectedTrack;
    private string _summaryText = string.Empty;

    private int _artistCount;
    private int _albumCount;
    private int _trackCount;
    private int _folderCount;

    private Track? _heroTrack;
    private string _heroTitle = string.Empty;
    private string _heroSubtitle = string.Empty;
    private string? _heroCoverPath;
    private string _heroFormatText = string.Empty;
    private string _heroLiveLyric = string.Empty;
    private string _continueButtonText = string.Empty;

    private string _activityTab = "played";
    private long _totalPlayCount;
    private string _totalListeningMinutesText = "0 分钟";
    private int _recommendSeed;

    public ObservableCollection<Track> VisibleTracks
    {
        get => _visibleTracks;
        private set => SetProperty(ref _visibleTracks, value);
    }

    public ObservableCollection<Album> Albums
    {
        get => _albums;
        private set => SetProperty(ref _albums, value);
    }

    public ObservableCollection<Track> RecentActivityTracks
    {
        get => _recentActivityTracks;
        private set => SetProperty(ref _recentActivityTracks, value);
    }

    public ObservableCollection<HomeHeatmapCell> HeatmapCells
    {
        get => _heatmapCells;
        private set => SetProperty(ref _heatmapCells, value);
    }

    public ObservableCollection<HomeAlbumCardItem> RecommendedAlbums
    {
        get => _recommendedAlbums;
        private set => SetProperty(ref _recommendedAlbums, value);
    }

    public ObservableCollection<Track> LongTimeNoListenTracks
    {
        get => _longTimeNoListenTracks;
        private set => SetProperty(ref _longTimeNoListenTracks, value);
    }

    public ObservableCollection<HomeRankedTrackItem> TopTracks
    {
        get => _topTracks;
        private set => SetProperty(ref _topTracks, value);
    }

    public ObservableCollection<HomeArtistRankItem> TopArtists
    {
        get => _topArtists;
        private set => SetProperty(ref _topArtists, value);
    }

    public bool IsAlbumGridView
    {
        get => _isAlbumGridView;
        set
        {
            if (SetProperty(ref _isAlbumGridView, value))
            {
                OnPropertyChanged(nameof(ViewToggleText));
            }
        }
    }

    public string ViewToggleText => IsAlbumGridView ? Loc.T("列表视图") : Loc.T("专辑视图");

    public string SearchText
    {
        get => _searchText;
        set
        {
            if (SetProperty(ref _searchText, value))
            {
                ApplyFilter();
            }
        }
    }

    public bool IsScanning
    {
        get => _isScanning;
        private set => SetProperty(ref _isScanning, value);
    }

    public string ScanStatusText
    {
        get => _scanStatusText;
        private set => SetProperty(ref _scanStatusText, value);
    }

    public Track? SelectedTrack
    {
        get => _selectedTrack;
        set => SetProperty(ref _selectedTrack, value);
    }

    public string SummaryText
    {
        get => _summaryText;
        private set => SetProperty(ref _summaryText, value);
    }

    public int ArtistCount
    {
        get => _artistCount;
        private set => SetProperty(ref _artistCount, value);
    }

    public int AlbumCount
    {
        get => _albumCount;
        private set => SetProperty(ref _albumCount, value);
    }

    public int TrackCount
    {
        get => _trackCount;
        private set => SetProperty(ref _trackCount, value);
    }

    public int FolderCount
    {
        get => _folderCount;
        private set => SetProperty(ref _folderCount, value);
    }

    public Track? HeroTrack
    {
        get => _heroTrack;
        private set => SetProperty(ref _heroTrack, value);
    }

    public string HeroTitle
    {
        get => _heroTitle;
        private set => SetProperty(ref _heroTitle, value);
    }

    public string HeroSubtitle
    {
        get => _heroSubtitle;
        private set => SetProperty(ref _heroSubtitle, value);
    }

    public string? HeroCoverPath
    {
        get => _heroCoverPath;
        private set => SetProperty(ref _heroCoverPath, value);
    }

    public string HeroFormatText
    {
        get => _heroFormatText;
        private set
        {
            if (SetProperty(ref _heroFormatText, value))
            {
                OnPropertyChanged(nameof(HasHeroFormat));
            }
        }
    }

    public bool HasHeroFormat => !string.IsNullOrWhiteSpace(HeroFormatText);

    public string HeroLiveLyric
    {
        get => _heroLiveLyric;
        private set
        {
            if (SetProperty(ref _heroLiveLyric, value))
            {
                OnPropertyChanged(nameof(HasHeroLiveLyric));
            }
        }
    }

    public bool HasHeroLiveLyric => !string.IsNullOrWhiteSpace(HeroLiveLyric);

    public string ContinueButtonText
    {
        get => _continueButtonText;
        private set => SetProperty(ref _continueButtonText, value);
    }

    public string ActivityTab
    {
        get => _activityTab;
        private set
        {
            if (SetProperty(ref _activityTab, value))
            {
                OnPropertyChanged(nameof(IsPlayedTabActive));
                OnPropertyChanged(nameof(IsAddedTabActive));
            }
        }
    }

    public bool IsPlayedTabActive => string.Equals(ActivityTab, "played", StringComparison.Ordinal);
    public bool IsAddedTabActive => string.Equals(ActivityTab, "added", StringComparison.Ordinal);

    public long TotalPlayCount
    {
        get => _totalPlayCount;
        private set => SetProperty(ref _totalPlayCount, value);
    }

    public string TotalListeningMinutesText
    {
        get => _totalListeningMinutesText;
        private set => SetProperty(ref _totalListeningMinutesText, value);
    }

    public HomeViewModel(LibraryService library, AudioEngine engine, SettingsService? settings)
    {
        _library = library;
        _engine = engine;
        _settings = settings;

        _engine.TrackChanged += OnEngineChanged;
        _engine.StateChanged += OnEngineStateChanged;
        Loc.LanguageChanged += OnLanguageChanged;
        ThemeService.ThemeChanged += OnThemeChanged;

        UpdateHero();
        RebuildHeatmap();
        _ = RefreshLibraryAsync();
    }

    public void AttachShell(Action<PageKind> navigateTo)
    {
        _navigateTo = navigateTo;
    }

    public void AttachNowPlaying(NowPlayingViewModel nowPlayingVm)
    {
        if (_nowPlayingVm != null)
        {
            _nowPlayingVm.PropertyChanged -= OnNowPlayingPropertyChanged;
        }

        _nowPlayingVm = nowPlayingVm;

        if (_nowPlayingVm != null)
        {
            _nowPlayingVm.PropertyChanged += OnNowPlayingPropertyChanged;
        }

        UpdateHeroLiveLyric();
    }

    public void AttachShell(NowPlayingViewModel nowPlayingVm, Action<PageKind> navigateTo)
    {
        AttachShell(navigateTo);
        AttachNowPlaying(nowPlayingVm);
    }

    public async Task RefreshLibraryAsync()
    {
        try
        {
            var tracks = await _library.GetAllTracksAsync();
            var albums = await _library.GetAlbumsAsync();

            _allTracks.Clear();
            _allTracks.AddRange(tracks);

            _allAlbums.Clear();
            _allAlbums.AddRange(albums);
            Albums = new ObservableCollection<Album>(albums);

            ApplyFilter();
            RebuildAllDashboardSections();
        }
        catch (Exception ex)
        {
            SummaryText = $"{Loc.T("曲库加载失败")}: {ex.Message}";
        }
    }

    public void RefreshDynamicDashboard()
    {
        UpdateHero();
        RebuildStats();
        RebuildRecentActivity();
        RebuildWeeklyStatsAndHeatmap();
        RebuildLongTimeNoListen();
        RebuildTopTracks();
        RebuildTopArtists();
    }

    private void RebuildAllDashboardSections()
    {
        UpdateHero();
        RebuildStats();
        RebuildRecentActivity();
        RebuildWeeklyStatsAndHeatmap();
        RebuildRecommendations();
        RebuildLongTimeNoListen();
        RebuildTopTracks();
        RebuildTopArtists();
    }

    private void RebuildStats()
    {
        TrackCount = _allTracks.Count;
        AlbumCount = _allAlbums.Count;
        ArtistCount = _allTracks
            .Select(t => string.IsNullOrWhiteSpace(t.Artist) ? null : t.Artist.Trim())
            .Where(a => a != null)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        int distinctFolders = _allTracks
            .Select(t => string.IsNullOrWhiteSpace(t.FilePath) ? null : Path.GetDirectoryName(t.FilePath))
            .Where(d => !string.IsNullOrWhiteSpace(d))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();
        FolderCount = _allTracks.Count == 0 ? 0 : Math.Max(1, distinctFolders);
    }

    private void UpdateHero()
    {
        Track? current = _engine.CurrentTrack;
        Track? fallback = _allTracks
            .OrderByDescending(t => t.LastPlayedAt)
            .FirstOrDefault() ?? _allTracks.FirstOrDefault();

        Track? hero = current ?? fallback;
        HeroTrack = hero;

        if (hero == null)
        {
            HeroTitle = Loc.T("暂无正在播放曲目");
            HeroSubtitle = Loc.T("选择一首本地曲目开始播放");
            HeroCoverPath = null;
            HeroFormatText = string.Empty;
        }
        else
        {
            HeroTitle = string.IsNullOrWhiteSpace(hero.DisplayTitle) ? Loc.T("未知曲目") : hero.DisplayTitle;
            string artist = string.IsNullOrWhiteSpace(hero.Artist) ? Loc.T("未知艺术家") : hero.Artist;
            string album = string.IsNullOrWhiteSpace(hero.Album) ? Loc.T("未知专辑") : hero.Album;
            HeroSubtitle = $"{artist} · {album}";
            HeroCoverPath = hero.CoverPath;

            string fmt = hero.Format.ToString().ToUpperInvariant();
            int bitDepth = hero.BitDepth > 0 ? hero.BitDepth : 16;
            double khz = hero.SampleRate > 0 ? hero.SampleRate / 1000.0 : 44.1;
            HeroFormatText = $"{fmt} · {bitDepth} bit · {khz:0.#} kHz · 2 ch";
        }

        ContinueButtonText = _engine.State == PlaybackState.Playing ? Loc.T("正在播放") : Loc.T("继续播放");
        UpdateHeroLiveLyric();
    }

    private void UpdateHeroLiveLyric()
    {
        if (_engine.CurrentTrack == null || _nowPlayingVm == null || !_nowPlayingVm.HasLyrics)
        {
            HeroLiveLyric = string.Empty;
            return;
        }

        string line = _nowPlayingVm.ActiveLyricText?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(line) || line == "纯音乐，请欣赏")
        {
            HeroLiveLyric = string.Empty;
            return;
        }

        HeroLiveLyric = line;
    }

    private void RebuildRecentActivity()
    {
        IEnumerable<Track> query;
        if (string.Equals(ActivityTab, "played", StringComparison.Ordinal))
        {
            List<Track> played = _allTracks
                .Where(t => t.PlayCount > 0 || t.LastPlayedAt > DateTime.MinValue)
                .OrderByDescending(t => t.LastPlayedAt)
                .Take(4)
                .ToList();
            query = played.Count > 0 ? played : _allTracks.Take(4);
        }
        else
        {
            query = _allTracks.OrderByDescending(t => t.AddedAt).Take(4);
        }

        RecentActivityTracks = new ObservableCollection<Track>(query);
    }

    private void RebuildWeeklyStatsAndHeatmap()
    {
        long totalPlays = _allTracks.Sum(t => t.PlayCount);
        double totalMinutes = _allTracks.Sum(t => t.PlayCount * (t.DurationMilliseconds / 60000.0));

        TotalPlayCount = totalPlays;
        TotalListeningMinutesText = $"{Math.Round(totalMinutes):0} {Loc.T("分钟")}";

        RebuildHeatmap();
    }

    private void RebuildHeatmap()
    {
        Dictionary<DateTime, long> playsByDate = _allTracks
            .Where(t => t.LastPlayedAt > DateTime.MinValue)
            .GroupBy(t => t.LastPlayedAt.Date)
            .ToDictionary(g => g.Key, g => g.Sum(x => Math.Max(1L, x.PlayCount)));

        DateTime today = DateTime.Now.Date;
        bool isLight = ThemeService.IsLightTheme;
        IBrush emptyBrush = new SolidColorBrush(isLight
            ? Color.FromArgb(30, 15, 23, 42)
            : Color.FromArgb(38, 255, 255, 255));

        var cells = new List<HomeHeatmapCell>(50);
        // Row-major 5 rows x 10 cols: bottom-right cell is today (daysAgo = 0)
        for (int r = 0; r < 5; r++)
        {
            for (int c = 0; c < 10; c++)
            {
                int daysAgo = (9 - c) * 5 + (4 - r);
                DateTime day = today.AddDays(-daysAgo);
                playsByDate.TryGetValue(day, out long count);

                IBrush brush = count > 0
                    ? new SolidColorBrush(Color.FromArgb((byte)Math.Min(245L, 90L + count * 35L), 99, 102, 241))
                    : emptyBrush;

                cells.Add(new HomeHeatmapCell
                {
                    DateLabel = day.ToString("yyyy-MM-dd"),
                    PlayCount = count,
                    ToolTipText = $"{day:yyyy-MM-dd}: {count} {Loc.T("次")}",
                    CellBrush = brush
                });
            }
        }

        HeatmapCells = new ObservableCollection<HomeHeatmapCell>(cells);
    }

    private void RebuildRecommendations()
    {
        var rng = new Random(1009 + _recommendSeed * 37);
        List<HomeAlbumCardItem> items = _allAlbums
            .OrderBy(_ => rng.Next())
            .Take(4)
            .Select(a => new HomeAlbumCardItem
            {
                Album = a,
                Name = a.Name,
                CoverPath = a.CoverPath,
                TrackCount = a.TrackCount,
                Subtitle = string.IsNullOrWhiteSpace(a.Artist)
                    ? $"· {a.TrackCount} {Loc.T("首")}"
                    : $"{a.Artist} · {a.TrackCount} {Loc.T("首")}"
            })
            .ToList();

        RecommendedAlbums = new ObservableCollection<HomeAlbumCardItem>(items);
    }

    private void RebuildLongTimeNoListen()
    {
        List<Track> items = _allTracks
            .OrderBy(t => t.LastPlayedAt)
            .Take(4)
            .ToList();

        LongTimeNoListenTracks = new ObservableCollection<Track>(items);
    }

    private void RebuildTopTracks()
    {
        List<HomeRankedTrackItem> items = _allTracks
            .OrderByDescending(t => t.PlayCount)
            .ThenByDescending(t => t.LastPlayedAt)
            .Take(6)
            .Select((t, idx) =>
            {
                string artist = string.IsNullOrWhiteSpace(t.Artist) ? Loc.T("未知艺术家") : t.Artist;
                long plays = Math.Max(1L, t.PlayCount);
                return new HomeRankedTrackItem
                {
                    Track = t,
                    RankText = $"{idx + 1:D2}",
                    DisplayTitle = t.DisplayTitle,
                    Subtitle = $"{artist} · {plays} {Loc.T("次")}",
                    CoverPath = t.CoverPath
                };
            })
            .ToList();

        TopTracks = new ObservableCollection<HomeRankedTrackItem>(items);
    }

    private void RebuildTopArtists()
    {
        var grouped = _allTracks
            .GroupBy(t => string.IsNullOrWhiteSpace(t.Artist) ? Loc.T("未知艺术家") : t.Artist.Trim())
            .Select(g => new
            {
                Name = g.Key,
                Plays = g.Sum(x => Math.Max(1, x.PlayCount)),
                Minutes = g.Sum(x => Math.Max(1, x.PlayCount) * (x.DurationMilliseconds / 60000.0))
            })
            .OrderByDescending(x => x.Plays)
            .Take(8)
            .ToList();

        double maxPlays = grouped.Count > 0 ? Math.Max(1, grouped[0].Plays) : 1;
        List<HomeArtistRankItem> items = grouped
            .Select((a, idx) => new HomeArtistRankItem
            {
                RankText = $"{idx + 1:D2}",
                ArtistName = a.Name,
                StatsText = $"{a.Plays} {Loc.T("次")} · {Math.Round(a.Minutes):0} {Loc.T("分钟")}",
                Plays = a.Plays,
                MaxPlays = maxPlays
            })
            .ToList();

        TopArtists = new ObservableCollection<HomeArtistRankItem>(items);
    }

    public void ContinuePlaying()
    {
        if (_engine.CurrentTrack != null)
        {
            _engine.Play();
            UpdateHero();
            return;
        }

        if (HeroTrack != null)
        {
            PlayTrack(HeroTrack);
            return;
        }

        NavigateToPage(PageKind.Songs);
    }

    public void OpenQueue()
    {
        NavigateToPage(PageKind.NowPlaying);
    }

    public void GenerateShuffleQueue()
    {
        if (_allTracks.Count == 0)
        {
            return;
        }

        var shuffled = _allTracks.ToList();
        var rng = Random.Shared;
        for (int i = shuffled.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (shuffled[i], shuffled[j]) = (shuffled[j], shuffled[i]);
        }

        _engine.SetQueue(shuffled, 0);
        _engine.Play();
        UpdateHero();
    }

    public void SelectActivityTab(string tab)
    {
        if (string.IsNullOrWhiteSpace(tab)) return;
        string normalized = string.Equals(tab, "added", StringComparison.OrdinalIgnoreCase) ? "added" : "played";
        if (!string.Equals(ActivityTab, normalized, StringComparison.Ordinal))
        {
            ActivityTab = normalized;
            RebuildRecentActivity();
        }
    }

    public void ShuffleRecommendations()
    {
        _recommendSeed++;
        RebuildRecommendations();
    }

    public void PlayAlbum(Album album)
    {
        if (album == null) return;

        List<Track> albumTracks = _allTracks
            .Where(t => string.Equals(t.Album?.Trim(), album.Name?.Trim(), StringComparison.OrdinalIgnoreCase))
            .OrderBy(t => t.DiscNumber)
            .ThenBy(t => t.TrackNumber)
            .ToList();

        if (albumTracks.Count == 0)
        {
            NavigateToPage(PageKind.Albums);
            return;
        }

        _engine.SetQueue(albumTracks, 0);
        _engine.Play();
        UpdateHero();
    }

    public void NavigateToPage(PageKind page)
    {
        _navigateTo?.Invoke(page);
    }

    private void ApplyFilter()
    {
        string query = SearchText.Trim();
        IEnumerable<Track> filtered;

        if (string.IsNullOrWhiteSpace(query))
        {
            filtered = _allTracks;
        }
        else
        {
            filtered = _allTracks.Where(t =>
                (!string.IsNullOrEmpty(t.Title) && t.Title.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(t.Artist) && t.Artist.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(t.Album) && t.Album.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                (!string.IsNullOrEmpty(t.FilePath) && Path.GetFileName(t.FilePath).Contains(query, StringComparison.OrdinalIgnoreCase)));
        }

        VisibleTracks = new ObservableCollection<Track>(filtered);
        UpdateSummary();
    }

    private void UpdateSummary()
    {
        long totalMs = _allTracks.Sum(t => t.DurationMilliseconds);
        var totalTime = TimeSpan.FromMilliseconds(totalMs);
        string timeStr = totalTime.TotalHours >= 1.0 ? $"{(int)totalTime.TotalHours}小时{totalTime.Minutes}分" : $"{totalTime.Minutes}分钟";

        if (string.IsNullOrWhiteSpace(SearchText))
        {
            SummaryText = $"共 {_allTracks.Count} 首曲目 · {_allAlbums.Count} 张专辑 · 总时长 {timeStr}";
        }
        else
        {
            SummaryText = $"搜索匹配: {VisibleTracks.Count} 首曲目 (共 {_allTracks.Count} 首)";
        }
    }

    public void PlayTrack(Track track)
    {
        if (track == null) return;

        var currentList = _allTracks.Count > 0 ? _allTracks.ToList() : VisibleTracks.ToList();
        int index = currentList.IndexOf(track);
        if (index < 0)
        {
            currentList.Add(track);
            index = currentList.Count - 1;
        }

        _engine.SetQueue(currentList, index);
        _engine.Play();
        UpdateHero();
    }

    public async Task RemoveTrackAsync(Track track)
    {
        if (track == null) return;

        await _library.RemoveTrackAsync(track.Id);
        _allTracks.Remove(track);
        VisibleTracks.Remove(track);
        UpdateSummary();
        RebuildAllDashboardSections();
    }

    public async Task ScanFolderAsync(string folderPath, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
            return;

        IsScanning = true;
        ScanStatusText = "正在扫描文件夹...";

        var progress = new Progress<(string file, int total)>(p =>
        {
            ScanStatusText = $"扫描中 ({p.total} 文件): {Path.GetFileName(p.file)}";
        });

        try
        {
            var res = await _library.ScanFolderAsync(folderPath, progress, ct);
            ScanStatusText = $"扫描完成: 新增 {res.Added} 首，更新 {res.Updated} 首";
            await RefreshLibraryAsync();
        }
        catch (Exception ex)
        {
            ScanStatusText = $"扫描出错: {ex.Message}";
        }
        finally
        {
            IsScanning = false;
        }
    }

    public async Task ImportFilesAsync(IEnumerable<string> filePaths)
    {
        if (filePaths == null) return;

        IsScanning = true;
        int added = 0;

        try
        {
            foreach (var path in filePaths)
            {
                if (File.Exists(path))
                {
                    var res = await _library.ImportFileAsync(path);
                    if (res.Added) added++;
                }
            }
            ScanStatusText = $"成功导入 {added} 个音频文件";
            await RefreshLibraryAsync();
        }
        catch (Exception ex)
        {
            ScanStatusText = $"导入出错: {ex.Message}";
        }
        finally
        {
            IsScanning = false;
        }
    }

    public void ToggleView()
    {
        IsAlbumGridView = !IsAlbumGridView;
    }

    private void OnEngineChanged(Track? _)
    {
        PostUi(UpdateHero);
    }

    private void OnEngineStateChanged(PlaybackState _)
    {
        PostUi(UpdateHero);
    }

    private void OnNowPlayingPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(NowPlayingViewModel.ActiveLyricText) or nameof(NowPlayingViewModel.HasLyrics))
        {
            PostUi(UpdateHeroLiveLyric);
        }
    }

    private void OnLanguageChanged(string _)
    {
        PostUi(() =>
        {
            OnPropertyChanged(nameof(ViewToggleText));
            RebuildAllDashboardSections();
        });
    }

    private void OnThemeChanged(string _)
    {
        PostUi(RebuildHeatmap);
    }

    private static void PostUi(Action action)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            action();
        }
        else
        {
            Dispatcher.UIThread.Post(action);
        }
    }
}
