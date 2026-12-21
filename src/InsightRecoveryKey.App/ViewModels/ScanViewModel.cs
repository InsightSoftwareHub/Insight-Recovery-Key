using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using InsightRecoveryKey.Core.Interfaces;
using InsightRecoveryKey.Core.Models;
using Microsoft.Win32;

namespace InsightRecoveryKey.App.ViewModels;

public partial class ProviderSelectionItem : ObservableObject
{
    public IReadOnlyList<string> ProviderIds { get; }
    private readonly string _nameAr;
    private readonly string _nameEn;
    private bool _isChecked = true;
    public bool IsChecked { get => _isChecked; set => SetProperty(ref _isChecked, value); }
    private bool _isArabic;

    public ProviderSelectionItem(IReadOnlyList<string> providerIds, string nameAr, string nameEn, bool isArabic)
    {
        ProviderIds = providerIds;
        _nameAr = nameAr;
        _nameEn = nameEn;
        _isArabic = isArabic;
    }

    public void SetLanguage(bool isArabic)
    {
        _isArabic = isArabic;
        OnPropertyChanged(nameof(DisplayName));
    }

    public string DisplayName => _isArabic ? _nameAr : _nameEn;
}

public partial class ScanViewModel : ObservableObject, IDisposable
{
    private readonly IScanCoordinator _coordinator;
    private readonly IExportService _exportService;
    private CancellationTokenSource? _scanCts;

    public ResultsViewModel Results { get; }
    public SettingsViewModel SettingsVm { get; }

    public ObservableCollection<ProviderSelectionItem> AvailableProviders { get; } = [];
    public ObservableCollection<CapabilityItemViewModel> LocalizedCapabilities { get; } = [];
    public IReadOnlyList<ProviderCapability> AllCapabilities { get; }

    private NavSection _currentSection = NavSection.KeysAndSerials;

    public NavSection CurrentSection { get => _currentSection; set { if (SetProperty(ref _currentSection, value)) OnCurrentSectionChanged(value); } }
    private ScanSourceType _selectedSourceType = ScanSourceType.CurrentDevice;
    public ScanSourceType SelectedSourceType { get => _selectedSourceType; set { if (SetProperty(ref _selectedSourceType, value)) OnSelectedSourceTypeChanged(value); } }
    private string _targetPath = string.Empty;
    public string TargetPath { get => _targetPath; set => SetProperty(ref _targetPath, value); }
    private ScanState _scanState = ScanState.Idle;
    public ScanState ScanState { get => _scanState; set { if (SetProperty(ref _scanState, value)) OnScanStateChanged(value); } }
    private bool _hasScannedOnce;
    public bool HasScannedOnce { get => _hasScannedOnce; set => SetProperty(ref _hasScannedOnce, value); }
    private string _statusMessage = string.Empty;
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }
    private FlowDirection _windowFlowDirection = FlowDirection.RightToLeft;
    public FlowDirection WindowFlowDirection { get => _windowFlowDirection; set => SetProperty(ref _windowFlowDirection, value); }
    public bool IsArabic => string.Equals(SettingsVm.Language, "ar", StringComparison.OrdinalIgnoreCase);

    public bool IsResultsSection => CurrentSection is NavSection.KeysAndSerials or NavSection.RegistryKeys or NavSection.LicenseFiles or NavSection.LicenseInfo or NavSection.HardwareAndSystem or NavSection.NoKeyFound or NavSection.SoftwareInventory or NavSection.ExternalSources;
    public bool IsActualSupportSection => CurrentSection == NavSection.ActualSupport;
    public bool IsSettingsSection => CurrentSection == NavSection.Settings;
    public bool NeedsPathInput => SelectedSourceType != ScanSourceType.CurrentDevice;
    public bool IsScanning => ScanState == ScanState.Scanning;
    public bool ShowEmptyOrIdleOverlay => IsResultsSection && !IsScanning && Results.VisibleResults.Count == 0;

    public string PrimaryScanButtonText => IsScanning
        ? (IsArabic ? "إلغاء" : "Cancel")
        : (HasScannedOnce ? (IsArabic ? "إعادة الفحص" : "Rescan") : (IsArabic ? "بدء الفحص" : "Start Scan"));

    public string EmptyTitleText => !HasScannedOnce
        ? (IsArabic ? "جاهز للفحص" : "Ready to Scan")
        : (ScanState == ScanState.Cancelled
            ? (IsArabic ? "تم إلغاء الفحص" : "Scan Cancelled")
            : (IsArabic ? "لا توجد نتائج في هذا التبويب" : "No Results in This Tab"));

    public string EmptyDescText => !HasScannedOnce
        ? (IsArabic ? "اختر المصدر والمزودين المتاحين ثم اضغط «بدء الفحص» لاسترداد التراخيص المتاحة وفصلها عن الجرد."
                    : "Select a source and available providers, then click Start Scan to recover available licenses separately from inventory.")
        : (Results.TotalCount == 0
            ? (IsArabic ? "اكتمل الفحص دون نتائج في المصدر المحدد." : "Scan completed with no results in the selected source.")
            : (IsArabic ? "توجد نتائج في تبويبات أخرى، أو أن المرشحات الحالية لا تطابق أي سجل."
                        : "Results exist in other tabs, or current filters match no items."));

    public ScanViewModel(
        IScanCoordinator coordinator,
        IExportService exportService,
        ResultsViewModel results,
        SettingsViewModel settingsVm)
    {
        _coordinator = coordinator;
        _exportService = exportService;
        Results = results;
        SettingsVm = settingsVm;

        AllCapabilities = _coordinator.GetAllCapabilities();
        foreach (var cap in AllCapabilities)
            LocalizedCapabilities.Add(new CapabilityItemViewModel(cap, IsArabic));
        Results.RevealSeconds = SettingsVm.Settings.SecretRevealSeconds;
        Results.ClipboardClearSeconds = SettingsVm.Settings.ClipboardClearSeconds;
        Results.StatusNotification += msg => StatusMessage = msg;
        Results.VisibleResults.CollectionChanged += (_, _) => OnPropertyChanged(nameof(ShowEmptyOrIdleOverlay));

        SettingsVm.LanguageChanged += OnLanguageChanged;
        SettingsVm.SettingsSaved += msg =>
        {
            Results.RevealSeconds = SettingsVm.Settings.SecretRevealSeconds;
            Results.ClipboardClearSeconds = SettingsVm.Settings.ClipboardClearSeconds;
            StatusMessage = msg;
        };

        ApplyLanguage(SettingsVm.Language);
        RefreshAvailableProviders();
        SystemEvents.SessionSwitch += OnSessionSwitch;
    }

    private void OnCurrentSectionChanged(NavSection value)
    {
        OnPropertyChanged(nameof(IsResultsSection));
        OnPropertyChanged(nameof(IsActualSupportSection));
        OnPropertyChanged(nameof(IsSettingsSection));
        Results.ActiveSection = value;
        OnPropertyChanged(nameof(ShowEmptyOrIdleOverlay));
        OnPropertyChanged(nameof(EmptyTitleText));
        OnPropertyChanged(nameof(EmptyDescText));
    }

    private void OnSelectedSourceTypeChanged(ScanSourceType value)
    {
        OnPropertyChanged(nameof(NeedsPathInput));
        RefreshAvailableProviders();
    }

    private void OnScanStateChanged(ScanState value)
    {
        OnPropertyChanged(nameof(IsScanning));
        OnPropertyChanged(nameof(PrimaryScanButtonText));
        OnPropertyChanged(nameof(ShowEmptyOrIdleOverlay));
        OnPropertyChanged(nameof(EmptyTitleText));
        OnPropertyChanged(nameof(EmptyDescText));
    }

    private void OnLanguageChanged(string lang) => ApplyLanguage(lang);

    public void ApplyLanguage(string lang)
    {
        bool ar = string.Equals(lang, "ar", StringComparison.OrdinalIgnoreCase);
        App.ApplyLanguageDictionary(lang);
        WindowFlowDirection = ar ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        Results.SetLanguage(ar);
        foreach (var p in AvailableProviders) p.SetLanguage(ar);
        foreach (var c in LocalizedCapabilities) c.SetLanguage(ar);
        OnPropertyChanged(nameof(IsArabic));
        OnPropertyChanged(nameof(PrimaryScanButtonText));
        OnPropertyChanged(nameof(EmptyTitleText));
        OnPropertyChanged(nameof(EmptyDescText));
    }

    private void RefreshAvailableProviders()
    {
        AvailableProviders.Clear();
        var caps = _coordinator.GetCapabilitiesForSource(SelectedSourceType).Select(c => c.ProviderId).ToHashSet(StringComparer.OrdinalIgnoreCase);

        void AddGroup(string nameAr, string nameEn, params string[] ids)
        {
            var matched = ids.Where(id => caps.Contains(id)).ToList();
            if (matched.Count > 0)
                AvailableProviders.Add(new ProviderSelectionItem(matched, nameAr, nameEn, IsArabic));
        }

        AddGroup("مفاتيح Windows وOffice", "Windows & Office Keys", "win-oem-key", "ms-digital-product-id", "win-license-info");
        AddGroup("مفاتيح السجل (كافة البرامج)", "Software Registry Keys", "smart-registry-scan", "ashampoo-license", "nero-serial", "idm-license", "softorbits-license");
        AddGroup("ملفات التراخيص", "License Files", "vendor-license-files", "winrar-license", "user-license-file");
        AddGroup("العتاد ومعرفات النظام", "Hardware & System IDs", "hardware-serials");
        AddGroup("سجل Windows غير المتصل", "Offline Registry Hive", "offline-registry-hive");
        AddGroup("جرد البرامج", "Software Inventory", "installed-software", "portable-folder-inventory");
    }

    private IAsyncRelayCommand? _primaryScanActionCommand;
    public IAsyncRelayCommand PrimaryScanActionCommand => _primaryScanActionCommand ??= new AsyncRelayCommand(PrimaryScanActionAsync);
    public async Task PrimaryScanActionAsync()
    {
        if (IsScanning)
        {
            _scanCts?.Cancel();
            return;
        }
        await RunScanAsync();
    }

    public async Task RunScanAsync()
    {
        if (SelectedSourceType == ScanSourceType.PreviousExportFile)
        {
            await LoadPreviousExportAsync();
            return;
        }

        if (NeedsPathInput && string.IsNullOrWhiteSpace(TargetPath))
        {
            StatusMessage = IsArabic ? "يرجى اختيار المسار أولًا." : "Please select a path first.";
            return;
        }

        _scanCts?.Cancel();
        _scanCts?.Dispose();
        _scanCts = new CancellationTokenSource();

        ScanState = ScanState.Scanning;
        HasScannedOnce = true;
        Results.ClearResults();

        var request = new ScanRequest
        {
            SourceType = SelectedSourceType,
            TargetPath = TargetPath,
            SelectedProviderIds = AvailableProviders.Where(p => p.IsChecked).SelectMany(p => p.ProviderIds).Distinct(StringComparer.OrdinalIgnoreCase).ToList(),
            MaxDepth = SettingsVm.Settings.MaxFolderScanDepth,
            MaxFiles = SettingsVm.Settings.MaxFolderScanFiles
        };

        var progress = new Progress<ScanProgress>(p => StatusMessage = IsArabic ? p.MessageAr : p.MessageEn);

        try
        {
            var summary = await _coordinator.RunScanAsync(request, progress, _scanCts.Token);
            Results.SetResults(summary.Results);
            ScanState = summary.FinalState;
            StatusMessage = summary.FinalState switch
            {
                ScanState.Completed => IsArabic
                    ? $"اكتمل الفحص ({summary.Results.Count} نتيجة في {summary.Duration.TotalMilliseconds:F0} ms)."
                    : $"Scan completed ({summary.Results.Count} items in {summary.Duration.TotalMilliseconds:F0} ms).",
                ScanState.CompletedWithWarnings => IsArabic
                    ? $"اكتمل الفحص مع تنبيهات ({summary.Warnings.Count})."
                    : $"Completed with {summary.Warnings.Count} warning(s).",
                ScanState.Cancelled => IsArabic ? "تم إلغاء الفحص." : "Scan cancelled.",
                _ => IsArabic ? "تعذر إكمال الفحص." : "Scan failed."
            };
        }
        catch (Exception ex)
        {
            ScanState = ScanState.Failed;
            StatusMessage = ex.Message;
        }
    }

    public async Task LoadPreviousExportAsync()
    {
        if (string.IsNullOrWhiteSpace(TargetPath) || !File.Exists(TargetPath))
        {
            StatusMessage = IsArabic ? "يرجى اختيار ملف JSON مصدر مسبقًا." : "Please select a previously exported JSON file.";
            return;
        }

        try
        {
            ScanState = ScanState.Scanning;
            HasScannedOnce = true;
            var loaded = await _exportService.LoadPreviousExportJsonAsync(TargetPath);
            Results.SetResults(loaded);
            ScanState = ScanState.Completed;
            StatusMessage = IsArabic
                ? $"تم تحميل {loaded.Count} نتيجة من تصدير سابق (ليست فحصًا حيًا)."
                : $"Loaded {loaded.Count} result(s) from previous export (not a live scan).";
        }
        catch (Exception ex)
        {
            ScanState = ScanState.Failed;
            StatusMessage = IsArabic ? $"تعذر قراءة الملف: {ex.Message}" : $"Failed to load export: {ex.Message}";
        }
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock)
            Application.Current?.Dispatcher.Invoke(() => Results.HideAllRevealedKeys());
    }

    public void Dispose()
    {
        _scanCts?.Cancel();
        _scanCts?.Dispose();
        SystemEvents.SessionSwitch -= OnSessionSwitch;
        Results.Dispose();
    }
}

public partial class CapabilityItemViewModel : ObservableObject
{
    private bool _isArabic;
    public ProviderCapability Model { get; }

    public CapabilityItemViewModel(ProviderCapability model, bool isArabic)
    {
        Model = model;
        _isArabic = isArabic;
    }

    public string DisplayName => _isArabic ? Model.NameAr : Model.NameEn;
    public string OfficialSource => Model.OfficialSource;
    public string DisplayLimitations => _isArabic ? Model.LimitationsAr : Model.LimitationsEn;

    public void SetLanguage(bool isArabic)
    {
        _isArabic = isArabic;
        OnPropertyChanged(nameof(DisplayName));
        OnPropertyChanged(nameof(DisplayLimitations));
    }
}
