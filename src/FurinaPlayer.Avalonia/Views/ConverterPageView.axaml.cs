using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using FurinaPlayer.Audio.Services;
using FurinaPlayer.Avalonia.Services;
using FurinaPlayer.Avalonia.ViewModels;

namespace FurinaPlayer.Avalonia.Views;

public partial class ConverterPageView : UserControl
{
    private ConverterViewModel? _boundVm;

    public ConverterPageView()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Loaded += (_, _) => AudiogramChart.BindRecords(Vm?.FrequencyRecords);
        ThemeService.ThemeChanged += OnThemeChanged;

        DropTargetBorder.AddHandler(DragDrop.DragOverEvent, OnDropZoneDragOver);
        DropTargetBorder.AddHandler(DragDrop.DropEvent, OnDropZoneDrop);
    }

    private ConverterViewModel? Vm => DataContext as ConverterViewModel;

    private void OnThemeChanged(string _) => AudiogramChart.InvalidateVisual();

    private void OnDataContextChanged(object? sender, EventArgs e)
    {
        if (_boundVm != null)
        {
            _boundVm.AudiogramUpdated -= OnAudiogramUpdated;
        }
        _boundVm = Vm;
        if (_boundVm != null)
        {
            _boundVm.AudiogramUpdated += OnAudiogramUpdated;
            AudiogramChart.BindRecords(_boundVm.FrequencyRecords);
        }
    }

    private void OnAudiogramUpdated() => AudiogramChart.BindRecords(Vm?.FrequencyRecords);

    // =========================================================================
    // Toolbox Navigation (0=格式转换, 1=工作台, 2=听力检测与黄金听感)
    // =========================================================================

    private void OnSelectConverterModeClick(object? sender, RoutedEventArgs e) => Vm?.SelectMode(0);
    private void OnSelectWorkbenchModeClick(object? sender, RoutedEventArgs e) => Vm?.SelectMode(1);
    private void OnSelectHearingTestModeClick(object? sender, RoutedEventArgs e) => Vm?.SelectMode(2);

    // =========================================================================
    // Tab 0: 格式转换
    // =========================================================================

    private static void OnDropZoneDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.Data.Contains(DataFormats.Files) ? DragDropEffects.Copy : DragDropEffects.None;
    }

    private void OnDropZoneDrop(object? sender, DragEventArgs e)
    {
        if (Vm == null || !Vm.CanModifyQueue) return;
        var items = e.Data.GetFiles();
        if (items == null) return;

        var files = new List<string>();
        foreach (var item in items)
        {
            string? path = item.Path.LocalPath;
            if (string.IsNullOrWhiteSpace(path)) continue;
            if (Directory.Exists(path))
            {
                Vm.AddFolder(path);
            }
            else if (File.Exists(path))
            {
                files.Add(path);
            }
        }
        if (files.Count > 0)
        {
            Vm.AddFiles(files);
        }
    }

    private async void OnAddFilesClick(object? sender, RoutedEventArgs e)
    {
        TopLevel? topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null || Vm == null) return;

        IReadOnlyList<IStorageFile> files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择要解密转换的加密音频文件",
            AllowMultiple = true,
            FileTypeFilter = new List<FilePickerFileType>
            {
                new("加密音频文件 (*.ncm, *.mgg, *.mflac, *.qmc*, *.kgm, *.vpr, *.kwm)")
                {
                    Patterns = new[]
                    {
                        "*.ncm", "*.mgg", "*.mgg0", "*.mgg1", "*.mggl", "*.mflac", "*.mflac0", "*.mmp4",
                        "*.qmcflac", "*.qmcogg", "*.qmc0", "*.qmc2", "*.qmc3", "*.qmc4", "*.qmc6", "*.qmc8",
                        "*.kgm", "*.kgma", "*.vpr", "*.kwm"
                    }
                },
                new("所有文件 (*.*)") { Patterns = new[] { "*.*" } }
            }
        });

        if (files.Count > 0)
        {
            Vm.AddFiles(files.Select(f => f.Path.LocalPath));
        }
    }

    private async void OnAddFolderClick(object? sender, RoutedEventArgs e)
    {
        TopLevel? topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null || Vm == null) return;

        IReadOnlyList<IStorageFolder> folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "选择包含加密音频的文件夹",
            AllowMultiple = false
        });

        if (folders.Count > 0)
        {
            Vm.AddFolder(folders[0].Path.LocalPath);
        }
    }

    private async void OnBrowseOutputFolderClick(object? sender, RoutedEventArgs e)
    {
        TopLevel? topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null || Vm == null) return;

        IReadOnlyList<IStorageFolder> folders = await topLevel.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "选择转换输出文件夹",
            AllowMultiple = false
        });

        if (folders.Count > 0)
        {
            Vm.CustomOutputDirectory = folders[0].Path.LocalPath;
        }
    }

    private void OnResetOutputFolderClick(object? sender, RoutedEventArgs e) => Vm?.ResetOutputDirectory();
    private void OnOpenOutputDirectoryClick(object? sender, RoutedEventArgs e) => Vm?.OpenOutputDirectory();

    private async void OnStartConversionClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.StartConversionAsync();
    }

    private void OnCancelConversionClick(object? sender, RoutedEventArgs e) => Vm?.CancelConversion();
    private void OnClearQueueClick(object? sender, RoutedEventArgs e) => Vm?.ClearQueue();

    private void OnRemoveQueueItemClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: ConverterQueueItem item })
        {
            Vm?.RemoveItem(item);
        }
    }

    // =========================================================================
    // Tab 1: 工作台 (批量标签清洗与文件整理)
    // =========================================================================

    private async void OnWbLoadLibraryClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.LoadLibraryTracksToWorkbenchAsync();
    }

    private async void OnWbAddFilesClick(object? sender, RoutedEventArgs e)
    {
        TopLevel? topLevel = TopLevel.GetTopLevel(this);
        if (topLevel == null || Vm == null) return;

        IReadOnlyList<IStorageFile> files = await topLevel.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "选择要整理标签的本地音频文件",
            AllowMultiple = true,
            FileTypeFilter = new List<FilePickerFileType>
            {
                new("音频文件 (*.flac, *.mp3, *.wav, *.m4a, *.ogg, *.opus, *.aac)")
                {
                    Patterns = new[] { "*.flac", "*.mp3", "*.wav", "*.m4a", "*.ogg", "*.opus", "*.aac" }
                },
                new("所有文件 (*.*)") { Patterns = new[] { "*.*" } }
            }
        });

        if (files.Count > 0)
        {
            Vm.AddWorkbenchFiles(files.Select(f => f.Path.LocalPath));
        }
    }

    private void OnWbConsistencyCheckClick(object? sender, RoutedEventArgs e) => Vm?.RunWorkbenchConsistencyCheck();
    private void OnWbSelectAllClick(object? sender, RoutedEventArgs e) => Vm?.SelectAllWorkbench(true);
    private void OnWbDeselectAllClick(object? sender, RoutedEventArgs e) => Vm?.SelectAllWorkbench(false);
    private void OnWbItemCheckClick(object? sender, RoutedEventArgs e) => Vm?.UpdateWorkbenchStats();

    private async void OnWbApplyTagsClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.ApplyBatchTagsAsync();
    }

    private async void OnWbActionClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null && sender is Button { Tag: string op })
        {
            await Vm.RunActionGroupAsync(op);
        }
    }

    private async void OnWbReplaceClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.RunTextReplaceAsync();
    }

    private async void OnWbExtractFromFilenameClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.ExtractTagsFromFileNameAsync();
    }

    private async void OnWbRenameFilesClick(object? sender, RoutedEventArgs e)
    {
        if (Vm != null) await Vm.RenameFilesFromTagsAsync();
    }

    // =========================================================================
    // Tab 2: 听力检测与黄金听感
    // =========================================================================

    private void OnSelectFrequencyClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: HearingFrequencyRecord record })
        {
            Vm?.SelectFrequency(record);
        }
    }

    private void OnSelectLeftEarClick(object? sender, RoutedEventArgs e) => Vm?.SelectEar(HearingTestEar.Left);
    private void OnSelectRightEarClick(object? sender, RoutedEventArgs e) => Vm?.SelectEar(HearingTestEar.Right);
    private void OnSelectBothEarsClick(object? sender, RoutedEventArgs e) => Vm?.SelectEar(HearingTestEar.Both);
    private void OnToggleToneClick(object? sender, RoutedEventArgs e) => Vm?.ToggleTone();
    private void OnStepDown5Click(object? sender, RoutedEventArgs e) => Vm?.StepTestLevel(-5.0);
    private void OnStepUp5Click(object? sender, RoutedEventArgs e) => Vm?.StepTestLevel(+5.0);
    private void OnRecordThresholdClick(object? sender, RoutedEventArgs e) => Vm?.RecordThreshold();
    private void OnApplyEqClick(object? sender, RoutedEventArgs e) => Vm?.ApplyEqCompensation();
    private void OnResetHearingTestClick(object? sender, RoutedEventArgs e) => Vm?.ResetAudiogram();
}
