using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using FurinaPlayer.Audio;
using FurinaPlayer.Core.Models;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.ViewModels;

public enum LibraryBrowseMode
{
    Albums,
    Songs,
    Favorites
}

public enum LibrarySortMode
{
    Title,
    Artist,
    Album,
    Format
}

public sealed record SortModeOption(LibrarySortMode Mode, string Label);

public sealed class LibraryBrowseViewModel : ViewModelBase
{
    private const int MaxCoverCacheEntries = 240;

    private static readonly ConcurrentDictionary<string, Bitmap?> s_coverCache = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentDictionary<string, Task<Bitmap?>> s_coverInFlight = new(StringComparer.OrdinalIgnoreCase);
    private static readonly ConcurrentQueue<string> s_coverCacheOrder = new();
    private static readonly HttpClient s_httpCoverClient = CreateCoverHttpClient();

    private static HttpClient CreateCoverHttpClient()
    {
        var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        client.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) FurinaPlayer/1.0");
        return client;
    }

    private readonly LibraryService _library;
    private readonly AudioEngine _engine;
    private readonly SettingsService? _settings;

    private readonly List<Track> _allTracks = new();
    private readonly List<Album> _allAlbums = new();
    private readonly List<Track> _favoriteTracks = new();

    private LibraryBrowseMode _browseMode = LibraryBrowseMode.Albums;
    private LibrarySortMode _sortMode = LibrarySortMode.Title;
    private bool _sortDescending;
    private ObservableCollection<SortModeOption> _sortOptions = new();
    private SortModeOption? _selectedSortOption;

    private ObservableCollection<Track> _visibleTracks = new();
    private ObservableCollection<Album> _visibleAlbums = new();
    private string _searchText = string.Empty;
    private Track? _selectedTrack;
    private Album? _selectedAlbum;
    private bool _isLoading;
    private string _summaryText = string.Empty;

    public LibraryBrowseMode BrowseMode
    {
        get => _browseMode;
        set
        {
            if (SetProperty(ref _browseMode, value))
            {
                OnPropertyChanged(nameof(IsAlbumsMode));
                OnPropertyChanged(nameof(IsSongsMode));
                OnPropertyChanged(nameof(IsFavoritesMode));
                OnPropertyChanged(nameof(ModeTitle));
                ApplyFilter();
            }
        }
    }

    public bool IsAlbumsMode => BrowseMode == LibraryBrowseMode.Albums;
    public bool IsSongsMode => BrowseMode == LibraryBrowseMode.Songs;
    public bool IsFavoritesMode => BrowseMode == LibraryBrowseMode.Favorites;

    public string ModeTitle => BrowseMode switch
    {
        LibraryBrowseMode.Albums => Loc.T("专辑"),
        LibraryBrowseMode.Songs => Loc.T("全部歌曲"),
        LibraryBrowseMode.Favorites => Loc.T("我的收藏"),
        _ => Loc.T("音乐库")
    };

    public LibrarySortMode SortMode
    {
        get => _sortMode;
        set
        {
            if (SetProperty(ref _sortMode, value))
            {
                SyncSelectedSortOption();
                ApplyFilter();
            }
        }
    }

    public bool SortDescending
    {
        get => _sortDescending;
        set
        {
            if (SetProperty(ref _sortDescending, value))
            {
                OnPropertyChanged(nameof(SortDirectionText));
                ApplyFilter();
            }
        }
    }

    public string SortDirectionText => SortDescending ? "↓" : "↑";

    public ObservableCollection<SortModeOption> SortOptions
    {
        get => _sortOptions;
        private set => SetProperty(ref _sortOptions, value);
    }

    public SortModeOption? SelectedSortOption
    {
        get => _selectedSortOption;
        set
        {
            if (SetProperty(ref _selectedSortOption, value) && value != null && value.Mode != _sortMode)
            {
                _sortMode = value.Mode;
                OnPropertyChanged(nameof(SortMode));
                ApplyFilter();
            }
        }
    }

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

    public ObservableCollection<Track> VisibleTracks
    {
        get => _visibleTracks;
        private set => SetProperty(ref _visibleTracks, value);
    }

    public ObservableCollection<Album> VisibleAlbums
    {
        get => _visibleAlbums;
        private set => SetProperty(ref _visibleAlbums, value);
    }

    public Track? SelectedTrack
    {
        get => _selectedTrack;
        set => SetProperty(ref _selectedTrack, value);
    }

    public Album? SelectedAlbum
    {
        get => _selectedAlbum;
        set => SetProperty(ref _selectedAlbum, value);
    }

    public bool IsLoading
    {
        get => _isLoading;
        private set
        {
            if (SetProperty(ref _isLoading, value))
            {
                OnPropertyChanged(nameof(IsEmpty));
            }
        }
    }

    public bool IsEmpty => !IsLoading && (IsAlbumsMode ? VisibleAlbums.Count == 0 : VisibleTracks.Count == 0);

    public int TotalTrackCount => _allTracks.Count;
    public int TotalAlbumCount => _allAlbums.Count;
    public int FavoriteTrackCount => _favoriteTracks.Count;
    public int VisibleItemCount => IsAlbumsMode ? VisibleAlbums.Count : VisibleTracks.Count;

    public string SummaryText
    {
        get => _summaryText;
        private set => SetProperty(ref _summaryText, value);
    }

    public LibraryBrowseViewModel(LibraryService library, AudioEngine engine, SettingsService? settings = null)
    {
        _library = library;
        _engine = engine;
        _settings = settings;

        BuildSortOptions();
        Loc.LanguageChanged += OnLanguageChanged;
        UpdateSummary();
        _ = RefreshAsync();
    }

    public void SetBrowseMode(LibraryBrowseMode mode)
    {
        BrowseMode = mode;
    }

    public void ToggleSortDirection()
    {
        SortDescending = !SortDescending;
    }

    public async Task RefreshAsync()
    {
        IsLoading = true;
        try
        {
            List<Track> tracks = await _library.GetAllTracksAsync();
            List<Album> albums = await _library.GetAlbumsAsync();
            List<Track> favorites = await _library.GetFavoritesAsync();

            _allTracks.Clear();
            _allTracks.AddRange(tracks);

            _allAlbums.Clear();
            _allAlbums.AddRange(albums);

            _favoriteTracks.Clear();
            _favoriteTracks.AddRange(favorites);

            OnPropertyChanged(nameof(TotalTrackCount));
            OnPropertyChanged(nameof(TotalAlbumCount));
            OnPropertyChanged(nameof(FavoriteTrackCount));

            ApplyFilter();
        }
        catch (Exception ex)
        {
            SummaryText = $"{Loc.T("加载失败")}: {ex.Message}";
        }
        finally
        {
            IsLoading = false;
        }
    }

    public void PlayTrack(Track? track)
    {
        if (track == null) return;

        List<Track> queue = VisibleTracks.ToList();
        int idx = queue.IndexOf(track);
        if (idx < 0)
        {
            idx = queue.FindIndex(t => t.Id == track.Id);
        }
        if (idx < 0)
        {
            queue.Add(track);
            idx = queue.Count - 1;
        }

        _engine.SetQueue(queue, idx);
        _engine.Play();
    }

    public void PlayAlbum(Album? album)
    {
        if (album == null || album.Tracks.Count == 0) return;

        _engine.SetQueue(album.Tracks, 0);
        _engine.Play();
    }

    public void PlayAllVisible()
    {
        if (IsAlbumsMode)
        {
            Album? first = VisibleAlbums.FirstOrDefault(a => a.Tracks.Count > 0);
            if (first != null)
            {
                PlayAlbum(first);
            }
            return;
        }

        if (VisibleTracks.Count == 0) return;
        _engine.SetQueue(VisibleTracks.ToList(), 0);
        _engine.Play();
    }

    public async Task ToggleFavoriteAsync(Track? track)
    {
        if (track == null) return;

        await _library.ToggleFavoriteAsync(track.Id);
        bool nextState = !track.IsFavorite;
        track.IsFavorite = nextState;

        foreach (Track item in _allTracks)
        {
            if (item.Id == track.Id)
            {
                item.IsFavorite = nextState;
            }
        }

        foreach (Album album in _allAlbums)
        {
            foreach (Track albumTrack in album.Tracks)
            {
                if (albumTrack.Id == track.Id)
                {
                    albumTrack.IsFavorite = nextState;
                }
            }
        }

        if (nextState)
        {
            if (_favoriteTracks.All(t => t.Id != track.Id))
            {
                _favoriteTracks.Insert(0, track);
            }
        }
        else
        {
            _favoriteTracks.RemoveAll(t => t.Id == track.Id);
        }

        OnPropertyChanged(nameof(FavoriteTrackCount));
        ApplyFilter();
    }

    public static bool TryGetCachedCoverBitmap(string? coverPath, int decodeWidth, out Bitmap? bitmap)
    {
        bitmap = null;
        if (string.IsNullOrWhiteSpace(coverPath)) return false;
        string key = BuildCoverCacheKey(coverPath, decodeWidth);
        return s_coverCache.TryGetValue(key, out bitmap);
    }

    public Task<Bitmap?> GetCoverBitmapAsync(string? coverPath, int decodeWidth = 180)
        => GetOrLoadCoverBitmapAsync(coverPath, decodeWidth);

    public static Task<Bitmap?> GetOrLoadCoverBitmapAsync(string? coverPath, int decodeWidth = 180)
    {
        if (string.IsNullOrWhiteSpace(coverPath))
        {
            return Task.FromResult<Bitmap?>(null);
        }

        int width = Math.Clamp(decodeWidth, 32, 512);
        string key = BuildCoverCacheKey(coverPath, width);

        if (s_coverCache.TryGetValue(key, out Bitmap? cached))
        {
            return Task.FromResult(cached);
        }

        return s_coverInFlight.GetOrAdd(key, _ => LoadCoverBitmapCoreAsync(coverPath, width, key));
    }

    private static async Task<Bitmap?> LoadCoverBitmapCoreAsync(string coverPath, int decodeWidth, string cacheKey)
    {
        try
        {
            Bitmap? decoded;
            if (coverPath.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                coverPath.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                try
                {
                    byte[] bytes = await s_httpCoverClient.GetByteArrayAsync(coverPath).ConfigureAwait(false);
                    decoded = await Task.Run(() =>
                    {
                        using var ms = new MemoryStream(bytes);
                        return Bitmap.DecodeToWidth(ms, decodeWidth, BitmapInterpolationMode.MediumQuality);
                    }).ConfigureAwait(false);
                }
                catch
                {
                    decoded = null;
                }
            }
            else
            {
                decoded = await Task.Run(() =>
                {
                    if (!File.Exists(coverPath))
                    {
                        return null;
                    }

                    try
                    {
                        using var stream = new FileStream(coverPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                        return Bitmap.DecodeToWidth(stream, decodeWidth, BitmapInterpolationMode.MediumQuality);
                    }
                    catch
                    {
                        return null;
                    }
                }).ConfigureAwait(false);
            }

            if (decoded != null)
            {
                s_coverCache[cacheKey] = decoded;
                s_coverCacheOrder.Enqueue(cacheKey);
                while (s_coverCache.Count > MaxCoverCacheEntries && s_coverCacheOrder.TryDequeue(out string? oldestKey))
                {
                    if (!string.Equals(oldestKey, cacheKey, StringComparison.OrdinalIgnoreCase))
                    {
                        s_coverCache.TryRemove(oldestKey, out _);
                    }
                }
            }

            return decoded;
        }
        finally
        {
            s_coverInFlight.TryRemove(cacheKey, out _);
        }
    }

    private static string BuildCoverCacheKey(string coverPath, int decodeWidth)
        => $"{coverPath}|{decodeWidth}";

    private void ApplyFilter()
    {
        string query = SearchText.Trim();

        if (IsAlbumsMode)
        {
            IEnumerable<Album> albums = string.IsNullOrWhiteSpace(query)
                ? _allAlbums
                : _allAlbums.Where(a =>
                    (!string.IsNullOrEmpty(a.Name) && a.Name.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrEmpty(a.Artist) && a.Artist.Contains(query, StringComparison.OrdinalIgnoreCase)));

            albums = SortAlbums(albums);
            VisibleAlbums = new ObservableCollection<Album>(albums);
        }
        else
        {
            IReadOnlyList<Track> source = IsFavoritesMode ? _favoriteTracks : _allTracks;
            IEnumerable<Track> tracks = string.IsNullOrWhiteSpace(query)
                ? source
                : source.Where(t => MatchesTrack(t, query));

            tracks = SortTracks(tracks);
            VisibleTracks = new ObservableCollection<Track>(tracks);
        }

        OnPropertyChanged(nameof(VisibleItemCount));
        OnPropertyChanged(nameof(IsEmpty));
        UpdateSummary();
    }

    private IEnumerable<Track> SortTracks(IEnumerable<Track> tracks)
    {
        IOrderedEnumerable<Track> ordered = SortMode switch
        {
            LibrarySortMode.Artist => SortDescending
                ? tracks.OrderByDescending(t => t.Artist, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(t => t.Album, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(t => t.TrackNumber)
                : tracks.OrderBy(t => t.Artist, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(t => t.Album, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(t => t.TrackNumber),

            LibrarySortMode.Album => SortDescending
                ? tracks.OrderByDescending(t => t.Album, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(t => t.DiscNumber)
                    .ThenBy(t => t.TrackNumber)
                : tracks.OrderBy(t => t.Album, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(t => t.DiscNumber)
                    .ThenBy(t => t.TrackNumber),

            LibrarySortMode.Format => SortDescending
                ? tracks.OrderByDescending(t => t.Format.ToString(), StringComparer.OrdinalIgnoreCase)
                    .ThenByDescending(t => t.SampleRate)
                    .ThenBy(t => t.DisplayTitle, StringComparer.CurrentCultureIgnoreCase)
                : tracks.OrderBy(t => t.Format.ToString(), StringComparer.OrdinalIgnoreCase)
                    .ThenByDescending(t => t.SampleRate)
                    .ThenBy(t => t.DisplayTitle, StringComparer.CurrentCultureIgnoreCase),

            _ => SortDescending
                ? tracks.OrderByDescending(t => t.DisplayTitle, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(t => t.Artist, StringComparer.CurrentCultureIgnoreCase)
                : tracks.OrderBy(t => t.DisplayTitle, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(t => t.Artist, StringComparer.CurrentCultureIgnoreCase)
        };

        return ordered;
    }

    private IEnumerable<Album> SortAlbums(IEnumerable<Album> albums)
    {
        IOrderedEnumerable<Album> ordered = SortMode switch
        {
            LibrarySortMode.Artist => SortDescending
                ? albums.OrderByDescending(a => a.Artist, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                : albums.OrderBy(a => a.Artist, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase),

            LibrarySortMode.Format => SortDescending
                ? albums.OrderByDescending(a => a.Tracks.FirstOrDefault()?.Format.ToString() ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                : albums.OrderBy(a => a.Tracks.FirstOrDefault()?.Format.ToString() ?? string.Empty, StringComparer.OrdinalIgnoreCase)
                    .ThenBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase),

            _ => SortDescending
                ? albums.OrderByDescending(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
                : albums.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)
        };

        return ordered;
    }

    private static bool MatchesTrack(Track t, string query)
    {
        return (!string.IsNullOrEmpty(t.Title) && t.Title.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
               (!string.IsNullOrEmpty(t.Artist) && t.Artist.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
               (!string.IsNullOrEmpty(t.Album) && t.Album.Contains(query, StringComparison.OrdinalIgnoreCase)) ||
               (!string.IsNullOrEmpty(t.FilePath) && Path.GetFileName(t.FilePath).Contains(query, StringComparison.OrdinalIgnoreCase));
    }

    private void BuildSortOptions()
    {
        SortOptions = new ObservableCollection<SortModeOption>
        {
            new(LibrarySortMode.Title, Loc.T("按标题")),
            new(LibrarySortMode.Artist, Loc.T("按艺术家")),
            new(LibrarySortMode.Album, Loc.T("按专辑")),
            new(LibrarySortMode.Format, Loc.T("按格式"))
        };
        SyncSelectedSortOption();
    }

    private void SyncSelectedSortOption()
    {
        SelectedSortOption = SortOptions.FirstOrDefault(o => o.Mode == _sortMode) ?? SortOptions.FirstOrDefault();
    }

    private void UpdateSummary()
    {
        if (IsAlbumsMode)
        {
            SummaryText = $"{VisibleAlbums.Count} / {TotalAlbumCount} {Loc.T("张专辑")} · {TotalTrackCount} {Loc.T("歌曲")}";
        }
        else if (IsFavoritesMode)
        {
            SummaryText = $"{VisibleTracks.Count} / {FavoriteTrackCount} {Loc.T("歌曲")}";
        }
        else
        {
            SummaryText = $"{VisibleTracks.Count} / {TotalTrackCount} {Loc.T("歌曲")}";
        }
    }

    private void OnLanguageChanged(string _)
    {
        if (Dispatcher.UIThread.CheckAccess())
        {
            BuildSortOptions();
            OnPropertyChanged(nameof(ModeTitle));
            UpdateSummary();
        }
        else
        {
            Dispatcher.UIThread.Post(() =>
            {
                BuildSortOptions();
                OnPropertyChanged(nameof(ModeTitle));
                UpdateSummary();
            });
        }
    }
}
