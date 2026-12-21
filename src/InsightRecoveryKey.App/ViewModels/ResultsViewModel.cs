using System.Collections.ObjectModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using InsightRecoveryKey.Core.Models;
using Microsoft.Win32;

namespace InsightRecoveryKey.App.ViewModels;

public enum NavSection
{
    KeysAndSerials,
    RegistryKeys,
    LicenseFiles,
    LicenseInfo,
    HardwareAndSystem,
    NoKeyFound,
    SoftwareInventory,
    ExternalSources,
    ActualSupport,
    Settings
}

public partial class ResultsViewModel : ObservableObject, IDisposable
{
    private readonly List<RecoveryResult> _allResults = [];
    private readonly HashSet<Guid> _selectedIds = [];
    private readonly HashSet<Guid> _revealedIds = [];
    private readonly DispatcherTimer _revealTimer = new();
    private readonly DispatcherTimer _clipboardTimer = new();
    private string? _lastCopiedKey;
    private bool _isArabic = true;

    public ObservableCollection<ResultItemViewModel> VisibleResults { get; } = [];

    private ResultItemViewModel? _selectedResult;

    public ResultItemViewModel? SelectedResult { get => _selectedResult; set => SetProperty(ref _selectedResult, value); }
    private NavSection _activeSection = NavSection.KeysAndSerials;
    public NavSection ActiveSection { get => _activeSection; set { if (SetProperty(ref _activeSection, value)) OnActiveSectionChanged(value); } }
    private string _searchText = string.Empty;
    public string SearchText { get => _searchText; set { if (SetProperty(ref _searchText, value)) OnSearchTextChanged(value); } }
    private string _availabilityFilter = "All";
    public string AvailabilityFilter { get => _availabilityFilter; set { if (SetProperty(ref _availabilityFilter, value)) OnAvailabilityFilterChanged(value); } }
    private string _scopeFilter = "All";
    public string ScopeFilter { get => _scopeFilter; set { if (SetProperty(ref _scopeFilter, value)) OnScopeFilterChanged(value); } }
    private string _classFilter = "All";
    public string ClassFilter { get => _classFilter; set { if (SetProperty(ref _classFilter, value)) OnClassFilterChanged(value); } }
    private string _validationFilter = "All";
    public string ValidationFilter { get => _validationFilter; set { if (SetProperty(ref _validationFilter, value)) OnValidationFilterChanged(value); } }
    public const string PublisherAllLabel = "Publisher: All";
    public const string ProductAllLabel = "Product: All";

    private string _publisherFilter = PublisherAllLabel;

    public string PublisherFilter { get => _publisherFilter; set { if (SetProperty(ref _publisherFilter, value)) OnPublisherFilterChanged(value); } }
    private string _productFilter = ProductAllLabel;
    public string ProductFilter { get => _productFilter; set { if (SetProperty(ref _productFilter, value)) OnProductFilterChanged(value); } }
    private string _valueKindFilter = "All";
    public string ValueKindFilter { get => _valueKindFilter; set { if (SetProperty(ref _valueKindFilter, value)) OnValueKindFilterChanged(value); } }
    private string _categoryFilter = "All";
    public string CategoryFilter { get => _categoryFilter; set { if (SetProperty(ref _categoryFilter, value)) OnCategoryFilterChanged(value); } }
    // Separate, honest counters
    private int _fullKeysCount;
    public int FullKeysCount { get => _fullKeysCount; set => SetProperty(ref _fullKeysCount, value); }
    private int _serialNumbersCount;
    public int SerialNumbersCount { get => _serialNumbersCount; set => SetProperty(ref _serialNumbersCount, value); }
    private int _allKeysAndSerialsCount;
    public int AllKeysAndSerialsCount { get => _allKeysAndSerialsCount; set => SetProperty(ref _allKeysAndSerialsCount, value); }
    private int _registryKeysCount;
    public int RegistryKeysCount { get => _registryKeysCount; set => SetProperty(ref _registryKeysCount, value); }
    private int _licenseFilesCount;
    public int LicenseFilesCount { get => _licenseFilesCount; set => SetProperty(ref _licenseFilesCount, value); }
    private int _partialResultsCount;
    public int PartialResultsCount { get => _partialResultsCount; set => SetProperty(ref _partialResultsCount, value); }
    private int _hardwareIdsCount;
    public int HardwareIdsCount { get => _hardwareIdsCount; set => SetProperty(ref _hardwareIdsCount, value); }
    private int _noKeyAppsCount;
    public int NoKeyAppsCount { get => _noKeyAppsCount; set => SetProperty(ref _noKeyAppsCount, value); }
    private int _scannedNoKeyCount;
    public int ScannedNoKeyCount { get => _scannedNoKeyCount; set => SetProperty(ref _scannedNoKeyCount, value); }
    private int _unavailableSourcesCount;
    public int UnavailableSourcesCount { get => _unavailableSourcesCount; set => SetProperty(ref _unavailableSourcesCount, value); }
    private int _selectedCount;
    public int SelectedCount { get => _selectedCount; set => SetProperty(ref _selectedCount, value); }
    private int _hiddenSelectedCount;
    public int HiddenSelectedCount { get => _hiddenSelectedCount; set => SetProperty(ref _hiddenSelectedCount, value); }
    private bool _hasSelectedItems;
    public bool HasSelectedItems { get => _hasSelectedItems; set => SetProperty(ref _hasSelectedItems, value); }
    private bool _hasHiddenSelection;
    public bool HasHiddenSelection { get => _hasHiddenSelection; set => SetProperty(ref _hasHiddenSelection, value); }
    private bool _areAllVisibleSelected;
    public bool AreAllVisibleSelected { get => _areAllVisibleSelected; set => SetProperty(ref _areAllVisibleSelected, value); }
    public ObservableCollection<string> PublisherOptions { get; } = [PublisherAllLabel];
    public ObservableCollection<string> ProductOptions { get; } = [ProductAllLabel];
    public int RevealSeconds { get; set; } = 10;
    public int ClipboardClearSeconds { get; set; } = 30;
    public event Action<string>? StatusNotification;

    public ResultsViewModel()
    {
        _revealTimer.Tick += (_, _) => HideAllRevealedKeys();
        _clipboardTimer.Tick += (_, _) => TryClearClipboardIfUnchanged();
        try { SystemEvents.SessionSwitch += OnSessionSwitch; } catch { }
    }

    private void OnSessionSwitch(object sender, SessionSwitchEventArgs e)
    {
        if (e.Reason == SessionSwitchReason.SessionLock)
        {
            Application.Current?.Dispatcher.BeginInvoke(HideAllRevealedKeys);
        }
    }

    public int TotalCount => _allResults.Count;

    private void OnActiveSectionChanged(NavSection value) => ApplyFilters();
    private void OnSearchTextChanged(string value) => ApplyFilters();
    private void OnAvailabilityFilterChanged(string value) => ApplyFilters();
    private void OnScopeFilterChanged(string value) => ApplyFilters();
    private void OnClassFilterChanged(string value) => ApplyFilters();
    private void OnValidationFilterChanged(string value) => ApplyFilters();
    private void OnPublisherFilterChanged(string value) => ApplyFilters();
    private void OnProductFilterChanged(string value) => ApplyFilters();
    private void OnValueKindFilterChanged(string value) => ApplyFilters();
    private void OnCategoryFilterChanged(string value) => ApplyFilters();

    public void SetLanguage(bool isArabic)
    {
        _isArabic = isArabic;
        foreach (var item in VisibleResults) item.SetLanguage(isArabic);
        SelectedResult?.SetLanguage(isArabic);
    }

    public void SetResults(IEnumerable<RecoveryResult> results)
    {
        HideAllRevealedKeys();
        _allResults.Clear();
        _selectedIds.Clear();
        _revealedIds.Clear();
        _allResults.AddRange(results);

        PublisherOptions.Clear();
        PublisherOptions.Add(PublisherAllLabel);
        foreach (var pub in _allResults.Select(r => r.Publisher).Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p))
            PublisherOptions.Add(pub!);
        PublisherFilter = PublisherAllLabel;

        ProductOptions.Clear();
        ProductOptions.Add(ProductAllLabel);
        foreach (var prod in _allResults.Select(r => r.ProductName).Where(p => !string.IsNullOrWhiteSpace(p)).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p))
            ProductOptions.Add(prod);
        ProductFilter = ProductAllLabel;

        UpdateCounters();
        ApplyFilters();
    }

    public void ClearResults()
    {
        HideAllRevealedKeys();
        _allResults.Clear();
        _selectedIds.Clear();
        VisibleResults.Clear();
        SelectedResult = null;
        UpdateCounters();
    }

    private void UpdateCounters()
    {
        FullKeysCount = _allResults.Count(r => r.ResultKind == ResultKind.FullProductKey && r.ValueAvailability == ValueAvailability.Present);
        SerialNumbersCount = _allResults.Count(r => r.ResultKind == ResultKind.SerialNumber && r.ValueAvailability == ValueAvailability.Present);
        AllKeysAndSerialsCount = FullKeysCount + SerialNumbersCount;
        RegistryKeysCount = _allResults.Count(r => r.IsKeyOrSerial && r.ValueAvailability == ValueAvailability.Present && r.EvidenceLevel == EvidenceLevel.VendorRegistryDocumented);
        LicenseFilesCount = _allResults.Count(r => r.EvidenceLevel == EvidenceLevel.FileMetadata || r.ProviderId is "winrar-license" or "user-license-file" or "vendor-license-files");
        PartialResultsCount = _allResults.Count(r => r.ResultKind is ResultKind.PartialProductKey or ResultKind.LicenseInformation && r.ValueAvailability == ValueAvailability.Present);
        HardwareIdsCount = _allResults.Count(r => r.ResultKind == ResultKind.HardwareSerial && r.ValueAvailability == ValueAvailability.Present);
        NoKeyAppsCount = _allResults.Count(r => r.ResultKind == ResultKind.SoftwareInventory && r.ValueAvailability == ValueAvailability.NotStored);
        ScannedNoKeyCount = _allResults.Count(r => r.ValueAvailability is ValueAvailability.NotFound or ValueAvailability.Unsupported);
        UnavailableSourcesCount = _allResults.Count(r => r.ValueAvailability is ValueAvailability.AccessDenied or ValueAvailability.Error);
        SelectedCount = _selectedIds.Count;
        HasSelectedItems = SelectedCount > 0;
        UpdateHiddenSelectionCount();
        AreAllVisibleSelected = VisibleResults.Count > 0 && VisibleResults.All(v => v.IsSelected);
    }

    public void ApplyFilters()
    {
        IEnumerable<RecoveryResult> query = ActiveSection switch
        {
            NavSection.KeysAndSerials => _allResults.Where(r => r.IsKeyOrSerial && r.ValueAvailability is ValueAvailability.Present or ValueAvailability.Redacted),
            NavSection.RegistryKeys => _allResults.Where(r => r.IsKeyOrSerial && r.ValueAvailability is ValueAvailability.Present or ValueAvailability.Redacted && r.EvidenceLevel == EvidenceLevel.VendorRegistryDocumented),
            NavSection.LicenseFiles => _allResults.Where(r => r.EvidenceLevel == EvidenceLevel.FileMetadata || r.ProviderId is "winrar-license" or "user-license-file" or "vendor-license-files"),
            NavSection.LicenseInfo => _allResults.Where(r => r.ResultKind is ResultKind.PartialProductKey or ResultKind.LicenseInformation),
            NavSection.HardwareAndSystem => _allResults.Where(r => r.ResultKind == ResultKind.HardwareSerial),
            NavSection.NoKeyFound => _allResults.Where(r => r.ValueAvailability is ValueAvailability.NotFound or ValueAvailability.AccessDenied or ValueAvailability.Error or ValueAvailability.Unsupported),
            NavSection.SoftwareInventory => _allResults.Where(r => r.ResultKind == ResultKind.SoftwareInventory && r.ValueAvailability == ValueAvailability.NotStored),
            NavSection.ExternalSources => _allResults.Where(r => r.EvidenceLevel is EvidenceLevel.VendorRegistryDocumented or EvidenceLevel.UserSelectedLicenseFile or EvidenceLevel.LoadedFromExport),
            _ => _allResults
        };

        if (AvailabilityFilter != "All" && Enum.TryParse<ValueAvailability>(AvailabilityFilter, out var av))
            query = query.Where(r => r.ValueAvailability == av);

        if (ScopeFilter != "All" && Enum.TryParse<InstallationScope>(ScopeFilter, out var sc))
            query = query.Where(r => r.InstallationScope == sc);

        if (ClassFilter != "All" && Enum.TryParse<SoftwareClass>(ClassFilter, out var cl))
            query = query.Where(r => r.SoftwareClass == cl);

        if (ValidationFilter != "All" && Enum.TryParse<ValidationStatus>(ValidationFilter, out var vs))
            query = query.Where(r => r.ValidationStatus == vs);

        if (!string.IsNullOrWhiteSpace(PublisherFilter) && PublisherFilter != PublisherAllLabel && PublisherFilter != "All")
            query = query.Where(r => string.Equals(r.Publisher, PublisherFilter, StringComparison.OrdinalIgnoreCase));

        if (!string.IsNullOrWhiteSpace(ProductFilter) && ProductFilter != ProductAllLabel && ProductFilter != "All")
            query = query.Where(r => string.Equals(r.ProductName, ProductFilter, StringComparison.OrdinalIgnoreCase));

        if (ValueKindFilter != "All" && Enum.TryParse<ResultKind>(ValueKindFilter, out var vk))
            query = query.Where(r => r.ResultKind == vk);

        if (CategoryFilter != "All" && Enum.TryParse<KeyCategory>(CategoryFilter, out var cat))
            query = query.Where(r => r.Category == cat);

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            string s = SearchText.Trim();
            query = query.Where(r =>
                r.ProductName.Contains(s, StringComparison.OrdinalIgnoreCase) ||
                (r.Publisher?.Contains(s, StringComparison.OrdinalIgnoreCase) ?? false) ||
                r.SourceReference.Contains(s, StringComparison.OrdinalIgnoreCase));
        }

        var prevId = SelectedResult?.Model.Id;
        VisibleResults.Clear();
        foreach (var r in query)
        {
            var vm = new ResultItemViewModel(r, _isArabic, _selectedIds.Contains(r.Id), OnItemSelectionChanged)
            {
                IsKeyRevealed = _revealedIds.Contains(r.Id)
            };
            VisibleResults.Add(vm);
        }

        SelectedResult = VisibleResults.FirstOrDefault(x => x.Model.Id == prevId) ?? VisibleResults.FirstOrDefault();
        UpdateHiddenSelectionCount();
        AreAllVisibleSelected = VisibleResults.Count > 0 && VisibleResults.All(v => v.IsSelected);
    }

    private IRelayCommand? _toggleSelectAllVisibleCommand;
    public IRelayCommand ToggleSelectAllVisibleCommand => _toggleSelectAllVisibleCommand ??= new RelayCommand(ToggleSelectAllVisible);
    public void ToggleSelectAllVisible()
    {
        if (VisibleResults.Count == 0)
        {
            AreAllVisibleSelected = false;
            return;
        }
        bool selectAll = !VisibleResults.All(v => v.IsSelected);
        foreach (var item in VisibleResults)
            item.IsSelected = selectAll;
        AreAllVisibleSelected = selectAll;
    }

    private void UpdateHiddenSelectionCount()
    {
        if (_selectedIds.Count == 0)
        {
            HiddenSelectedCount = 0;
            HasHiddenSelection = false;
            return;
        }
        var visibleIds = VisibleResults.Select(v => v.Model.Id).ToHashSet();
        HiddenSelectedCount = _selectedIds.Count(id => !visibleIds.Contains(id));
        HasHiddenSelection = HiddenSelectedCount > 0;
    }

    private void OnItemSelectionChanged(Guid id, bool selected)
    {
        if (selected) _selectedIds.Add(id);
        else _selectedIds.Remove(id);
        SelectedCount = _selectedIds.Count;
        HasSelectedItems = SelectedCount > 0;
        UpdateHiddenSelectionCount();
        AreAllVisibleSelected = VisibleResults.Count > 0 && VisibleResults.All(v => v.IsSelected);
    }

    public IReadOnlyList<RecoveryResult> GetSelectedResults() =>
        _allResults.Where(r => _selectedIds.Contains(r.Id)).ToList();

    public IReadOnlyList<RecoveryResult> GetDisplayedResults() =>
        VisibleResults.Select(r => r.Model).ToList();

    private IRelayCommand<ResultItemViewModel?>? _toggleRevealRowCommand;
    public IRelayCommand<ResultItemViewModel?> ToggleRevealRowCommand => _toggleRevealRowCommand ??= new RelayCommand<ResultItemViewModel?>(ToggleRevealRow);
    public void ToggleRevealRow(ResultItemViewModel? item)
    {
        if (item is null || !item.CanRevealAndCopyFullKey) return;
        if (item.IsKeyRevealed)
        {
            item.IsKeyRevealed = false;
            _revealedIds.Remove(item.Model.Id);
            item.RefreshDisplay();
            if (_revealedIds.Count == 0) _revealTimer.Stop();
            return;
        }

        item.IsKeyRevealed = true;
        _revealedIds.Add(item.Model.Id);
        item.RefreshDisplay();

        _revealTimer.Stop();
        _revealTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(RevealSeconds, 3, 120));
        _revealTimer.Start();
    }

    private IRelayCommand<ResultItemViewModel?>? _copyRowValueCommand;
    public IRelayCommand<ResultItemViewModel?> CopyRowValueCommand => _copyRowValueCommand ??= new RelayCommand<ResultItemViewModel?>(CopyRowValue);
    public void CopyRowValue(ResultItemViewModel? item)
    {
        if (item is null || !item.CanCopyValue) return;
        try
        {
            Clipboard.SetText(item.Model.RecoveredValue);
            _lastCopiedKey = item.Model.RecoveredValue;
            _clipboardTimer.Stop();
            _clipboardTimer.Interval = TimeSpan.FromSeconds(Math.Clamp(ClipboardClearSeconds, 5, 300));
            _clipboardTimer.Start();
            StatusNotification?.Invoke(_isArabic
                ? $"تم نسخ القيمة لـ {item.ProductName}. سيتم مسح الحافظة خلال {ClipboardClearSeconds} ثانية ما لم تتغير."
                : $"Value copied for {item.ProductName}. Clipboard will clear in {ClipboardClearSeconds}s if unchanged.");
        }
        catch (COMException)
        {
            StatusNotification?.Invoke(_isArabic ? "الحافظة مشغولة حاليًا." : "Clipboard is currently busy.");
        }
    }

    private IRelayCommand<ResultItemViewModel?>? _copyRowProductNameCommand;
    public IRelayCommand<ResultItemViewModel?> CopyRowProductNameCommand => _copyRowProductNameCommand ??= new RelayCommand<ResultItemViewModel?>(CopyRowProductName);
    public void CopyRowProductName(ResultItemViewModel? item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.ProductName)) return;
        try
        {
            Clipboard.SetText(item.ProductName);
            StatusNotification?.Invoke(_isArabic ? $"تم نسخ اسم البرنامج: {item.ProductName}" : $"Copied product name: {item.ProductName}");
        }
        catch (COMException) { }
    }

    private IRelayCommand<ResultItemViewModel?>? _copyRowSourceCommand;
    public IRelayCommand<ResultItemViewModel?> CopyRowSourceCommand => _copyRowSourceCommand ??= new RelayCommand<ResultItemViewModel?>(CopyRowSource);
    public void CopyRowSource(ResultItemViewModel? item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.SourceReference)) return;
        try
        {
            Clipboard.SetText(item.SourceReference);
            StatusNotification?.Invoke(_isArabic ? "تم نسخ مسار المصدر." : "Copied source reference.");
        }
        catch (COMException) { }
    }

    private IRelayCommand<ResultItemViewModel?>? _openSourceLocationCommand;
    public IRelayCommand<ResultItemViewModel?> OpenSourceLocationCommand => _openSourceLocationCommand ??= new RelayCommand<ResultItemViewModel?>(OpenSourceLocation);
    public void OpenSourceLocation(ResultItemViewModel? item)
    {
        if (item is null || string.IsNullOrWhiteSpace(item.SourceReference)) return;
        string src = item.SourceReference.Trim();

        try
        {
            if (src.StartsWith("HKEY_CURRENT_USER\\", StringComparison.OrdinalIgnoreCase) ||
                src.StartsWith("HKEY_LOCAL_MACHINE\\", StringComparison.OrdinalIgnoreCase))
            {
                int lastSlash = src.LastIndexOf('\\');
                string keyPath = lastSlash > 0 ? src[..lastSlash] : src;
                using var regeditKey = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Applets\Regedit", writable: true);
                regeditKey?.SetValue("LastKey", $"Computer\\{keyPath}", RegistryValueKind.String);
                Process.Start(new ProcessStartInfo("regedit.exe") { UseShellExecute = true });
                StatusNotification?.Invoke(_isArabic ? "تم فتح محرر السجل على المسار المحدد." : "Opened Registry Editor at target path.");
                return;
            }

            if (File.Exists(src))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{src}\"") { UseShellExecute = true });
                StatusNotification?.Invoke(_isArabic ? "تم فتح موقع الملف." : "Opened file location.");
                return;
            }

            if (Directory.Exists(src))
            {
                Process.Start(new ProcessStartInfo("explorer.exe", $"\"{src}\"") { UseShellExecute = true });
                StatusNotification?.Invoke(_isArabic ? "تم فتح المجلد." : "Opened folder location.");
                return;
            }

            StatusNotification?.Invoke(_isArabic ? "لا يمكن فتح هذا النوع من المصادر مباشرة (WMI / ذاكرة)." : "This source type cannot be opened directly (WMI / in-memory).");
        }
        catch (Exception ex)
        {
            StatusNotification?.Invoke(_isArabic ? $"تعذر فتح موقع المصدر: {ex.Message}" : $"Could not open source location: {ex.Message}");
        }
    }

    private IRelayCommand? _revealSelectedKeyTemporarilyCommand;
    public IRelayCommand RevealSelectedKeyTemporarilyCommand => _revealSelectedKeyTemporarilyCommand ??= new RelayCommand(RevealSelectedKeyTemporarily);
    public void RevealSelectedKeyTemporarily() => ToggleRevealRow(SelectedResult);

    private IRelayCommand? _hideAllRevealedKeysCommand;
    public IRelayCommand HideAllRevealedKeysCommand => _hideAllRevealedKeysCommand ??= new RelayCommand(HideAllRevealedKeys);
    public void HideAllRevealedKeys()
    {
        _revealTimer.Stop();
        _revealedIds.Clear();
        foreach (var item in VisibleResults)
        {
            if (item.IsKeyRevealed)
            {
                item.IsKeyRevealed = false;
                item.RefreshDisplay();
            }
        }
        SelectedResult?.RefreshDisplay();
    }

    private IRelayCommand? _copySelectedFullKeyCommand;
    public IRelayCommand CopySelectedFullKeyCommand => _copySelectedFullKeyCommand ??= new RelayCommand(CopySelectedFullKey);
    public void CopySelectedFullKey() => CopyRowValue(SelectedResult);

    private void TryClearClipboardIfUnchanged()
    {
        _clipboardTimer.Stop();
        if (_lastCopiedKey is null) return;
        try
        {
            if (Clipboard.ContainsText() && string.Equals(Clipboard.GetText(), _lastCopiedKey, StringComparison.Ordinal))
                Clipboard.Clear();
        }
        catch (COMException) { }
        finally { _lastCopiedKey = null; }
    }

    public void Dispose()
    {
        _revealTimer.Stop();
        _clipboardTimer.Stop();
        try { SystemEvents.SessionSwitch -= OnSessionSwitch; } catch { }
    }
}
