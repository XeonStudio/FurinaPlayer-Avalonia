using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using FurinaPlayer.Audio;
using FurinaPlayer.Audio.Services;
using FurinaPlayer.Core.Models;
using FurinaPlayer.Core.Services;

namespace FurinaPlayer.Avalonia.ViewModels;

public sealed class ConverterQueueItem : ViewModelBase
{
    private int _progressPercent;
    private string _statusText = Loc.T("等待转换");
    private string _tagSummaryText = string.Empty;
    private string? _outputPath;
    private bool _isCompleted;
    private bool _isFailed;

    public string InputPath { get; }
    public string FileName => Path.GetFileName(InputPath);
    public string SourceExtension => Path.GetExtension(InputPath).TrimStart('.').ToUpperInvariant();

    public int ProgressPercent
    {
        get => _progressPercent;
        set => SetProperty(ref _progressPercent, Math.Clamp(value, 0, 100));
    }

    public string StatusText
    {
        get => _statusText;
        set => SetProperty(ref _statusText, value);
    }

    public string TagSummaryText
    {
        get => _tagSummaryText;
        set => SetProperty(ref _tagSummaryText, value);
    }

    public string? OutputPath
    {
        get => _outputPath;
        set
        {
            if (SetProperty(ref _outputPath, value))
            {
                OnPropertyChanged(nameof(HasOutputPath));
            }
        }
    }

    public bool HasOutputPath => !string.IsNullOrWhiteSpace(OutputPath);

    public bool IsCompleted
    {
        get => _isCompleted;
        set => SetProperty(ref _isCompleted, value);
    }

    public bool IsFailed
    {
        get => _isFailed;
        set => SetProperty(ref _isFailed, value);
    }

    public ConverterQueueItem(string inputPath)
    {
        InputPath = inputPath;
    }
}

public sealed class HearingFrequencyRecord : ViewModelBase
{
    private double? _leftThresholdDbfs;
    private double? _rightThresholdDbfs;
    private double? _leftThresholdDbHl;
    private double? _rightThresholdDbHl;
    private bool _isSelected;

    public double FrequencyHz { get; }

    public string FrequencyLabel => FrequencyHz >= 1000.0
        ? $"{FrequencyHz / 1000.0:0.#} kHz"
        : $"{FrequencyHz:0} Hz";

    public double? LeftThresholdDbfs
    {
        get => _leftThresholdDbfs;
        set
        {
            if (SetProperty(ref _leftThresholdDbfs, value))
            {
                OnPropertyChanged(nameof(LeftDisplay));
                OnPropertyChanged(nameof(StatusDisplay));
            }
        }
    }

    public double? RightThresholdDbfs
    {
        get => _rightThresholdDbfs;
        set
        {
            if (SetProperty(ref _rightThresholdDbfs, value))
            {
                OnPropertyChanged(nameof(RightDisplay));
                OnPropertyChanged(nameof(StatusDisplay));
            }
        }
    }

    public double? LeftThresholdDbHl
    {
        get => _leftThresholdDbHl;
        set
        {
            if (SetProperty(ref _leftThresholdDbHl, value))
            {
                OnPropertyChanged(nameof(LeftDisplay));
            }
        }
    }

    public double? RightThresholdDbHl
    {
        get => _rightThresholdDbHl;
        set
        {
            if (SetProperty(ref _rightThresholdDbHl, value))
            {
                OnPropertyChanged(nameof(RightDisplay));
            }
        }
    }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public string LeftDisplay => LeftThresholdDbfs.HasValue
        ? $"{LeftThresholdDbfs.Value:0.0} dB ({LeftThresholdDbHl ?? 0.0:0} dB HL)"
        : "未测定";

    public string RightDisplay => RightThresholdDbfs.HasValue
        ? $"{RightThresholdDbfs.Value:0.0} dB ({RightThresholdDbHl ?? 0.0:0} dB HL)"
        : "未测定";

    public string StatusDisplay
    {
        get
        {
            if (LeftThresholdDbfs.HasValue && RightThresholdDbfs.HasValue) return "双耳已记录";
            if (LeftThresholdDbfs.HasValue) return "仅左耳";
            if (RightThresholdDbfs.HasValue) return "仅右耳";
            return "待测试";
        }
    }

    public HearingFrequencyRecord(double frequencyHz)
    {
        FrequencyHz = frequencyHz;
    }

    public void Reset()
    {
        LeftThresholdDbfs = null;
        RightThresholdDbfs = null;
        LeftThresholdDbHl = null;
        RightThresholdDbHl = null;
    }
}

public sealed class ConverterFormatOption
{
    public ConvertTargetFormat Format { get; }
    public string DisplayName { get; }

    public ConverterFormatOption(ConvertTargetFormat format, string displayName)
    {
        Format = format;
        DisplayName = displayName;
    }

    public override string ToString() => DisplayName;
}

public sealed class WorkbenchTrackItem : ViewModelBase
{
    private bool _isSelected = true;
    private string _filePath;
    private string _title;
    private string _artist;
    private string _album;
    private int _trackNumber;
    private int _year;
    private string _genre;

    public WorkbenchTrackItem(
        string filePath,
        string title,
        string artist,
        string album,
        int trackNumber,
        int year,
        string genre,
        bool isFromLibrary = false)
    {
        _filePath = filePath;
        _title = title;
        _artist = artist;
        _album = album;
        _trackNumber = trackNumber;
        _year = year;
        _genre = genre;
        IsFromLibrary = isFromLibrary;
    }

    public bool IsFromLibrary { get; }

    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }

    public string FilePath
    {
        get => _filePath;
        set
        {
            if (SetProperty(ref _filePath, value))
            {
                OnPropertyChanged(nameof(FileName));
                OnPropertyChanged(nameof(ExtensionLabel));
            }
        }
    }

    public string FileName => Path.GetFileName(FilePath);
    public string ExtensionLabel => Path.GetExtension(FilePath).TrimStart('.').ToUpperInvariant();

    public string Title
    {
        get => _title;
        set
        {
            if (SetProperty(ref _title, value))
            {
                OnPropertyChanged(nameof(MetaSummaryText));
            }
        }
    }

    public string Artist
    {
        get => _artist;
        set
        {
            if (SetProperty(ref _artist, value))
            {
                OnPropertyChanged(nameof(MetaSummaryText));
            }
        }
    }

    public string Album
    {
        get => _album;
        set
        {
            if (SetProperty(ref _album, value))
            {
                OnPropertyChanged(nameof(MetaSummaryText));
            }
        }
    }

    public int TrackNumber
    {
        get => _trackNumber;
        set
        {
            if (SetProperty(ref _trackNumber, value))
            {
                OnPropertyChanged(nameof(TrackBadge));
            }
        }
    }

    public int Year
    {
        get => _year;
        set => SetProperty(ref _year, value);
    }

    public string Genre
    {
        get => _genre;
        set => SetProperty(ref _genre, value);
    }

    public string TrackBadge => TrackNumber > 0 ? $"#{TrackNumber:D2}" : "#--";
    public string MetaSummaryText =>
        $"{(string.IsNullOrWhiteSpace(Artist) ? "-" : Artist)} · {(string.IsNullOrWhiteSpace(Album) ? "-" : Album)} · {ExtensionLabel}";
}

public sealed class ConverterViewModel : ViewModelBase, IDisposable
{
    public const double MinSafeLevelDb = -60.0;
    public const double MaxSafeLevelDb = -40.0;
    public const float MaxSafeLinearAmplitude = 0.01f; // Strictly <= 1% (-40 dBFS)

    public static readonly double[] StandardAudiometryFrequenciesHz =
    {
        125.0, 250.0, 500.0, 1000.0, 2000.0, 4000.0, 8000.0, 12000.0, 16000.0
    };

    private readonly AudioEngine _engine;
    private readonly SettingsService? _settings;
    private readonly LibraryService? _library;
    private readonly FormatConverterService _converterService;
    private readonly HearingTestService _hearingTestService;
    private CancellationTokenSource? _convertCts;

    private int _activeModeIndex; // 0 = 格式转换, 1 = 工作台, 2 = 听力检测与黄金听感

    // Format converter state
    private ConverterFormatOption _selectedFormatOption;
    private string _customOutputDirectory = string.Empty;
    private bool _autoEnrichMetadata = true;
    private bool _enableOnlineEnrich = true;
    private bool _isConverting;
    private int _overallProgressPercent;
    private int _completedCount;
    private string _converterStatusText = Loc.T("已就绪");

    // Hearing test state
    private HearingFrequencyRecord _selectedFrequencyRecord;
    private HearingTestEar _selectedEar = HearingTestEar.Both;
    private double _testLevelDb = -52.0;
    private bool _isTonePlaying;
    private AudiogramResult? _lastAudiogramResult;
    private string _hearingScoreText = "--";
    private string _hearingGradeText = "待完成测试";
    private string _hearingAgeNoteText = "建议佩戴耳机并在安静环境下从 -60 dB 起缓慢微调至刚好听见纯音";
    private string _hearingSummaryText = "依次选择频点并记录左/右/双耳听阈后，将生成纯音听阈曲线评估与安全补偿建议。";
    private string _hearingStatusMessage = "安全限幅就绪 · 输出上限锁定 <= 1% (-40 dB)";
    private string _hearingEqPreviewText = string.Empty;

    // Workbench (批量标签清洗与文件整理) state
    private string _workbenchSearchText = string.Empty;
    private string _workbenchStatusText = Loc.T("点击“从音乐库载入”或添加本地音频文件开始批量处理");
    private string _wbTitleInput = string.Empty;
    private string _wbArtistInput = string.Empty;
    private string _wbAlbumInput = string.Empty;
    private string _wbTrackNumInput = string.Empty;
    private string _wbYearInput = string.Empty;
    private string _wbGenreInput = string.Empty;
    private string _wbFindText = string.Empty;
    private string _wbReplaceText = string.Empty;
    private int _wbPatternIndex;

    public ObservableCollection<ConverterQueueItem> QueueItems { get; } = new();
    public ObservableCollection<ConverterFormatOption> FormatOptions { get; } = new();
    public ObservableCollection<HearingFrequencyRecord> FrequencyRecords { get; } = new();
    public ObservableCollection<WorkbenchTrackItem> WorkbenchTracks { get; } = new();
    public ObservableCollection<WorkbenchTrackItem> FilteredWorkbenchTracks { get; } = new();

    public event Action? AudiogramUpdated;

    public int ActiveModeIndex
    {
        get => _activeModeIndex;
        set
        {
            int normalized = Math.Clamp(value, 0, 2);
            if (SetProperty(ref _activeModeIndex, normalized))
            {
                if (normalized != 2 && IsTonePlaying)
                {
                    StopTone();
                }
                OnPropertyChanged(nameof(IsConverterMode));
                OnPropertyChanged(nameof(IsWorkbenchMode));
                OnPropertyChanged(nameof(IsHearingTestMode));
            }
        }
    }

    public bool IsConverterMode => ActiveModeIndex == 0;
    public bool IsWorkbenchMode => ActiveModeIndex == 1;
    public bool IsHearingTestMode => ActiveModeIndex == 2;

    public ConverterFormatOption SelectedFormatOption
    {
        get => _selectedFormatOption;
        set => SetProperty(ref _selectedFormatOption, value);
    }

    public string CustomOutputDirectory
    {
        get => _customOutputDirectory;
        set
        {
            if (SetProperty(ref _customOutputDirectory, value ?? string.Empty))
            {
                OnPropertyChanged(nameof(OutputDirectoryDisplay));
                OnPropertyChanged(nameof(HasCustomOutputDirectory));
            }
        }
    }

    public bool HasCustomOutputDirectory => !string.IsNullOrWhiteSpace(CustomOutputDirectory);

    public string OutputDirectoryDisplay => HasCustomOutputDirectory
        ? CustomOutputDirectory
        : Loc.T("与源文件同目录（可在右侧自定义路径）");

    public bool AutoEnrichMetadata
    {
        get => _autoEnrichMetadata;
        set => SetProperty(ref _autoEnrichMetadata, value);
    }

    public bool EnableOnlineEnrich
    {
        get => _enableOnlineEnrich;
        set => SetProperty(ref _enableOnlineEnrich, value);
    }

    public bool IsConverting
    {
        get => _isConverting;
        private set
        {
            if (SetProperty(ref _isConverting, value))
            {
                OnPropertyChanged(nameof(CanStartConversion));
                OnPropertyChanged(nameof(CanModifyQueue));
            }
        }
    }

    public bool CanStartConversion => !IsConverting && QueueItems.Count > 0;
    public bool CanModifyQueue => !IsConverting;
    public bool HasQueueItems => QueueItems.Count > 0;

    public int OverallProgressPercent
    {
        get => _overallProgressPercent;
        private set => SetProperty(ref _overallProgressPercent, Math.Clamp(value, 0, 100));
    }

    public int CompletedCount
    {
        get => _completedCount;
        private set
        {
            if (SetProperty(ref _completedCount, value))
            {
                OnPropertyChanged(nameof(ProgressSummaryText));
            }
        }
    }

    public string ProgressSummaryText => Loc.F("已完成 {0} / {1} 首", CompletedCount, QueueItems.Count);

    public string ConverterStatusText
    {
        get => _converterStatusText;
        private set => SetProperty(ref _converterStatusText, value);
    }

    public HearingFrequencyRecord SelectedFrequencyRecord
    {
        get => _selectedFrequencyRecord;
        set
        {
            if (value == null) return;
            if (_selectedFrequencyRecord != null)
            {
                _selectedFrequencyRecord.IsSelected = false;
            }
            if (SetProperty(ref _selectedFrequencyRecord, value))
            {
                value.IsSelected = true;
                OnPropertyChanged(nameof(SelectedFrequencyHz));
                OnPropertyChanged(nameof(SelectedFrequencyLabel));
                if (IsTonePlaying)
                {
                    UpdateLiveTone();
                }
            }
        }
    }

    public double SelectedFrequencyHz => SelectedFrequencyRecord.FrequencyHz;
    public string SelectedFrequencyLabel => SelectedFrequencyRecord.FrequencyLabel;

    public HearingTestEar SelectedEar
    {
        get => _selectedEar;
        set
        {
            if (SetProperty(ref _selectedEar, value))
            {
                OnPropertyChanged(nameof(IsLeftEarSelected));
                OnPropertyChanged(nameof(IsRightEarSelected));
                OnPropertyChanged(nameof(IsBothEarsSelected));
                OnPropertyChanged(nameof(SelectedEarLabel));
                if (IsTonePlaying)
                {
                    UpdateLiveTone();
                }
            }
        }
    }

    public bool IsLeftEarSelected => SelectedEar == HearingTestEar.Left;
    public bool IsRightEarSelected => SelectedEar == HearingTestEar.Right;
    public bool IsBothEarsSelected => SelectedEar == HearingTestEar.Both;

    public string SelectedEarLabel => SelectedEar switch
    {
        HearingTestEar.Left => "左耳 (L)",
        HearingTestEar.Right => "右耳 (R)",
        _ => "双耳立体声 (L+R)"
    };

    public double TestLevelDb
    {
        get => _testLevelDb;
        set
        {
            double clamped = Math.Clamp(Math.Round(value, 1), MinSafeLevelDb, MaxSafeLevelDb);
            if (SetProperty(ref _testLevelDb, clamped))
            {
                OnPropertyChanged(nameof(SafeLinearAmplitude));
                OnPropertyChanged(nameof(TestLevelDisplay));
                OnPropertyChanged(nameof(TestLevelPercentDisplay));
                if (IsTonePlaying)
                {
                    UpdateLiveTone();
                }
            }
        }
    }

    /// <summary>
    /// Internal test tone linear amplitude, strictly clamped to <= 0.01f (1% / -40 dBFS).
    /// Windows system master volume is never read or modified.
    /// </summary>
    public float SafeLinearAmplitude =>
        Math.Clamp((float)Math.Pow(10.0, Math.Clamp(TestLevelDb, MinSafeLevelDb, MaxSafeLevelDb) / 20.0), 0.0f, MaxSafeLinearAmplitude);

    public string TestLevelDisplay => $"{TestLevelDb:0.0} dB";
    public string TestLevelPercentDisplay => $"{SafeLinearAmplitude * 100f:0.00}% (上限 1.00%)";

    public bool IsTonePlaying
    {
        get => _isTonePlaying;
        private set
        {
            if (SetProperty(ref _isTonePlaying, value))
            {
                OnPropertyChanged(nameof(ToneButtonText));
            }
        }
    }

    public string ToneButtonText => IsTonePlaying ? "停止纯音" : "播放纯音";

    public string HearingScoreText
    {
        get => _hearingScoreText;
        private set => SetProperty(ref _hearingScoreText, value);
    }

    public string HearingGradeText
    {
        get => _hearingGradeText;
        private set => SetProperty(ref _hearingGradeText, value);
    }

    public string HearingAgeNoteText
    {
        get => _hearingAgeNoteText;
        private set => SetProperty(ref _hearingAgeNoteText, value);
    }

    public string HearingSummaryText
    {
        get => _hearingSummaryText;
        private set => SetProperty(ref _hearingSummaryText, value);
    }

    public string HearingStatusMessage
    {
        get => _hearingStatusMessage;
        private set => SetProperty(ref _hearingStatusMessage, value);
    }

    public string HearingEqPreviewText
    {
        get => _hearingEqPreviewText;
        private set => SetProperty(ref _hearingEqPreviewText, value);
    }

    public string WorkbenchSearchText
    {
        get => _workbenchSearchText;
        set
        {
            if (SetProperty(ref _workbenchSearchText, value ?? string.Empty))
            {
                RebuildFilteredWorkbenchTracks();
            }
        }
    }

    public string WorkbenchStatusText
    {
        get => _workbenchStatusText;
        private set => SetProperty(ref _workbenchStatusText, value);
    }

    public string WorkbenchStatsText =>
        Loc.F("共 {0} 首曲目（当前显示 {1} 首，已选中 {2} 首）",
            WorkbenchTracks.Count,
            FilteredWorkbenchTracks.Count,
            WorkbenchTracks.Count(t => t.IsSelected));

    public string WbTitleInput
    {
        get => _wbTitleInput;
        set => SetProperty(ref _wbTitleInput, value ?? string.Empty);
    }

    public string WbArtistInput
    {
        get => _wbArtistInput;
        set => SetProperty(ref _wbArtistInput, value ?? string.Empty);
    }

    public string WbAlbumInput
    {
        get => _wbAlbumInput;
        set => SetProperty(ref _wbAlbumInput, value ?? string.Empty);
    }

    public string WbTrackNumInput
    {
        get => _wbTrackNumInput;
        set => SetProperty(ref _wbTrackNumInput, value ?? string.Empty);
    }

    public string WbYearInput
    {
        get => _wbYearInput;
        set => SetProperty(ref _wbYearInput, value ?? string.Empty);
    }

    public string WbGenreInput
    {
        get => _wbGenreInput;
        set => SetProperty(ref _wbGenreInput, value ?? string.Empty);
    }

    public string WbFindText
    {
        get => _wbFindText;
        set => SetProperty(ref _wbFindText, value ?? string.Empty);
    }

    public string WbReplaceText
    {
        get => _wbReplaceText;
        set => SetProperty(ref _wbReplaceText, value ?? string.Empty);
    }

    public int WbPatternIndex
    {
        get => _wbPatternIndex;
        set => SetProperty(ref _wbPatternIndex, Math.Clamp(value, 0, 2));
    }

    public bool CanApplyEqCompensation => _lastAudiogramResult != null && _settings != null;

    public ConverterViewModel(AudioEngine engine, SettingsService? settings, LibraryService? library = null)
    {
        _engine = engine ?? throw new ArgumentNullException(nameof(engine));
        _settings = settings;
        _library = library;
        var streamingService = new StreamingService(_settings);
        _converterService = new FormatConverterService(streamingService, new LyricService());
        _hearingTestService = new HearingTestService();

        FormatOptions.Add(new ConverterFormatOption(ConvertTargetFormat.AutoMp3OrFlac, Loc.T("自动匹配 (.mp3 / .flac)")));
        FormatOptions.Add(new ConverterFormatOption(ConvertTargetFormat.Mp3, Loc.T("MP3 (320 kbps)")));
        FormatOptions.Add(new ConverterFormatOption(ConvertTargetFormat.Flac, Loc.T("FLAC (无损)")));
        _selectedFormatOption = FormatOptions[0];

        foreach (double freq in StandardAudiometryFrequenciesHz)
        {
            FrequencyRecords.Add(new HearingFrequencyRecord(freq));
        }

        // Default to 1000 Hz clinical reference frequency
        _selectedFrequencyRecord = FrequencyRecords[3];
        _selectedFrequencyRecord.IsSelected = true;

        Loc.LanguageChanged += OnLanguageChanged;
    }

    public void SelectMode(int index)
    {
        ActiveModeIndex = index;
    }

    public int AddFiles(IEnumerable<string> paths)
    {
        if (IsConverting || paths == null) return 0;

        int added = 0;
        var existing = new HashSet<string>(QueueItems.Select(x => x.InputPath), StringComparer.OrdinalIgnoreCase);

        foreach (string rawPath in paths)
        {
            if (string.IsNullOrWhiteSpace(rawPath) || !File.Exists(rawPath)) continue;
            if (!AudioDecoders.IsSupportedExtension(rawPath)) continue;
            if (existing.Add(rawPath))
            {
                QueueItems.Add(new ConverterQueueItem(rawPath));
                added++;
            }
        }

        NotifyQueueChanged();
        ConverterStatusText = added > 0
            ? $"已添加 {added} 个加密音频文件，共 {QueueItems.Count} 项待处理"
            : "未检测到新增支持的私有音频文件 (.ncm / .mgg / .mflac / .kgm / .vpr / .kwm)";
        return added;
    }

    public int AddFolder(string folderPath)
    {
        if (IsConverting || string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath))
        {
            return 0;
        }

        try
        {
            IEnumerable<string> files = Directory.EnumerateFiles(folderPath, "*.*", SearchOption.AllDirectories)
                .Where(AudioDecoders.IsSupportedExtension);
            return AddFiles(files);
        }
        catch (Exception ex)
        {
            ConverterStatusText = $"扫描目录失败: {ex.Message}";
            return 0;
        }
    }

    public void RemoveItem(ConverterQueueItem? item)
    {
        if (IsConverting || item == null) return;
        QueueItems.Remove(item);
        NotifyQueueChanged();
    }

    public void ClearQueue()
    {
        if (IsConverting) return;
        QueueItems.Clear();
        CompletedCount = 0;
        OverallProgressPercent = 0;
        NotifyQueueChanged();
        ConverterStatusText = Loc.T("已就绪");
    }

    public void ResetOutputDirectory()
    {
        CustomOutputDirectory = string.Empty;
    }

    public void OpenOutputDirectory()
    {
        string? targetDir = HasCustomOutputDirectory
            ? CustomOutputDirectory
            : QueueItems.Select(x => Path.GetDirectoryName(x.OutputPath ?? x.InputPath)).FirstOrDefault(d => !string.IsNullOrWhiteSpace(d));

        if (!string.IsNullOrWhiteSpace(targetDir) && Directory.Exists(targetDir))
        {
            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = targetDir,
                    UseShellExecute = true
                });
            }
            catch (Exception ex)
            {
                ConverterStatusText = $"无法打开输出目录: {ex.Message}";
            }
        }
    }

    public async Task StartConversionAsync()
    {
        if (IsConverting || QueueItems.Count == 0) return;

        _convertCts?.Cancel();
        _convertCts?.Dispose();
        _convertCts = new CancellationTokenSource();
        CancellationToken ct = _convertCts.Token;

        IsConverting = true;
        CompletedCount = 0;
        OverallProgressPercent = 0;
        ConverterStatusText = "正在执行批量解密转码与标签补全...";

        int total = QueueItems.Count;
        int succeeded = 0;

        try
        {
            for (int i = 0; i < total; i++)
            {
                ct.ThrowIfCancellationRequested();

                ConverterQueueItem item = QueueItems[i];
                item.IsCompleted = false;
                item.IsFailed = false;
                item.ProgressPercent = 0;
                item.StatusText = Loc.T("正在解密私有音频容器...");

                int indexSnapshot = i;
                var progress = new Progress<ConvertProgressInfo>(info =>
                {
                    item.ProgressPercent = info.Percent;
                    item.StatusText = info.Stage;
                    OverallProgressPercent = (int)Math.Clamp(((indexSnapshot + info.Percent / 100.0) / total) * 100.0, 0, 100);
                });

                var request = new ConvertRequest
                {
                    InputPath = item.InputPath,
                    OutputDirectory = HasCustomOutputDirectory ? CustomOutputDirectory : null,
                    TargetFormat = SelectedFormatOption.Format,
                    AutoEnrichMetadata = AutoEnrichMetadata,
                    EnableOnlineEnrich = EnableOnlineEnrich
                };

                ConvertResult result = await _converterService.ConvertFileAsync(request, progress, ct);
                if (result.Success)
                {
                    item.ProgressPercent = 100;
                    item.IsCompleted = true;
                    item.OutputPath = result.OutputPath;
                    item.StatusText = Loc.T("转换完成");
                    item.TagSummaryText = BuildTagSummary(result);
                    succeeded++;
                }
                else
                {
                    item.IsFailed = true;
                    item.StatusText = result.ErrorMessage ?? "转换失败";
                }

                CompletedCount = i + 1;
                OverallProgressPercent = (int)Math.Clamp(((i + 1) * 100.0) / total, 0, 100);
            }

            ConverterStatusText = $"批量处理结束：成功 {succeeded} / {total} 首";
        }
        catch (OperationCanceledException)
        {
            ConverterStatusText = Loc.T("任务已取消");
        }
        finally
        {
            IsConverting = false;
        }
    }

    public void CancelConversion()
    {
        if (!IsConverting) return;
        _convertCts?.Cancel();
        ConverterStatusText = "正在取消剩余转换任务...";
    }

    public void SelectEar(HearingTestEar ear)
    {
        SelectedEar = ear;
    }

    public void SelectFrequency(HearingFrequencyRecord? record)
    {
        if (record != null)
        {
            SelectedFrequencyRecord = record;
        }
    }

    public void StartTone()
    {
        double safeDbfs = Math.Clamp(TestLevelDb, MinSafeLevelDb, MaxSafeLevelDb);
        double safeDbHl = MapSafeDbfsToHearingTestDbHl(safeDbfs);
        _hearingTestService.StartTone(SelectedFrequencyHz, safeDbHl, SelectedEar);
        IsTonePlaying = true;
        HearingStatusMessage = $"正在播放 {SelectedFrequencyLabel} · {SelectedEarLabel} · {safeDbfs:0.0} dB ({SafeLinearAmplitude * 100f:0.00}% 安全输出)";
    }

    public void StopTone()
    {
        _hearingTestService.StopTone();
        IsTonePlaying = false;
        HearingStatusMessage = "纯音已停止 · 安全限幅待命 (<= 1% / -40 dB)";
    }

    public void ToggleTone()
    {
        if (IsTonePlaying) StopTone();
        else StartTone();
    }

    public void RecordThreshold()
    {
        double safeDbfs = Math.Clamp(TestLevelDb, MinSafeLevelDb, MaxSafeLevelDb);
        double clinicalDbHl = MapDbfsToClinicalThresholdDbHl(safeDbfs);

        HearingFrequencyRecord current = SelectedFrequencyRecord;
        if (SelectedEar == HearingTestEar.Left)
        {
            current.LeftThresholdDbfs = safeDbfs;
            current.LeftThresholdDbHl = clinicalDbHl;
        }
        else if (SelectedEar == HearingTestEar.Right)
        {
            current.RightThresholdDbfs = safeDbfs;
            current.RightThresholdDbHl = clinicalDbHl;
        }
        else
        {
            current.LeftThresholdDbfs = safeDbfs;
            current.RightThresholdDbfs = safeDbfs;
            current.LeftThresholdDbHl = clinicalDbHl;
            current.RightThresholdDbHl = clinicalDbHl;
        }

        AnalyzeAudiogram();

        int idx = FrequencyRecords.IndexOf(current);
        if (idx >= 0 && idx + 1 < FrequencyRecords.Count)
        {
            SelectedFrequencyRecord = FrequencyRecords[idx + 1];
        }

        HearingStatusMessage = $"已记录 {current.FrequencyLabel} ({SelectedEarLabel}): {safeDbfs:0.0} dB";
    }

    public void AnalyzeAudiogram()
    {
        double[] freqs = HearingTestService.TestFrequenciesHz; // 250..16000 (8 bands)
        double[] left = new double[freqs.Length];
        double[] right = new double[freqs.Length];

        for (int i = 0; i < freqs.Length; i++)
        {
            HearingFrequencyRecord? rec = FrequencyRecords.FirstOrDefault(r => Math.Abs(r.FrequencyHz - freqs[i]) < 0.5);
            left[i] = rec?.LeftThresholdDbHl ?? 15.0;
            right[i] = rec?.RightThresholdDbHl ?? 15.0;
        }

        AudiogramResult result = HearingTestService.AnalyzeAudiogram(left, right);
        _lastAudiogramResult = result;

        HearingScoreText = $"{result.GoldenEarScore} 分";
        HearingGradeText = $"{result.GradeLabel} · 左耳 PTA {result.LeftPtaDb:0.0} / 右耳 PTA {result.RightPtaDb:0.0} dB HL";
        HearingSummaryText = result.SummaryText;
        HearingAgeNoteText = BuildHearingAgeHealthNote(result);

        var gainsText = string.Join("  ", result.RecommendedEqGains10.Select((g, idx) =>
            $"{(HearingTestService.EqBandFrequenciesHz[idx] >= 1000 ? $"{HearingTestService.EqBandFrequenciesHz[idx] / 1000:0.#}k" : $"{HearingTestService.EqBandFrequenciesHz[idx]:0}")}:{(g >= 0 ? "+" : "")}{g:0.#}dB"));
        HearingEqPreviewText = $"建议 EQ 补偿 (Preamp {result.RecommendedPreampDb:0.#} dB): {gainsText}";

        OnPropertyChanged(nameof(CanApplyEqCompensation));
        AudiogramUpdated?.Invoke();
    }

    public void StepTestLevel(double deltaDb)
    {
        TestLevelDb = Math.Clamp(TestLevelDb + deltaDb, MinSafeLevelDb, MaxSafeLevelDb);
        HearingStatusMessage = $"已微调测试音强度至 {TestLevelDb:0.0} dB ({SafeLinearAmplitude * 100f:0.00}%)";
    }

    public void ApplyEqCompensation()
    {
        if (_lastAudiogramResult == null || _settings == null) return;
        HearingTestService.ApplyCompensationToEngine(_engine, _settings, _lastAudiogramResult);
        HearingStatusMessage = $"已应用 10 段安全听力补偿 EQ（Preamp {_lastAudiogramResult.RecommendedPreampDb:0.0} dB）";
    }

    public void ResetAudiogram()
    {
        StopTone();
        foreach (HearingFrequencyRecord rec in FrequencyRecords)
        {
            rec.Reset();
        }
        _lastAudiogramResult = null;
        HearingScoreText = "--";
        HearingGradeText = "待完成测试";
        HearingAgeNoteText = "建议佩戴耳机并在安静环境下从 -60 dB 起缓慢微调至刚好听见纯音";
        HearingSummaryText = "依次选择频点并记录左/右/双耳听阈后，将生成纯音听阈曲线评估与安全补偿建议。";
        HearingStatusMessage = "已重置听力测试记录 · 输出上限锁定 <= 1% (-40 dB)";
        HearingEqPreviewText = string.Empty;
        OnPropertyChanged(nameof(CanApplyEqCompensation));
        AudiogramUpdated?.Invoke();
    }

    // =========================================================================
    // Toolbox Workbench: 批量标签清洗与文件整理
    // =========================================================================

    public async Task LoadLibraryTracksToWorkbenchAsync()
    {
        try
        {
            var tracks = _library != null
                ? await _library.GetAllTracksAsync()
                : new List<Track>();

            if (tracks.Count == 0 && _library == null)
            {
                string dbPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "FurinaPlayer", "library.db");
                if (File.Exists(dbPath))
                {
                    using var lib = new LibraryService(dbPath);
                    tracks = await lib.GetAllTracksAsync();
                }
            }

            if (tracks.Count == 0)
            {
                WorkbenchStatusText = Loc.T("音乐库暂无曲目，请点击“添加音频文件”。");
                return;
            }

            var existing = new HashSet<string>(WorkbenchTracks.Select(t => t.FilePath), StringComparer.OrdinalIgnoreCase);
            int added = 0;
            foreach (var t in tracks)
            {
                if (string.IsNullOrWhiteSpace(t.FilePath) || existing.Contains(t.FilePath)) continue;
                existing.Add(t.FilePath);
                WorkbenchTracks.Add(new WorkbenchTrackItem(
                    t.FilePath,
                    t.Title ?? Path.GetFileNameWithoutExtension(t.FilePath),
                    t.Artist ?? string.Empty,
                    t.Album ?? string.Empty,
                    t.TrackNumber,
                    t.Year,
                    t.Genre ?? string.Empty,
                    isFromLibrary: true));
                added++;
            }

            RebuildFilteredWorkbenchTracks();
            WorkbenchStatusText = Loc.F("已从音乐库载入 {0} 首曲目。", added);
        }
        catch (Exception ex)
        {
            WorkbenchStatusText = $"载入失败: {ex.Message}";
        }
    }

    public int AddWorkbenchFiles(IEnumerable<string> paths)
    {
        var allowed = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            ".flac", ".mp3", ".wav", ".m4a", ".ogg", ".opus", ".aac"
        };
        var existing = new HashSet<string>(WorkbenchTracks.Select(t => t.FilePath), StringComparer.OrdinalIgnoreCase);
        int added = 0;

        foreach (string raw in paths)
        {
            if (string.IsNullOrWhiteSpace(raw) || !File.Exists(raw)) continue;
            string ext = Path.GetExtension(raw);
            if (!allowed.Contains(ext) || existing.Contains(raw)) continue;

            existing.Add(raw);
            var tags = MetadataService.ReadBasicTags(raw);
            WorkbenchTracks.Add(new WorkbenchTrackItem(
                raw, tags.Title, tags.Artist, tags.Album, tags.TrackNumber, tags.Year, tags.Genre));
            added++;
        }

        RebuildFilteredWorkbenchTracks();
        WorkbenchStatusText = added > 0
            ? Loc.F("已添加 {0} 个本地文件到工作台。", added)
            : Loc.T("未检测到新增支持的本地音频文件。");
        return added;
    }

    public void RebuildFilteredWorkbenchTracks()
    {
        string q = WorkbenchSearchText.Trim();
        FilteredWorkbenchTracks.Clear();
        foreach (var item in WorkbenchTracks)
        {
            if (string.IsNullOrEmpty(q)
                || item.Title.Contains(q, StringComparison.OrdinalIgnoreCase)
                || item.Artist.Contains(q, StringComparison.OrdinalIgnoreCase)
                || item.Album.Contains(q, StringComparison.OrdinalIgnoreCase)
                || item.FileName.Contains(q, StringComparison.OrdinalIgnoreCase))
            {
                FilteredWorkbenchTracks.Add(item);
            }
        }
        UpdateWorkbenchStats();
    }

    public void SelectAllWorkbench(bool selected)
    {
        foreach (var item in FilteredWorkbenchTracks)
        {
            item.IsSelected = selected;
        }
        UpdateWorkbenchStats();
    }

    public void UpdateWorkbenchStats() => OnPropertyChanged(nameof(WorkbenchStatsText));

    public void RunWorkbenchConsistencyCheck()
    {
        var items = WorkbenchTracks;
        if (items.Count == 0)
        {
            WorkbenchStatusText = Loc.T("工作台暂无曲目，请先载入音乐库或添加音频文件。");
            return;
        }

        int missingTitle = items.Count(t => string.IsNullOrWhiteSpace(t.Title));
        int missingArtist = items.Count(t => string.IsNullOrWhiteSpace(t.Artist) || string.Equals(t.Artist.Trim(), "Unknown Artist", StringComparison.OrdinalIgnoreCase));
        int missingAlbum = items.Count(t => string.IsNullOrWhiteSpace(t.Album) || string.Equals(t.Album.Trim(), "Unknown Album", StringComparison.OrdinalIgnoreCase));
        int untrimmed = items.Count(t => t.Title != t.Title.Trim() || t.Artist != t.Artist.Trim() || t.Album != t.Album.Trim());

        WorkbenchStatusText = $"一致性检查 ({items.Count} 首): 缺标题 {missingTitle} · 缺歌手 {missingArtist} · 缺专辑 {missingAlbum} · 首尾多余空格 {untrimmed}";
    }

    public async Task ApplyBatchTagsAsync()
    {
        var selected = WorkbenchTracks.Where(t => t.IsSelected).ToList();
        if (selected.Count == 0)
        {
            WorkbenchStatusText = Loc.T("请先勾选需要修改标签的曲目。");
            return;
        }

        string? title = string.IsNullOrWhiteSpace(WbTitleInput) ? null : WbTitleInput.Trim();
        string? artist = string.IsNullOrWhiteSpace(WbArtistInput) ? null : WbArtistInput.Trim();
        string? album = string.IsNullOrWhiteSpace(WbAlbumInput) ? null : WbAlbumInput.Trim();
        int? trackNum = int.TryParse(WbTrackNumInput.Trim(), out int tn) && tn >= 0 ? tn : null;
        int? year = int.TryParse(WbYearInput.Trim(), out int yr) && yr >= 0 ? yr : null;
        string? genre = string.IsNullOrWhiteSpace(WbGenreInput) ? null : WbGenreInput.Trim();

        int ok = 0;
        await Task.Run(() =>
        {
            foreach (var item in selected)
            {
                if (!File.Exists(item.FilePath)) continue;
                if (MetadataService.WriteBasicTags(item.FilePath, title, artist, album, trackNum, year, genre))
                {
                    if (title != null) item.Title = title;
                    if (artist != null) item.Artist = artist;
                    if (album != null) item.Album = album;
                    if (trackNum.HasValue) item.TrackNumber = trackNum.Value;
                    if (year.HasValue) item.Year = year.Value;
                    if (genre != null) item.Genre = genre;
                    ok++;
                }
            }
        });

        WorkbenchStatusText = Loc.F("已保存 {0}/{1} 首曲目的标签写入音频文件。", ok, selected.Count);
    }

    public async Task RunActionGroupAsync(string action)
    {
        var selected = WorkbenchTracks.Where(t => t.IsSelected).ToList();
        if (selected.Count == 0)
        {
            WorkbenchStatusText = Loc.T("请先勾选需要清洗的曲目。");
            return;
        }

        static string Transform(string input, string op)
        {
            if (string.IsNullOrEmpty(input)) return input;
            return op switch
            {
                "trim" => Regex.Replace(input.Trim(), @"\s{2,}", " "),
                "upper" => input.ToUpperInvariant(),
                "lower" => input.ToLowerInvariant(),
                "title" => CultureInfo.CurrentCulture.TextInfo.ToTitleCase(input.ToLower()),
                _ => input
            };
        }

        int ok = 0;
        await Task.Run(() =>
        {
            foreach (var item in selected)
            {
                if (!File.Exists(item.FilePath)) continue;
                string nt = Transform(item.Title, action);
                string na = Transform(item.Artist, action);
                string nal = Transform(item.Album, action);
                if (MetadataService.WriteBasicTags(item.FilePath, nt, na, nal, null, null, null))
                {
                    item.Title = nt;
                    item.Artist = na;
                    item.Album = nal;
                    ok++;
                }
            }
        });

        WorkbenchStatusText = Loc.F("动作组执行完成：已更新 {0}/{1} 首曲目。", ok, selected.Count);
    }

    public async Task RunTextReplaceAsync()
    {
        var selected = WorkbenchTracks.Where(t => t.IsSelected).ToList();
        if (selected.Count == 0 || string.IsNullOrEmpty(WbFindText))
        {
            WorkbenchStatusText = Loc.T("请先勾选曲目并填写“查找文本”。");
            return;
        }

        string find = WbFindText;
        string replace = WbReplaceText ?? string.Empty;
        int ok = 0;
        await Task.Run(() =>
        {
            foreach (var item in selected)
            {
                if (!File.Exists(item.FilePath)) continue;
                string nt = item.Title.Replace(find, replace, StringComparison.OrdinalIgnoreCase);
                string na = item.Artist.Replace(find, replace, StringComparison.OrdinalIgnoreCase);
                string nal = item.Album.Replace(find, replace, StringComparison.OrdinalIgnoreCase);
                if (MetadataService.WriteBasicTags(item.FilePath, nt, na, nal, null, null, null))
                {
                    item.Title = nt;
                    item.Artist = na;
                    item.Album = nal;
                    ok++;
                }
            }
        });

        WorkbenchStatusText = Loc.F("文本替换完成：已更新 {0}/{1} 首曲目。", ok, selected.Count);
    }

    public async Task ExtractTagsFromFileNameAsync()
    {
        var selected = WorkbenchTracks.Where(t => t.IsSelected).ToList();
        if (selected.Count == 0)
        {
            WorkbenchStatusText = Loc.T("请先勾选曲目。");
            return;
        }

        int patIdx = WbPatternIndex;
        int ok = 0;
        await Task.Run(() =>
        {
            foreach (var item in selected)
            {
                if (!File.Exists(item.FilePath)) continue;
                string baseName = Path.GetFileNameWithoutExtension(item.FilePath);
                string[] parts = baseName.Split(" - ", StringSplitOptions.TrimEntries);

                string? nt = null, na = null, nal = null;
                int? tn = null;
                if (patIdx == 0 && parts.Length >= 2)
                {
                    na = parts[0];
                    nt = string.Join(" - ", parts.Skip(1));
                }
                else if (patIdx == 1 && parts.Length >= 2)
                {
                    if (int.TryParse(parts[0], out int parsedTrack)) tn = parsedTrack;
                    nt = string.Join(" - ", parts.Skip(1));
                }
                else if (patIdx == 2 && parts.Length >= 3)
                {
                    na = parts[0];
                    nal = parts[1];
                    nt = string.Join(" - ", parts.Skip(2));
                }

                if (nt != null && MetadataService.WriteBasicTags(item.FilePath, nt, na, nal, tn, null, null))
                {
                    item.Title = nt;
                    if (na != null) item.Artist = na;
                    if (nal != null) item.Album = nal;
                    if (tn.HasValue) item.TrackNumber = tn.Value;
                    ok++;
                }
            }
        });

        WorkbenchStatusText = Loc.F("已从文件名提取并写入 {0}/{1} 首曲目标签。", ok, selected.Count);
    }

    public async Task RenameFilesFromTagsAsync()
    {
        var selected = WorkbenchTracks.Where(t => t.IsSelected).ToList();
        if (selected.Count == 0)
        {
            WorkbenchStatusText = Loc.T("请先勾选曲目。");
            return;
        }

        static string Sanitize(string raw)
        {
            var invalid = Path.GetInvalidFileNameChars();
            return string.Concat(raw.Select(c => invalid.Contains(c) ? '_' : c)).Trim();
        }

        int patIdx = WbPatternIndex;
        int ok = 0;
        await Task.Run(() =>
        {
            foreach (var item in selected)
            {
                if (!File.Exists(item.FilePath)) continue;
                string dir = Path.GetDirectoryName(item.FilePath) ?? string.Empty;
                string ext = Path.GetExtension(item.FilePath);
                string stem = patIdx switch
                {
                    1 => $"{(item.TrackNumber > 0 ? item.TrackNumber.ToString("D2") : "00")} - {Sanitize(item.Title)}",
                    2 => $"{Sanitize(string.IsNullOrWhiteSpace(item.Artist) ? "Unknown Artist" : item.Artist)} - {Sanitize(string.IsNullOrWhiteSpace(item.Album) ? "Unknown Album" : item.Album)} - {Sanitize(item.Title)}",
                    _ => $"{Sanitize(string.IsNullOrWhiteSpace(item.Artist) ? "Unknown Artist" : item.Artist)} - {Sanitize(item.Title)}"
                };
                if (string.IsNullOrWhiteSpace(stem)) continue;

                string dest = Path.Combine(dir, stem + ext);
                if (string.Equals(dest, item.FilePath, StringComparison.OrdinalIgnoreCase) || File.Exists(dest)) continue;
                try
                {
                    File.Move(item.FilePath, dest);
                    item.FilePath = dest;
                    ok++;
                }
                catch
                {
                }
            }
        });

        WorkbenchStatusText = Loc.F("已按标签重命名 {0}/{1} 个文件。", ok, selected.Count);
    }

    public void Dispose()
    {
        _convertCts?.Cancel();
        _convertCts?.Dispose();
        _hearingTestService.Dispose();
        Loc.LanguageChanged -= OnLanguageChanged;
    }

    private void UpdateLiveTone()
    {
        double safeDbfs = Math.Clamp(TestLevelDb, MinSafeLevelDb, MaxSafeLevelDb);
        double safeDbHl = MapSafeDbfsToHearingTestDbHl(safeDbfs);
        _hearingTestService.UpdateTone(SelectedFrequencyHz, safeDbHl, SelectedEar);
        HearingStatusMessage = $"正在播放 {SelectedFrequencyLabel} · {SelectedEarLabel} · {safeDbfs:0.0} dB ({SafeLinearAmplitude * 100f:0.00}% 安全输出)";
    }

    /// <summary>
    /// Converts clamped safe digital output (-60..-40 dBFS) to the HearingTestService dB HL input parameter
    /// such that DbHlToSafeAmplitude(result) is always <= 0.01f (-40 dBFS / 1% cap).
    /// </summary>
    private static double MapSafeDbfsToHearingTestDbHl(double safeDbfs)
    {
        double clampedDbfs = Math.Clamp(safeDbfs, MinSafeLevelDb, MaxSafeLevelDb);
        return Math.Clamp((clampedDbfs + 72.0) * 85.0 / 62.0, 0.0, 43.87);
    }

    private static double MapDbfsToClinicalThresholdDbHl(double safeDbfs)
    {
        double clampedDbfs = Math.Clamp(safeDbfs, MinSafeLevelDb, MaxSafeLevelDb);
        return Math.Round((clampedDbfs - MinSafeLevelDb) * 2.0, 1); // -60 dB -> 0 dB HL, -40 dB -> 40 dB HL
    }

    private static string BuildHearingAgeHealthNote(AudiogramResult result)
    {
        double avgPta = (result.LeftPtaDb + result.RightPtaDb) / 2.0;
        int n = result.FrequenciesHz.Length;
        double avg12k = n >= 7 ? (result.LeftThresholdsDbHl[6] + result.RightThresholdsDbHl[6]) / 2.0 : 15.0;
        double avg16k = n >= 8 ? (result.LeftThresholdsDbHl[7] + result.RightThresholdsDbHl[7]) / 2.0 : 15.0;

        if (avgPta <= 15.0 && avg16k <= 18.0)
        {
            return "听觉年龄参考: < 25 岁敏锐水平 · 16 kHz 超高频延伸完整，请继续保持低音量护耳习惯。";
        }
        if (avgPta <= 22.0 && avg12k <= 24.0)
        {
            return "听觉年龄参考: 25–35 岁良好水平 · 语音频段与泛音解析均衡，注意单次连续听音不超过 60 分钟。";
        }
        if (avgPta <= 28.0)
        {
            return "听觉年龄参考: 35–50 岁常见滚降特征 · 超高频略衰减属自然生理现象，建议适度降低环境噪音下音量。";
        }
        return "听力健康提示: 检测到部分频段阈值偏高，已限制补偿幅度 <= +6 dB；如有持续耳鸣或听不清建议前往耳鼻喉科做专业电测听。";
    }

    private static string BuildTagSummary(ConvertResult result)
    {
        string meta = result.MetadataCompleted ? Loc.T("元数据(已补齐)") : (result.HasMetadata ? Loc.T("元数据 ✓") : Loc.T("元数据缺失"));
        string lrc = result.LyricsCompleted ? Loc.T("歌词(已补齐)") : (result.HasLyrics ? Loc.T("内嵌歌词 ✓") : Loc.T("无内嵌歌词"));
        string cover = result.CoverCompleted ? Loc.T("封面(已补齐)") : (result.HasCover ? Loc.T("封面 ✓") : Loc.T("无封面"));
        return $"{meta} · {lrc} · {cover}";
    }

    private void NotifyQueueChanged()
    {
        OnPropertyChanged(nameof(HasQueueItems));
        OnPropertyChanged(nameof(CanStartConversion));
        OnPropertyChanged(nameof(ProgressSummaryText));
    }

    private void OnLanguageChanged(string _)
    {
        void Refresh()
        {
            OnPropertyChanged(nameof(OutputDirectoryDisplay));
            OnPropertyChanged(nameof(ProgressSummaryText));
        }

        if (Dispatcher.UIThread.CheckAccess()) Refresh();
        else Dispatcher.UIThread.Post(Refresh);
    }
}
