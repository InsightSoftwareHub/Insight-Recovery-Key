using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using InsightRecoveryKey.Core.Interfaces;
using InsightRecoveryKey.Core.Models;
using InsightRecoveryKey.Infrastructure.Services;

namespace InsightRecoveryKey.App.ViewModels;

public partial class SettingsViewModel : ObservableObject
{
    private readonly ISettingsService _settingsService;
    private readonly LicenseActivationService _licenseService = new();
    private readonly UpdateCheckService _updateService = new();
    public AppSettings Settings { get; }

    private string _language;

    public string Language { get => _language; set => SetProperty(ref _language, value); }
    private string _licenseKeyInput = string.Empty;
    public string LicenseKeyInput { get => _licenseKeyInput; set => SetProperty(ref _licenseKeyInput, value); }
    private string _licenseStatusText = string.Empty;
    public string LicenseStatusText { get => _licenseStatusText; set => SetProperty(ref _licenseStatusText, value); }
    private bool _isLicenseActivated;
    public bool IsLicenseActivated { get => _isLicenseActivated; set => SetProperty(ref _isLicenseActivated, value); }
    private bool _isActivating;
    public bool IsActivating { get => _isActivating; set => SetProperty(ref _isActivating, value); }
    private string _updateStatusText = string.Empty;
    public string UpdateStatusText { get => _updateStatusText; set => SetProperty(ref _updateStatusText, value); }
    private string _updateDownloadUrl = UpdateCheckService.OfficialProductUrl;
    public string UpdateDownloadUrl { get => _updateDownloadUrl; set => SetProperty(ref _updateDownloadUrl, value); }
    private bool _isCheckingUpdates;
    public bool IsCheckingUpdates { get => _isCheckingUpdates; set => SetProperty(ref _isCheckingUpdates, value); }
    public event Action<string>? LanguageChanged;
    public event Action<string>? SettingsSaved;

    public SettingsViewModel(ISettingsService settingsService)
    {
        _settingsService = settingsService;
        Settings = _settingsService.Load();
        _language = string.Equals(Settings.Language, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ar";
        RefreshLicenseStateDisplay();
    }

    private void RefreshLicenseStateDisplay()
    {
        var state = _licenseService.LoadLocalState();
        IsLicenseActivated = string.Equals(state.Status, "Activated", StringComparison.OrdinalIgnoreCase);
        bool ar = Language == "ar";
        LicenseStatusText = IsLicenseActivated
            ? (ar ? $"مفعّل ({state.Plan}) — {state.MaskedKey}" : $"Activated ({state.Plan}) — {state.MaskedKey}")
            : (ar ? "غير مفعّل (التفعيل اختياري عبر Insight License Studio)" : "Not Activated (Optional activation via Insight License Studio)");
    }

    private IRelayCommand<string?>? _switchLanguageCommand;
    public IRelayCommand<string?> SwitchLanguageCommand => _switchLanguageCommand ??= new RelayCommand<string?>(SwitchLanguage);
    public void SwitchLanguage(string? targetLang)
    {
        string next = string.Equals(targetLang, "en", StringComparison.OrdinalIgnoreCase) ? "en" : "ar";
        Language = next;
        Settings.Language = next;
        _settingsService.Save(Settings);
        RefreshLicenseStateDisplay();
        LanguageChanged?.Invoke(next);
    }

    private IRelayCommand? _saveCommand;
    public IRelayCommand SaveCommand => _saveCommand ??= new RelayCommand(Save);
    public void Save()
    {
        Settings.SecretRevealSeconds = Math.Clamp(Settings.SecretRevealSeconds, 3, 120);
        Settings.ClipboardClearSeconds = Math.Clamp(Settings.ClipboardClearSeconds, 5, 300);
        Settings.MaxFolderScanDepth = Math.Clamp(Settings.MaxFolderScanDepth, 1, 12);
        Settings.MaxFolderScanFiles = Math.Clamp(Settings.MaxFolderScanFiles, 10, 50_000);
        _settingsService.Save(Settings);
        SettingsSaved?.Invoke(Language == "ar" ? "تم حفظ الإعدادات." : "Settings saved.");
    }

    private IAsyncRelayCommand? _activateLicenseCommand;
    public IAsyncRelayCommand ActivateLicenseCommand => _activateLicenseCommand ??= new AsyncRelayCommand(ActivateLicenseAsync);
    public async Task ActivateLicenseAsync()
    {
        if (IsActivating) return;
        IsActivating = true;
        try
        {
            var (ok, msgAr, msgEn, _) = await _licenseService.ActivateAsync(LicenseKeyInput);
            RefreshLicenseStateDisplay();
            string msg = Language == "ar" ? msgAr : msgEn;
            if (!ok) LicenseStatusText = msg;
            SettingsSaved?.Invoke(msg);
        }
        finally
        {
            IsActivating = false;
        }
    }

    private IAsyncRelayCommand? _unbindLicenseCommand;
    public IAsyncRelayCommand UnbindLicenseCommand => _unbindLicenseCommand ??= new AsyncRelayCommand(UnbindLicenseAsync);
    public async Task UnbindLicenseAsync()
    {
        if (IsActivating) return;
        IsActivating = true;
        try
        {
            var (_, msgAr, msgEn) = await _licenseService.UnbindDeviceAsync(LicenseKeyInput);
            RefreshLicenseStateDisplay();
            SettingsSaved?.Invoke(Language == "ar" ? msgAr : msgEn);
        }
        finally
        {
            IsActivating = false;
        }
    }

    private IAsyncRelayCommand? _checkForUpdatesCommand;
    public IAsyncRelayCommand CheckForUpdatesCommand => _checkForUpdatesCommand ??= new AsyncRelayCommand(CheckForUpdatesAsync);
    public async Task CheckForUpdatesAsync()
    {
        if (IsCheckingUpdates) return;
        IsCheckingUpdates = true;
        bool ar = Language == "ar";
        UpdateStatusText = ar ? "جاري التحقق من التحديثات عبر software.insight-ye.com..." : "Checking for updates at software.insight-ye.com...";
        try
        {
            var res = await _updateService.CheckForUpdatesAsync();
            UpdateDownloadUrl = res.DownloadUrl;
            UpdateStatusText = ar ? res.MessageAr : res.MessageEn;
            SettingsSaved?.Invoke(UpdateStatusText);
        }
        finally
        {
            IsCheckingUpdates = false;
        }
    }

    private IRelayCommand? _openUpdateWebsiteCommand;
    public IRelayCommand OpenUpdateWebsiteCommand => _openUpdateWebsiteCommand ??= new RelayCommand(OpenUpdateWebsite);
    public void OpenUpdateWebsite()
    {
        try
        {
            Process.Start(new ProcessStartInfo(UpdateDownloadUrl) { UseShellExecute = true });
        }
        catch { }
    }
}
