using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DLSS_Swapper.Avalonia.Views;
using DLSS_Swapper.Core.Models;
using DLSS_Swapper.Core.Services;

namespace DLSS_Swapper.Avalonia.ViewModels;

public partial class LibraryCategoryItem : ObservableObject
{
    public string Key { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;

    [ObservableProperty]
    private bool _isSelected;
}

public partial class DllRecordCardItem : ObservableObject
{
    public string CategoryKey { get; set; } = string.Empty;
    public DllRecordModel Record { get; set; } = new();

    public string VersionText => Record.DisplayName;

    [ObservableProperty]
    private bool _isDownloaded;

    [ObservableProperty]
    private bool _isDownloading;

    [ObservableProperty]
    private double _downloadProgress;

    [ObservableProperty]
    private bool _hasError;
}

public partial class LibraryViewModel : ObservableObject
{
    private readonly LibraryStorageService _storageService = new();
    private ManifestModel? _manifest;

    public ObservableCollection<LibraryCategoryItem> Categories { get; } = new();
    public ObservableCollection<DllRecordCardItem> VisibleRecords { get; } = new();

    [ObservableProperty]
    private LibraryCategoryItem? _selectedCategory;

    [ObservableProperty]
    private bool _isLoading = true;

    public LibraryViewModel()
    {
        InitializeCategories();
        _ = LoadManifestAndUpdateInBackgroundAsync();

        LinuxSettingsService.Instance.OnSettingsChanged += () =>
        {
            global::Avalonia.Threading.Dispatcher.UIThread.Post(async () =>
            {
                await LoadManifestAndRecordsAsync();
            });
        };
    }

    private void InitializeCategories()
    {
        var items = new List<LibraryCategoryItem>
        {
            new() { Key = "dlss", Name = "DLSS", IsSelected = true },
            new() { Key = "dlss_g", Name = "DLSS Frame Generation" },
            new() { Key = "dlss_d", Name = "DLSS Ray Reconstruction" },
            new() { Key = "fsr_31_dx12", Name = "FSR 3.1 DirectX 12" },
            new() { Key = "fsr_31_vk", Name = "FSR 3.1 Vulkan" },
            new() { Key = "xess", Name = "XeSS" },
            new() { Key = "xess_dx11", Name = "XeSS (DX11)" },
            new() { Key = "xess_fg", Name = "XeSS Frame Generation" },
            new() { Key = "xell", Name = "XeLL" }
        };

        foreach (var c in items)
        {
            Categories.Add(c);
        }

        SelectedCategory = Categories.First();
    }

    [RelayCommand]
    private void SelectCategory(LibraryCategoryItem category)
    {
        if (category == null || category == SelectedCategory) return;

        foreach (var c in Categories)
        {
            c.IsSelected = (c == category);
        }

        SelectedCategory = category;
        UpdateVisibleRecords();
    }

    public async Task LoadManifestAndRecordsAsync(bool forceRefresh = false)
    {
        IsLoading = true;
        await Task.Delay(200);
        _manifest = await _storageService.LoadManifestAsync(forceRefresh);
        UpdateVisibleRecords();
        IsLoading = false;
    }

    /// <summary>
    /// Shows the locally available manifest immediately, then fetches the latest manifest in the background
    /// so newly published DLLs appear without requiring a manual refresh.
    /// </summary>
    private async Task LoadManifestAndUpdateInBackgroundAsync()
    {
        await LoadManifestAndRecordsAsync();

        var latestManifest = await _storageService.LoadManifestAsync(forceRefresh: true).ConfigureAwait(false);
        if (latestManifest == null)
        {
            return;
        }

        await global::Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() =>
        {
            _manifest = latestManifest;
            UpdateVisibleRecords();
        });
    }

    private void UpdateVisibleRecords()
    {
        VisibleRecords.Clear();
        if (_manifest == null || SelectedCategory == null) return;

        List<DllRecordModel> records = SelectedCategory.Key switch
        {
            "dlss" => _manifest.Dlss,
            "dlss_g" => _manifest.DlssG,
            "dlss_d" => _manifest.DlssD,
            "fsr_31_dx12" => _manifest.Fsr31Dx12,
            "fsr_31_vk" => _manifest.Fsr31Vk,
            "xess" => _manifest.Xess,
            "xess_dx11" => _manifest.XessDx11,
            "xess_fg" => _manifest.XessFg,
            "xell" => _manifest.Xell,
            _ => _manifest.Dlss
        };

        var sortedRecords = records
            .OrderByDescending(r => r.VersionNumber)
            .ThenByDescending(r => r.Version);

        var settings = LinuxSettingsService.Instance.Settings;
        bool allowDebug = settings.AllowDebugDlls;

        foreach (var r in sortedRecords)
        {
            bool isDownloaded = _storageService.IsDownloaded(SelectedCategory.Key, r);
            bool isDebug = r.IsDevFile || (r.Version != null && r.Version.Contains("debug", StringComparison.OrdinalIgnoreCase)) || (r.AdditionalLabel != null && r.AdditionalLabel.Contains("debug", StringComparison.OrdinalIgnoreCase));

            if (!allowDebug && isDebug && !isDownloaded)
            {
                continue;
            }

            var card = new DllRecordCardItem
            {
                CategoryKey = SelectedCategory.Key,
                Record = r,
                IsDownloaded = isDownloaded
            };
            VisibleRecords.Add(card);
        }
    }

    [RelayCommand]
    public async Task DownloadRecordAsync(DllRecordCardItem card)
    {
        if (card == null || card.IsDownloaded || card.IsDownloading) return;

        card.IsDownloading = true;
        card.HasError = false;
        card.DownloadProgress = 0;

        var success = await _storageService.DownloadAndExtractAsync(card.CategoryKey, card.Record, p =>
        {
            card.DownloadProgress = p;
        });

        card.IsDownloading = false;
        card.IsDownloaded = success;
        card.HasError = !success;
    }

    public Func<string, string, string, string, Task<bool>>? ShowConfirmDialogAsync { get; set; }

    [RelayCommand]
    public async Task DeleteRecordAsync(DllRecordCardItem card)
    {
        if (card == null || !card.IsDownloaded) return;

        var assetTypeName = Categories.FirstOrDefault(c => c.Key == card.CategoryKey)?.Name ?? "DLSS";
        var versionText = !string.IsNullOrEmpty(card.Record.Version) ? card.Record.Version : card.VersionText;
        if (!string.IsNullOrEmpty(versionText))
        {
            versionText = versionText.TrimStart('v', 'V');
        }
        var title = DLSS_Swapper.Helpers.ResourceHelper.GetString("LibraryPage_DeleteDll", "Delete DLL");
        var template = DLSS_Swapper.Helpers.ResourceHelper.GetString("LibraryPage_DeleteDllVersionTemplate", "Delete {0} v{1}?");
        var message = string.Format(System.Globalization.CultureInfo.InvariantCulture, template, assetTypeName, versionText);
        var deleteBtnText = DLSS_Swapper.Helpers.ResourceHelper.GetString("General_Delete", "Delete");
        var cancelBtnText = DLSS_Swapper.Helpers.ResourceHelper.GetString("General_Cancel", "Cancel");

        if (ShowConfirmDialogAsync != null)
        {
            var confirmed = await ShowConfirmDialogAsync(title, message, deleteBtnText, cancelBtnText);
            if (!confirmed) return;
        }

        var success = _storageService.DeleteRecord(card.CategoryKey, card.Record);
        if (success)
        {
            card.IsDownloaded = false;
            if (card.Record.IsImported)
            {
                await LoadManifestAndRecordsAsync();
            }
        }
        else if (ShowMessageDialogAsync != null)
        {
            var errTitle = DLSS_Swapper.Helpers.ResourceHelper.GetString("General_Error", "Error");
            var errTemplate = DLSS_Swapper.Helpers.ResourceHelper.GetString("LibraryPage_UnableToDeleteRecord", "Unable to delete {0}");
            var errMsg = string.Format(System.Globalization.CultureInfo.InvariantCulture, errTemplate, assetTypeName);
            await ShowMessageDialogAsync(errTitle, errMsg);
        }
    }

    [RelayCommand]
    public void OpenDownloadedFolder(DllRecordCardItem card)
    {
        if (card == null || !card.IsDownloaded) return;
        var folder = _storageService.GetExpectedRecordFolder(card.CategoryKey, card.Record);
        if (Directory.Exists(folder))
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
            {
                FileName = folder,
                UseShellExecute = true
            });
        }
    }

    public Func<List<(string CategoryKey, DllRecordModel Record, string CategoryName)>, Task>? DownloadBatchWithProgressAsync { get; set; }

    [RelayCommand]
    public async Task DownloadLatestAsync()
    {
        if (_manifest == null) return;

        var categoryList = new List<(string Key, string Name, List<DllRecordModel> Records)>
        {
            ("dlss", "DLSS", _manifest.Dlss),
            ("dlss_g", "DLSS Frame Generation", _manifest.DlssG),
            ("dlss_d", "DLSS Ray Reconstruction", _manifest.DlssD),
            ("fsr_31_dx12", "FSR 3.1 DirectX 12", _manifest.Fsr31Dx12),
            ("fsr_31_vk", "FSR 3.1 Vulkan", _manifest.Fsr31Vk),
            ("xess", "XeSS", _manifest.Xess),
            ("xess_dx11", "XeSS (DX11)", _manifest.XessDx11),
            ("xess_fg", "XeSS Frame Generation", _manifest.XessFg),
            ("xell", "XeLL", _manifest.Xell)
        };

        var toDownload = new List<(string CategoryKey, DllRecordModel Record, string CategoryName)>();

        foreach (var c in categoryList)
        {
            if (c.Records == null || c.Records.Count == 0) continue;

            var latest = c.Records
                .OrderByDescending(r => r.VersionNumber)
                .ThenByDescending(r => r.Version)
                .FirstOrDefault();

            if (latest != null && !_storageService.IsDownloaded(c.Key, latest))
            {
                toDownload.Add((c.Key, latest, c.Name));
            }
        }

        if (toDownload.Count == 0)
        {
            if (ShowMessageDialogAsync != null)
            {
                await ShowMessageDialogAsync("No Downloads Needed", "You already have the latest versions of all DLLs downloaded.");
            }
            return;
        }

        if (DownloadBatchWithProgressAsync != null)
        {
            await DownloadBatchWithProgressAsync(toDownload);
        }
        else
        {
            foreach (var item in toDownload)
            {
                await _storageService.DownloadAndExtractAsync(item.CategoryKey, item.Record);
            }
        }

        UpdateVisibleRecords();
    }

    public Func<string, Task<string?>>? SaveFilePickerAsync { get; set; }
    public Func<string, string, Task>? ShowMessageDialogAsync { get; set; }
    public Func<string, Task<(bool Success, int ExportedCount, string ErrorMessage)>>? ExportWithProgressAsync { get; set; }

    [RelayCommand]
    public async Task ExportAllAsync()
    {
        if (SaveFilePickerAsync == null) return;

        var zipPath = await SaveFilePickerAsync("dlss_swapper_export.zip");
        if (string.IsNullOrWhiteSpace(zipPath)) return;

        (bool Success, int ExportedCount, string ErrorMessage) result;

        if (ExportWithProgressAsync != null)
        {
            result = await ExportWithProgressAsync(zipPath);
        }
        else
        {
            result = await _storageService.ExportAllToZipAsync(zipPath);
        }

        if (ShowMessageDialogAsync != null)
        {
            if (result.Success)
            {
                var successTitle = DLSS_Swapper.Helpers.ResourceHelper.GetString("General_Success", "Export Successful");
                var msgTemplate = DLSS_Swapper.Helpers.ResourceHelper.GetString("LibraryPage_ExportedDLLsCount_Message", "Exported {0} DLLs.");
                var msg = string.Format(msgTemplate, result.ExportedCount);
                await ShowMessageDialogAsync(successTitle, $"{msg}\n{zipPath}");
            }
            else
            {
                var failTitle = DLSS_Swapper.Helpers.ResourceHelper.GetString("General_Failed", "Export Failed");
                await ShowMessageDialogAsync(failTitle, result.ErrorMessage);
            }
        }
    }

    public Func<Task<IReadOnlyList<string>>>? OpenFilePickerAsync { get; set; }

    [RelayCommand]
    public async Task ImportLocalFilesAsync()
    {
        if (OpenFilePickerAsync == null) return;
        var files = await OpenFilePickerAsync();
        if (files == null || files.Count == 0) return;

        bool anyImported = false;
        foreach (var file in files)
        {
            if (File.Exists(file))
            {
                var result = await _storageService.ImportLocalFileAsync(file, SelectedCategory?.Key);
                if (result.Success)
                {
                    anyImported = true;
                }
            }
        }

        if (anyImported)
        {
            await LoadManifestAndRecordsAsync();
        }
    }

    public Func<bool, Task<List<NvidiaModelRowItem>>>? OpenNvidiaImportDialogAsync { get; set; }

    [RelayCommand]
    public async Task ImportFromNvidiaDriverAsync()
    {
        if (OpenNvidiaImportDialogAsync == null) return;
        var selected = await OpenNvidiaImportDialogAsync(true);
        if (selected == null || selected.Count == 0) return;

        bool anyImported = false;
        foreach (var item in selected)
        {
            if (File.Exists(item.LocalFilePath))
            {
                var result = await _storageService.ImportLocalFileAsync(item.LocalFilePath, item.CategoryKey);
                if (result.Success)
                {
                    anyImported = true;
                }
            }
        }

        if (anyImported)
        {
            await LoadManifestAndRecordsAsync();
        }
    }

    [RelayCommand]
    public async Task ImportFromNvidiaServerAsync()
    {
        if (OpenNvidiaImportDialogAsync == null) return;
        var selected = await OpenNvidiaImportDialogAsync(false);
        if (selected == null || selected.Count == 0) return;

        bool anyImported = false;
        foreach (var item in selected)
        {
            if (!string.IsNullOrEmpty(item.DownloadUrl))
            {
                try
                {
                    using var client = new System.Net.Http.HttpClient();
                    var tempZip = Path.Combine(Path.GetTempPath(), $"ngx_download_{Guid.NewGuid():N}.bin");
                    var bytes = await client.GetByteArrayAsync(item.DownloadUrl);
                    await File.WriteAllBytesAsync(tempZip, bytes);

                    var result = await _storageService.ImportLocalFileAsync(tempZip, item.CategoryKey);
                    if (File.Exists(tempZip)) File.Delete(tempZip);
                    if (result.Success) anyImported = true;
                }
                catch
                {
                }
            }
        }

        if (anyImported)
        {
            await LoadManifestAndRecordsAsync();
        }
    }

    [RelayCommand]
    public async Task RefreshManifestAsync()
    {
        await LoadManifestAndRecordsAsync(forceRefresh: true);
    }
}
