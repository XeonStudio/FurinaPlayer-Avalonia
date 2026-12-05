using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using FurinaPlayer.Audio;
using FurinaPlayer.Avalonia.Controls;
using FurinaPlayer.Core.Models;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.ViewModels;

public enum StreamingSecondaryMode
{
    None,
    CollectionDetail,
    AccountAuth,
    PluginDirectUrl
}

public sealed class StreamingPlatformItem : ViewModelBase
{
    private bool _isSelected;
    private string _subtitle = string.Empty;
    private string _statusBadgeText = string.Empty;
    private bool _isConnected;

    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public FluentIconKind IconKind { get; init; } = FluentIconKind.MusicHero;
    public bool IsAvailable { get; init; } = true;

    public string Subtitle
    {
        get => _subtitle;
        set => SetProperty(ref _subtitle, value);
    }

    public string StatusBadgeText
    {
        get => _statusBadgeText;
        set => SetProperty(ref _statusBadgeText, value);
    }

    public bool IsConnected
    {
        get => _isConnected;
        set => SetProperty(ref _isConnected, value);
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}

public sealed class StreamingResultRowItem
{
    public int Index { get; init; }
    public StreamingTrackInfo Model { get; init; } = null!;
    public string Title { get; init; } = string.Empty;
    public string SubLine { get; init; } = string.Empty;
    public string SourceName { get; init; } = string.Empty;
    public string QualityLine { get; init; } = string.Empty;
    public string DurationText { get; init; } = "--:--";
    public string? CoverUrl { get; init; }
    public bool IsCollection { get; init; }
}

public sealed class StreamingViewModel : ViewModelBase
{
    public const string PlatformNetease = "网易云音乐";
    public const string PlatformQQ = "QQ 音乐";
    public const string PlatformBilibili = "Bilibili";
    public const string PlatformYouTube = "YouTube";
    public const string PlatformSoundCloud = "SoundCloud";
    public const string PlatformSpotify = "Spotify";
    public const string PlatformTidal = "TIDAL";
    public const string PlatformQobuz = "Qobuz";
    public const string PlatformPlugin = "插件音源";

    private static readonly string RecentSearchesPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "FurinaPlayer",
        "streaming_recent_searches.json");

    private readonly AudioEngine _engine;
    private readonly SettingsService? _settings;
    private readonly StreamingService _streamingService;
    private CancellationTokenSource? _searchCts;
    private CancellationTokenSource? _detailCts;

    private string _selectedPlatform = PlatformNetease;
    private int _selectedSearchType = 1; // 1=Song, 10=Album, 100=Artist, 1000=Playlist
    private string _selectedQuality = "高音质";
    private string _searchQuery = string.Empty;
    private string _directStreamUrl = string.Empty;
    private string _cookieInput = string.Empty;
    private bool _isSearching;
    private bool _isAuthenticating;
    private bool _isLoadingDetail;
    private string _statusMessage = string.Empty;
    private string _searchSummaryText = string.Empty;
    private string _authStatusMessage = string.Empty;
    private StreamingTrackInfo? _selectedTrack;
    private StreamingResultRowItem? _selectedResultRow;
    private StreamingAccountInfo _currentNeteaseAccount;
    private StreamingAccountInfo _currentQQAccount;
    private StreamingAccountInfo _currentSpotifyAccount;

    private StreamingSecondaryMode _secondaryMode = StreamingSecondaryMode.None;
    private string _detailTitle = string.Empty;
    private string _detailSubtitle = string.Empty;
    private string _detailBadgeText = string.Empty;
    private string? _detailCoverUrl;
    private int _detailSourceSearchType = 1000;

    public ObservableCollection<StreamingPlatformItem> Platforms { get; } = new();
    public ObservableCollection<StreamingTrackInfo> SearchResults { get; } = new();
    public ObservableCollection<StreamingResultRowItem> ResultRows { get; } = new();
    public ObservableCollection<StreamingResultRowItem> DetailTracks { get; } = new();
    public ObservableCollection<string> RecentSearches { get; } = new();

    public IReadOnlyList<string> QualityOptions { get; } = new[]
    {
        "高音质",
        "无损 FLAC",
        "Hi-Res FLAC",
        "标准 128k"
    };

    public int PlatformCount => Platforms.Count;
    public int RecentSearchCount => RecentSearches.Count;
    public bool HasRecentSearches => RecentSearches.Count > 0;

    public StreamingSecondaryMode SecondaryMode
    {
        get => _secondaryMode;
        private set
        {
            if (SetProperty(ref _secondaryMode, value))
            {
                OnPropertyChanged(nameof(IsMainResultsVisible));
                OnPropertyChanged(nameof(IsCollectionDetailVisible));
                OnPropertyChanged(nameof(IsAccountAuthVisible));
                OnPropertyChanged(nameof(IsPluginDirectUrlVisible));
            }
        }
    }

    public bool IsMainResultsVisible => SecondaryMode == StreamingSecondaryMode.None;
    public bool IsCollectionDetailVisible => SecondaryMode == StreamingSecondaryMode.CollectionDetail;
    public bool IsAccountAuthVisible => SecondaryMode == StreamingSecondaryMode.AccountAuth;
    public bool IsPluginDirectUrlVisible => SecondaryMode == StreamingSecondaryMode.PluginDirectUrl;

    public string SelectedPlatform
    {
        get => _selectedPlatform;
        set
        {
            if (SetProperty(ref _selectedPlatform, value))
            {
                SyncPlatformSelectionFlags();
                OnPropertyChanged(nameof(IsNeteaseSelected));
                OnPropertyChanged(nameof(IsQQSelected));
                OnPropertyChanged(nameof(IsSpotifySelected));
                OnPropertyChanged(nameof(IsPluginSelected));
                OnPropertyChanged(nameof(ActivePlatformAccountHint));
                OnPropertyChanged(nameof(CanCookieAuthenticate));
                OnPropertyChanged(nameof(ActiveAccountDisplayName));
                OnPropertyChanged(nameof(ActiveAccountSubtitle));
                OnPropertyChanged(nameof(ActiveAccountAvatarUrl));
                OnPropertyChanged(nameof(HasActiveAccountAvatar));
                OnPropertyChanged(nameof(IsActiveAccountLoggedIn));
            }
        }
    }

    public bool IsNeteaseSelected => string.Equals(SelectedPlatform, PlatformNetease, StringComparison.Ordinal);
    public bool IsQQSelected => string.Equals(SelectedPlatform, PlatformQQ, StringComparison.Ordinal);
    public bool IsSpotifySelected => string.Equals(SelectedPlatform, PlatformSpotify, StringComparison.Ordinal);
    public bool IsPluginSelected => string.Equals(SelectedPlatform, PlatformPlugin, StringComparison.Ordinal);
    public bool CanCookieAuthenticate => IsNeteaseSelected || IsQQSelected || IsSpotifySelected;

    public int SelectedSearchType
    {
        get => _selectedSearchType;
        set
        {
            if (SetProperty(ref _selectedSearchType, value))
            {
                OnPropertyChanged(nameof(IsSongTypeSelected));
                OnPropertyChanged(nameof(IsAlbumTypeSelected));
                OnPropertyChanged(nameof(IsArtistTypeSelected));
                OnPropertyChanged(nameof(IsPlaylistTypeSelected));
            }
        }
    }

    public bool IsSongTypeSelected => SelectedSearchType == 1;
    public bool IsAlbumTypeSelected => SelectedSearchType == 10;
    public bool IsArtistTypeSelected => SelectedSearchType == 100;
    public bool IsPlaylistTypeSelected => SelectedSearchType == 1000;

    public string SelectedQuality
    {
        get => _selectedQuality;
        set => SetProperty(ref _selectedQuality, value);
    }

    public string SearchQuery
    {
        get => _searchQuery;
        set => SetProperty(ref _searchQuery, value);
    }

    public string DirectStreamUrl
    {
        get => _directStreamUrl;
        set => SetProperty(ref _directStreamUrl, value);
    }

    public string CookieInput
    {
        get => _cookieInput;
        set => SetProperty(ref _cookieInput, value);
    }

    public bool IsSearching
    {
        get => _isSearching;
        private set => SetProperty(ref _isSearching, value);
    }

    public bool IsAuthenticating
    {
        get => _isAuthenticating;
        private set => SetProperty(ref _isAuthenticating, value);
    }

    public bool IsLoadingDetail
    {
        get => _isLoadingDetail;
        private set => SetProperty(ref _isLoadingDetail, value);
    }

    public string StatusMessage
    {
        get => _statusMessage;
        private set => SetProperty(ref _statusMessage, value);
    }

    public string SearchSummaryText
    {
        get => _searchSummaryText;
        private set => SetProperty(ref _searchSummaryText, value);
    }

    public string AuthStatusMessage
    {
        get => _authStatusMessage;
        private set => SetProperty(ref _authStatusMessage, value);
    }

    public StreamingTrackInfo? SelectedTrack
    {
        get => _selectedTrack;
        set => SetProperty(ref _selectedTrack, value);
    }

    public StreamingResultRowItem? SelectedResultRow
    {
        get => _selectedResultRow;
        set
        {
            if (SetProperty(ref _selectedResultRow, value))
            {
                SelectedTrack = value?.Model;
            }
        }
    }

    public string DetailTitle
    {
        get => _detailTitle;
        private set => SetProperty(ref _detailTitle, value);
    }

    public string DetailSubtitle
    {
        get => _detailSubtitle;
        private set => SetProperty(ref _detailSubtitle, value);
    }

    public string DetailBadgeText
    {
        get => _detailBadgeText;
        private set => SetProperty(ref _detailBadgeText, value);
    }

    public string? DetailCoverUrl
    {
        get => _detailCoverUrl;
        private set => SetProperty(ref _detailCoverUrl, value);
    }

    public StreamingAccountInfo CurrentNeteaseAccount
    {
        get => _currentNeteaseAccount;
        private set
        {
            if (SetProperty(ref _currentNeteaseAccount, value))
            {
                RaiseAccountPropertiesChanged();
            }
        }
    }

    public StreamingAccountInfo CurrentQQAccount
    {
        get => _currentQQAccount;
        private set
        {
            if (SetProperty(ref _currentQQAccount, value))
            {
                RaiseAccountPropertiesChanged();
            }
        }
    }

    public StreamingAccountInfo CurrentSpotifyAccount
    {
        get => _currentSpotifyAccount;
        private set
        {
            if (SetProperty(ref _currentSpotifyAccount, value))
            {
                RaiseAccountPropertiesChanged();
            }
        }
    }

    public bool IsNeteaseLoggedIn => CurrentNeteaseAccount.IsLoggedIn;
    public bool IsQQLoggedIn => CurrentQQAccount.IsLoggedIn;
    public bool IsSpotifyLoggedIn => CurrentSpotifyAccount.IsLoggedIn;

    public string NeteaseStatusText => IsNeteaseLoggedIn
        ? Loc.F("已登录 · {0}", string.IsNullOrWhiteSpace(CurrentNeteaseAccount.Nickname) ? Loc.T("网易云用户") : CurrentNeteaseAccount.Nickname)
        : Loc.T("未登录 (支持 Cookie)");

    public string NeteaseAccountDetail => IsNeteaseLoggedIn
        ? $"{CurrentNeteaseAccount.VipStatus} · ID: {CurrentNeteaseAccount.UserId}"
        : Loc.T("导入 MUSIC_U 可解锁无损/黑胶曲库");

    public string QQStatusText => IsQQLoggedIn
        ? Loc.F("已登录 · {0}", string.IsNullOrWhiteSpace(CurrentQQAccount.Nickname) ? Loc.T("QQ 音乐用户") : CurrentQQAccount.Nickname)
        : Loc.T("未登录 (支持 Cookie)");

    public string QQAccountDetail => IsQQLoggedIn
        ? $"{CurrentQQAccount.VipStatus} · UIN: {CurrentQQAccount.UserIdStr}"
        : Loc.T("导入 QQ 音乐 Cookie 后即可同步歌单");

    public string SpotifyStatusText => IsSpotifyLoggedIn
        ? Loc.F("已登录 · {0}", string.IsNullOrWhiteSpace(CurrentSpotifyAccount.Nickname) ? "Spotify" : CurrentSpotifyAccount.Nickname)
        : Loc.T("未登录 (可导入 Token)");

    public string ActiveAccountDisplayName
    {
        get
        {
            var acc = _streamingService.GetAccount(SelectedPlatform);
            if (acc.IsLoggedIn && !string.IsNullOrWhiteSpace(acc.Nickname))
            {
                return acc.Nickname;
            }
            if (CurrentNeteaseAccount.IsLoggedIn && !string.IsNullOrWhiteSpace(CurrentNeteaseAccount.Nickname))
            {
                return CurrentNeteaseAccount.Nickname;
            }
            return Loc.T("未登录账号");
        }
    }

    public string ActiveAccountSubtitle
    {
        get
        {
            var acc = _streamingService.GetAccount(SelectedPlatform);
            if (acc.IsLoggedIn)
            {
                return $"{acc.Platform} · {acc.VipStatus} · {Loc.T("在线")}";
            }
            if (CurrentNeteaseAccount.IsLoggedIn)
            {
                return $"{CurrentNeteaseAccount.Platform} · {CurrentNeteaseAccount.VipStatus} · {Loc.T("在线")}";
            }
            return Loc.T("点击右侧或账号卡片管理登录");
        }
    }

    public string? ActiveAccountAvatarUrl
    {
        get
        {
            var acc = _streamingService.GetAccount(SelectedPlatform);
            if (acc.IsLoggedIn && !string.IsNullOrWhiteSpace(acc.AvatarUrl))
            {
                return acc.AvatarUrl;
            }
            if (CurrentNeteaseAccount.IsLoggedIn && !string.IsNullOrWhiteSpace(CurrentNeteaseAccount.AvatarUrl))
            {
                return CurrentNeteaseAccount.AvatarUrl;
            }
            return null;
        }
    }

    public bool HasActiveAccountAvatar => !string.IsNullOrWhiteSpace(ActiveAccountAvatarUrl);
    public bool IsActiveAccountLoggedIn => _streamingService.GetAccount(SelectedPlatform).IsLoggedIn || CurrentNeteaseAccount.IsLoggedIn;

    public string ActivePlatformAccountHint => SelectedPlatform switch
    {
        PlatformNetease => Loc.T("支持直接粘贴网易云音乐账号凭据中的 MUSIC_U 字段值或完整 Cookie 字符串："),
        PlatformQQ => Loc.T("支持粘贴 QQ 音乐网页端 Cookie（包含 uin / qm_keyst 等字段）："),
        PlatformSpotify => Loc.T("支持粘贴 Spotify Web API Access Token 或网页端 sp_dc Cookie："),
        _ => Loc.T("当前平台无需登录即可使用，或可切换至支持账号认证的平台导入凭据。")
    };

    public StreamingViewModel(AudioEngine engine, SettingsService? settings)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _settings = settings;
        _streamingService = new StreamingService(settings);

        _currentNeteaseAccount = _streamingService.CurrentNeteaseAccount;
        _currentQQAccount = _streamingService.CurrentQQAccount;
        _currentSpotifyAccount = _streamingService.CurrentSpotifyAccount;

        BuildPlatformList();
        LoadRecentSearches();

        _streamingService.AccountStateChanged += OnAccountStateChanged;
        Loc.LanguageChanged += OnLanguageChanged;

        StatusMessage = Loc.T("就绪");
        SearchSummaryText = Loc.T("输入关键词搜索歌曲、专辑、艺人或歌单，或从左侧选择最近搜索。");
    }

    private void BuildPlatformList()
    {
        Platforms.Clear();
        Platforms.Add(new StreamingPlatformItem { Id = "netease", Name = PlatformNetease, IconKind = FluentIconKind.MusicHero, IsAvailable = true });
        Platforms.Add(new StreamingPlatformItem { Id = "qq", Name = PlatformQQ, IconKind = FluentIconKind.HiRes, IsAvailable = true });
        Platforms.Add(new StreamingPlatformItem { Id = "bilibili", Name = PlatformBilibili, IconKind = FluentIconKind.Streaming, IsAvailable = true });
        Platforms.Add(new StreamingPlatformItem { Id = "youtube", Name = PlatformYouTube, IconKind = FluentIconKind.NowPlaying, IsAvailable = true });
        Platforms.Add(new StreamingPlatformItem { Id = "soundcloud", Name = PlatformSoundCloud, IconKind = FluentIconKind.Spatial, IsAvailable = false });
        Platforms.Add(new StreamingPlatformItem { Id = "spotify", Name = PlatformSpotify, IconKind = FluentIconKind.AudioEditor, IsAvailable = true });
        Platforms.Add(new StreamingPlatformItem { Id = "tidal", Name = PlatformTidal, IconKind = FluentIconKind.HiRes, IsAvailable = false });
        Platforms.Add(new StreamingPlatformItem { Id = "qobuz", Name = PlatformQobuz, IconKind = FluentIconKind.Dynamics, IsAvailable = false });
        Platforms.Add(new StreamingPlatformItem { Id = "plugin", Name = PlatformPlugin, IconKind = FluentIconKind.VstPlugin, IsAvailable = true });

        RefreshPlatformStatuses();
        SyncPlatformSelectionFlags();
        OnPropertyChanged(nameof(PlatformCount));
    }

    private void RefreshPlatformStatuses()
    {
        foreach (var item in Platforms)
        {
            switch (item.Id)
            {
                case "netease":
                    item.IsConnected = CurrentNeteaseAccount.IsLoggedIn;
                    item.Subtitle = CurrentNeteaseAccount.IsLoggedIn
                        ? $"{Loc.T("已登录")} · {CurrentNeteaseAccount.Nickname}"
                        : Loc.T("未登录");
                    item.StatusBadgeText = CurrentNeteaseAccount.IsLoggedIn ? Loc.T("已登录") : Loc.T("可用");
                    break;
                case "qq":
                    item.IsConnected = CurrentQQAccount.IsLoggedIn;
                    item.Subtitle = CurrentQQAccount.IsLoggedIn
                        ? $"{Loc.T("已登录")} · {CurrentQQAccount.Nickname}"
                        : Loc.T("未登录");
                    item.StatusBadgeText = CurrentQQAccount.IsLoggedIn ? Loc.T("已登录") : Loc.T("未登录");
                    break;
                case "bilibili":
                    item.IsConnected = true;
                    item.Subtitle = Loc.T("游客模式");
                    item.StatusBadgeText = Loc.T("可用");
                    break;
                case "youtube":
                    item.IsConnected = true;
                    item.Subtitle = Loc.T("内置搜索");
                    item.StatusBadgeText = Loc.T("可用");
                    break;
                case "soundcloud":
                    item.IsConnected = false;
                    item.Subtitle = Loc.T("未授权");
                    item.StatusBadgeText = Loc.T("未登录");
                    break;
                case "spotify":
                    item.IsConnected = CurrentSpotifyAccount.IsLoggedIn;
                    item.Subtitle = CurrentSpotifyAccount.IsLoggedIn
                        ? $"{Loc.T("已登录")} · {CurrentSpotifyAccount.Nickname}"
                        : Loc.T("未登录 (可导入Token)");
                    item.StatusBadgeText = CurrentSpotifyAccount.IsLoggedIn ? Loc.T("已登录") : Loc.T("未登录");
                    break;
                case "tidal":
                case "qobuz":
                    item.IsConnected = false;
                    item.Subtitle = Loc.T("未登录");
                    item.StatusBadgeText = Loc.T("未登录");
                    break;
                case "plugin":
                    item.IsConnected = true;
                    item.Subtitle = Loc.T("已就绪");
                    item.StatusBadgeText = Loc.T("已就绪");
                    break;
            }
        }
    }

    private void SyncPlatformSelectionFlags()
    {
        foreach (var item in Platforms)
        {
            item.IsSelected = string.Equals(item.Name, SelectedPlatform, StringComparison.Ordinal);
        }
    }

    public void SelectPlatform(string platform)
    {
        if (string.IsNullOrWhiteSpace(platform)) return;
        SelectedPlatform = platform;

        if (string.Equals(platform, PlatformPlugin, StringComparison.Ordinal))
        {
            SecondaryMode = StreamingSecondaryMode.PluginDirectUrl;
        }
        else if (SecondaryMode == StreamingSecondaryMode.PluginDirectUrl)
        {
            SecondaryMode = StreamingSecondaryMode.None;
        }
    }

    public void SelectSearchType(int searchType)
    {
        SelectedSearchType = searchType;
        SecondaryMode = StreamingSecondaryMode.None;
    }

    public void OpenAccountAuthView()
    {
        SecondaryMode = StreamingSecondaryMode.AccountAuth;
    }

    public void OpenPluginDirectUrlView()
    {
        SecondaryMode = StreamingSecondaryMode.PluginDirectUrl;
    }

    public void CloseSecondaryView()
    {
        SecondaryMode = StreamingSecondaryMode.None;
    }

    public async Task SearchAsync()
    {
        string query = SearchQuery.Trim();
        if (string.IsNullOrWhiteSpace(query))
        {
            StatusMessage = Loc.T("请输入搜索关键词或直链 URL");
            return;
        }

        if (Uri.TryCreate(query, UriKind.Absolute, out Uri? uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
        {
            DirectStreamUrl = query;
            PlayDirectUrl(query);
            return;
        }

        SecondaryMode = StreamingSecondaryMode.None;
        AddRecentSearch(query);

        _searchCts?.Cancel();
        _searchCts = new CancellationTokenSource();
        CancellationToken ct = _searchCts.Token;

        IsSearching = true;
        StatusMessage = Loc.F("正在 {0} 搜索“{1}”...", SelectedPlatform, query);

        try
        {
            List<StreamingTrackInfo> list = await _streamingService
                .SearchOnlineTracksAsync(query, offset: 0, limit: 25, searchType: SelectedSearchType, platform: SelectedPlatform, quality: SelectedQuality)
                .ConfigureAwait(false);

            if (ct.IsCancellationRequested) return;

            Dispatcher.UIThread.Post(() =>
            {
                SearchResults.Clear();
                ResultRows.Clear();
                int idx = 1;
                foreach (StreamingTrackInfo item in list)
                {
                    SearchResults.Add(item);
                    ResultRows.Add(BuildRowItem(idx++, item, SelectedSearchType));
                }

                SearchSummaryText = list.Count > 0
                    ? $"已搜索到 {list.Count} 条高质量流媒体结果，数据来源于 {SelectedPlatform}。"
                    : Loc.T("未搜索到相关结果，请尝试更换关键词或切换平台");
                StatusMessage = list.Count > 0
                    ? Loc.F("找到 {0} 条结果 ({1})", list.Count, SelectedPlatform)
                    : Loc.T("未搜索到相关结果");
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() =>
            {
                StatusMessage = $"{Loc.T("搜索失败")}: {ex.Message}";
                SearchSummaryText = StatusMessage;
            });
        }
        finally
        {
            Dispatcher.UIThread.Post(() => IsSearching = false);
        }
    }

    public async Task SearchFromRecentAsync(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return;
        SearchQuery = query;
        await SearchAsync();
    }

    public void ClearRecentSearches()
    {
        RecentSearches.Clear();
        OnPropertyChanged(nameof(RecentSearchCount));
        OnPropertyChanged(nameof(HasRecentSearches));
        SaveRecentSearches();
    }

    public async Task LoadUserPlaylistsAsync()
    {
        IsSearching = true;
        SecondaryMode = StreamingSecondaryMode.None;
        SelectedSearchType = 1000;
        StatusMessage = Loc.F("正在读取 {0} 用户歌单...", SelectedPlatform);

        try
        {
            List<StreamingTrackInfo> playlists = await _streamingService
                .GetUserPlaylistsAsync(SelectedPlatform)
                .ConfigureAwait(false);

            Dispatcher.UIThread.Post(() =>
            {
                SearchResults.Clear();
                ResultRows.Clear();
                int idx = 1;
                foreach (StreamingTrackInfo item in playlists)
                {
                    SearchResults.Add(item);
                    ResultRows.Add(BuildRowItem(idx++, item, 1000));
                }

                SearchSummaryText = playlists.Count > 0
                    ? $"已获取 {playlists.Count} 个歌单（{SelectedPlatform}），点击任意歌单可展开详情。"
                    : Loc.T("未读取到歌单，请确认已导入有效凭据");
                StatusMessage = playlists.Count > 0
                    ? Loc.F("已加载 {0} 个歌单", playlists.Count)
                    : Loc.T("未读取到歌单，请确认已导入有效凭据");
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() => StatusMessage = $"{Loc.T("读取歌单失败")}: {ex.Message}");
        }
        finally
        {
            Dispatcher.UIThread.Post(() => IsSearching = false);
        }
    }

    public async Task OpenCollectionDetailAsync(StreamingTrackInfo? item)
    {
        if (item == null) return;

        _detailCts?.Cancel();
        _detailCts = new CancellationTokenSource();
        CancellationToken ct = _detailCts.Token;

        _detailSourceSearchType = SelectedSearchType is 10 or 100 or 1000 ? SelectedSearchType : 1000;
        DetailTitle = item.Title;
        DetailSubtitle = string.IsNullOrWhiteSpace(item.Artist) ? item.Source : $"{item.Artist} · {item.Source}";
        DetailCoverUrl = item.CoverUrl;
        DetailBadgeText = _detailSourceSearchType switch
        {
            10 => Loc.T("专辑"),
            100 => Loc.T("艺人"),
            _ => Loc.T("歌单")
        };

        DetailTracks.Clear();
        IsLoadingDetail = true;
        SecondaryMode = StreamingSecondaryMode.CollectionDetail;

        try
        {
            List<StreamingTrackInfo> tracks;
            if (_detailSourceSearchType == 10)
            {
                tracks = await _streamingService.GetAlbumTracksAsync(item, ct).ConfigureAwait(false);
            }
            else if (_detailSourceSearchType == 100)
            {
                var res = await _streamingService.GetArtistSongsAsync(item, 0, 50, ct).ConfigureAwait(false);
                tracks = res.Tracks;
            }
            else
            {
                tracks = await _streamingService.GetPlaylistTracksAsync(item, ct).ConfigureAwait(false);
            }

            if (ct.IsCancellationRequested) return;

            Dispatcher.UIThread.Post(() =>
            {
                DetailTracks.Clear();
                int idx = 1;
                foreach (var t in tracks)
                {
                    DetailTracks.Add(BuildRowItem(idx++, t, 1));
                }
                StatusMessage = $"已展开 {DetailBadgeText}：{DetailTitle}（{DetailTracks.Count} 首）";
            });
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() => StatusMessage = $"{Loc.T("加载详情失败")}: {ex.Message}");
        }
        finally
        {
            Dispatcher.UIThread.Post(() => IsLoadingDetail = false);
        }
    }

    public async Task PlayAllDetailTracksAsync()
    {
        if (DetailTracks.Count == 0) return;

        var list = DetailTracks.Select(r => _streamingService.ToTrack(r.Model)).ToList();
        var first = DetailTracks[0].Model;
        string url = first.StreamUrl;
        if (string.IsNullOrWhiteSpace(url) || url.Contains("music/url", StringComparison.OrdinalIgnoreCase))
        {
            url = await _streamingService.ResolvePlayUrlAsync(first.Id, first.Source).ConfigureAwait(false);
        }
        if (!string.IsNullOrWhiteSpace(url))
        {
            list[0].FilePath = url;
        }

        Dispatcher.UIThread.Post(() =>
        {
            _engine.SetQueue(list, 0);
            _engine.Play();
            StatusMessage = Loc.F("正在播放队列: {0}（共 {1} 首）", DetailTitle, list.Count);
        });
    }

    public async Task PlayTrackItemAsync(StreamingTrackInfo? item)
    {
        if (item == null) return;

        if (SelectedSearchType is 10 or 100 or 1000 && SecondaryMode == StreamingSecondaryMode.None)
        {
            await OpenCollectionDetailAsync(item);
            return;
        }

        StatusMessage = Loc.F("正在解析音频流: {0}...", item.Title);

        try
        {
            string resolvedUrl = item.StreamUrl;
            if (string.IsNullOrWhiteSpace(resolvedUrl) || resolvedUrl.Contains("music/url", StringComparison.OrdinalIgnoreCase))
            {
                resolvedUrl = await _streamingService.ResolvePlayUrlAsync(item.Id, item.Source).ConfigureAwait(false);
            }

            if (string.IsNullOrWhiteSpace(resolvedUrl))
            {
                Dispatcher.UIThread.Post(() => StatusMessage = Loc.T("无法获取该曲目的播放地址（可能需要 VIP 凭据或已下架）"));
                return;
            }

            item.StreamUrl = resolvedUrl;
            Track coreTrack = _streamingService.ToTrack(item);

            Dispatcher.UIThread.Post(() =>
            {
                _engine.SetQueue(new[] { coreTrack }, 0);
                _engine.Play();
                StatusMessage = Loc.F("正在播放: {0} - {1}", item.Title, item.Artist);
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() => StatusMessage = $"{Loc.T("播放失败")}: {ex.Message}");
        }
    }

    public void EnqueueTrackItem(StreamingTrackInfo? item)
    {
        if (item == null) return;

        Track coreTrack = _streamingService.ToTrack(item);
        var queue = _engine.Queue.ToList();
        int currentIdx = _engine.QueueIndex;
        queue.Add(coreTrack);

        if (currentIdx < 0)
        {
            _engine.SetQueue(queue, queue.Count - 1);
            _engine.Play();
        }
        else
        {
            _engine.SetQueue(queue, currentIdx);
        }

        StatusMessage = Loc.F("已加入播放队列: {0}", item.Title);
    }

    public void PlayDirectUrl(string? url = null)
    {
        string target = (url ?? DirectStreamUrl).Trim();
        if (string.IsNullOrWhiteSpace(target))
        {
            StatusMessage = Loc.T("请输入有效的 HTTP/HTTPS/M3U8 网络音频直链");
            return;
        }

        var track = new Track
        {
            Title = Path.GetFileNameWithoutExtension(target.Split('?')[0]) is { Length: > 0 } name ? name : "网络音频直链",
            Artist = Loc.T("流媒体直链"),
            Album = target,
            FilePath = target,
            Format = AudioFormat.Unknown
        };

        _engine.SetQueue(new[] { track }, 0);
        _engine.Play();
        StatusMessage = Loc.F("正在串流直链: {0}", target);
    }

    public async Task LoginWithCookieAsync()
    {
        string input = CookieInput.Trim();
        if (string.IsNullOrWhiteSpace(input))
        {
            AuthStatusMessage = Loc.T("请先粘贴有效的 Cookie 或认证 Token");
            return;
        }

        IsAuthenticating = true;
        AuthStatusMessage = Loc.F("正在验证 {0} 登录凭据...", SelectedPlatform);

        try
        {
            StreamingAccountInfo? info = null;
            if (IsNeteaseSelected)
            {
                info = await _streamingService.VerifyAndFetchNeteaseAccountAsync(input).ConfigureAwait(false);
            }
            else if (IsQQSelected)
            {
                info = await _streamingService.VerifyAndFetchQQAccountAsync(input).ConfigureAwait(false);
            }
            else if (IsSpotifySelected)
            {
                info = await _streamingService.VerifyAndFetchSpotifyAccountAsync(input).ConfigureAwait(false);
            }

            Dispatcher.UIThread.Post(() =>
            {
                if (info != null && info.IsLoggedIn)
                {
                    CurrentNeteaseAccount = _streamingService.CurrentNeteaseAccount;
                    CurrentQQAccount = _streamingService.CurrentQQAccount;
                    CurrentSpotifyAccount = _streamingService.CurrentSpotifyAccount;
                    AuthStatusMessage = Loc.F("登录成功：{0} ({1})", info.Nickname, info.VipStatus);
                    StatusMessage = AuthStatusMessage;
                    CookieInput = string.Empty;
                }
                else
                {
                    AuthStatusMessage = Loc.T("凭据验证失败，请确认 Cookie 是否完整且未过期");
                }
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() => AuthStatusMessage = $"{Loc.T("认证异常")}: {ex.Message}");
        }
        finally
        {
            Dispatcher.UIThread.Post(() => IsAuthenticating = false);
        }
    }

    public async Task RefreshAccountStatusAsync(string? platform = null)
    {
        string target = platform ?? SelectedPlatform;
        IsAuthenticating = true;
        AuthStatusMessage = Loc.F("正在刷新 {0} 账号状态...", target);

        try
        {
            bool ok = await _streamingService.RefreshAccountStatusAsync(target).ConfigureAwait(false);
            Dispatcher.UIThread.Post(() =>
            {
                CurrentNeteaseAccount = _streamingService.CurrentNeteaseAccount;
                CurrentQQAccount = _streamingService.CurrentQQAccount;
                CurrentSpotifyAccount = _streamingService.CurrentSpotifyAccount;
                AuthStatusMessage = ok
                    ? Loc.F("{0} 账号状态有效", target)
                    : Loc.F("{0} 当前未登录或凭据已失效", target);
            });
        }
        catch (Exception ex)
        {
            Dispatcher.UIThread.Post(() => AuthStatusMessage = $"{Loc.T("刷新状态失败")}: {ex.Message}");
        }
        finally
        {
            Dispatcher.UIThread.Post(() => IsAuthenticating = false);
        }
    }

    public void Logout(string? platform = null)
    {
        string target = platform ?? SelectedPlatform;
        _streamingService.LogoutPlatform(target);
        CurrentNeteaseAccount = _streamingService.CurrentNeteaseAccount;
        CurrentQQAccount = _streamingService.CurrentQQAccount;
        CurrentSpotifyAccount = _streamingService.CurrentSpotifyAccount;
        AuthStatusMessage = Loc.F("已退出 {0} 账号", target);
        StatusMessage = AuthStatusMessage;
    }

    public void ClearResults()
    {
        SearchResults.Clear();
        ResultRows.Clear();
        SearchQuery = string.Empty;
        StatusMessage = Loc.T("已清空结果");
        SearchSummaryText = Loc.T("输入关键词搜索歌曲、专辑、艺人或歌单，或从左侧选择最近搜索。");
    }

    private StreamingResultRowItem BuildRowItem(int index, StreamingTrackInfo item, int searchType)
    {
        string subLine = string.IsNullOrWhiteSpace(item.Album)
            ? item.Artist
            : $"{item.Artist} / {item.Album}";

        string duration = item.Duration > TimeSpan.Zero
            ? (item.Duration.TotalHours >= 1.0
                ? item.Duration.ToString(@"h\:mm\:ss", CultureInfo.InvariantCulture)
                : item.Duration.ToString(@"m\:ss", CultureInfo.InvariantCulture))
            : "--:--";

        return new StreamingResultRowItem
        {
            Index = index,
            Model = item,
            Title = item.Title,
            SubLine = subLine,
            SourceName = string.IsNullOrWhiteSpace(item.Source) ? SelectedPlatform : item.Source,
            QualityLine = string.IsNullOrWhiteSpace(item.Quality) ? SelectedQuality : item.Quality,
            DurationText = duration,
            CoverUrl = item.CoverUrl,
            IsCollection = searchType is 10 or 100 or 1000
        };
    }

    private void LoadRecentSearches()
    {
        RecentSearches.Clear();
        try
        {
            if (File.Exists(RecentSearchesPath))
            {
                var items = JsonSerializer.Deserialize<List<string>>(File.ReadAllText(RecentSearchesPath));
                if (items != null)
                {
                    foreach (string s in items.Where(x => !string.IsNullOrWhiteSpace(x)).Take(12))
                    {
                        RecentSearches.Add(s.Trim());
                    }
                }
            }
        }
        catch
        {
        }

        if (RecentSearches.Count == 0)
        {
            foreach (string seed in new[] { "原神", "轻涟", "HOYO-MiX", "水神", "山海皆无恙" })
            {
                RecentSearches.Add(seed);
            }
        }

        OnPropertyChanged(nameof(RecentSearchCount));
        OnPropertyChanged(nameof(HasRecentSearches));
    }

    private void AddRecentSearch(string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return;
        for (int i = RecentSearches.Count - 1; i >= 0; i--)
        {
            if (string.Equals(RecentSearches[i], query, StringComparison.OrdinalIgnoreCase))
            {
                RecentSearches.RemoveAt(i);
            }
        }

        RecentSearches.Insert(0, query);
        while (RecentSearches.Count > 12)
        {
            RecentSearches.RemoveAt(RecentSearches.Count - 1);
        }

        OnPropertyChanged(nameof(RecentSearchCount));
        OnPropertyChanged(nameof(HasRecentSearches));
        SaveRecentSearches();
    }

    private void SaveRecentSearches()
    {
        try
        {
            string? dir = Path.GetDirectoryName(RecentSearchesPath);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
            }
            File.WriteAllText(RecentSearchesPath, JsonSerializer.Serialize(RecentSearches.ToList()));
        }
        catch
        {
        }
    }

    private void RaiseAccountPropertiesChanged()
    {
        OnPropertyChanged(nameof(IsNeteaseLoggedIn));
        OnPropertyChanged(nameof(IsQQLoggedIn));
        OnPropertyChanged(nameof(IsSpotifyLoggedIn));
        OnPropertyChanged(nameof(NeteaseStatusText));
        OnPropertyChanged(nameof(NeteaseAccountDetail));
        OnPropertyChanged(nameof(QQStatusText));
        OnPropertyChanged(nameof(QQAccountDetail));
        OnPropertyChanged(nameof(SpotifyStatusText));
        OnPropertyChanged(nameof(ActivePlatformAccountHint));
        OnPropertyChanged(nameof(ActiveAccountDisplayName));
        OnPropertyChanged(nameof(ActiveAccountSubtitle));
        OnPropertyChanged(nameof(ActiveAccountAvatarUrl));
        OnPropertyChanged(nameof(HasActiveAccountAvatar));
        OnPropertyChanged(nameof(IsActiveAccountLoggedIn));
        RefreshPlatformStatuses();
    }

    private void OnAccountStateChanged(object? sender, StreamingAccountInfo e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            CurrentNeteaseAccount = _streamingService.CurrentNeteaseAccount;
            CurrentQQAccount = _streamingService.CurrentQQAccount;
            CurrentSpotifyAccount = _streamingService.CurrentSpotifyAccount;
        });
    }

    private void OnLanguageChanged(string _)
    {
        Dispatcher.UIThread.Post(() =>
        {
            RaiseAccountPropertiesChanged();
        });
    }
}
