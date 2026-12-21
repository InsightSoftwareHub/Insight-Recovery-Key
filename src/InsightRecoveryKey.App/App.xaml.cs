using System.IO;
using System.Windows;
using InsightRecoveryKey.App.ViewModels;
using InsightRecoveryKey.Core.Models;
using InsightRecoveryKey.Infrastructure.Abstractions;
using InsightRecoveryKey.Infrastructure.Providers;
using InsightRecoveryKey.Infrastructure.Services;

namespace InsightRecoveryKey.App;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        var wmi = new SystemManagementWmiClient();
        var reg = new WindowsRegistryReader();
        var dpid = new WindowsDigitalProductIdReader();
        var winrar = new WindowsWinRarLicenseReader();
        var smartReg = new WindowsSmartRegistryScanner();
        var licFiles = new WindowsVendorLicenseFileScanner();
        var drive = new WindowsDriveInspector();
        var logger = new AllowlistLogger();

        var coordinator = new ScanCoordinator(
        [
            new WindowsOemKeyProvider(wmi),
            new MicrosoftDigitalProductIdProvider(dpid),
            new WindowsLicenseInfoProvider(wmi),
            new AshampooLicenseProvider(reg),
            new NeroLicenseProvider(reg),
            new IdmLicenseProvider(reg),
            new SoftOrbitsLicenseProvider(reg),
            new WinRarLicenseProvider(winrar),
            new SmartRegistryLicenseProvider(smartReg),
            new VendorLicenseFilesProvider(licFiles),
            new HardwareSerialsProvider(wmi),
            new OfflineRegistryHiveProvider(),
            new UserLicenseFileProvider(),
            new InstalledSoftwareProvider(reg),
            new PortableFolderInventoryProvider(drive)
        ], logger);

        var exportSvc = new ExportService();
        var settingsSvc = new SettingsService();

        // Command-Line Automation mode: InsightRecoveryKey.exe <report_file.[html|csv|xml|json|txt]>
        if (e.Args.Length >= 1 && !string.IsNullOrWhiteSpace(e.Args[0]))
        {
            int exitCode = await RunCliExportAsync(e.Args[0], coordinator, exportSvc, settingsSvc);
            Shutdown(exitCode);
            return;
        }

        var resultsVm = new ResultsViewModel();
        var settingsVm = new SettingsViewModel(settingsSvc);
        var scanVm = new ScanViewModel(coordinator, exportSvc, resultsVm, settingsVm);

        var win = new MainWindow(scanVm, exportSvc);
        MainWindow = win;
        win.Show();
    }

    private static async Task<int> RunCliExportAsync(string outPath, ScanCoordinator coordinator, ExportService exportSvc, SettingsService settingsSvc)
    {
        try
        {
            var settings = settingsSvc.Load();
            var summary = await coordinator.RunScanAsync(new ScanRequest { SourceType = ScanSourceType.CurrentDevice });
            string ext = Path.GetExtension(outPath).ToLowerInvariant();
            switch (ext)
            {
                case ".csv":
                    await exportSvc.ExportCsvAsync(outPath, summary.Results, includeSensitiveKeys: true);
                    break;
                case ".xml":
                    await exportSvc.ExportXmlAsync(outPath, summary.Results, includeSensitiveKeys: true);
                    break;
                case ".json":
                    await exportSvc.ExportJsonAsync(outPath, summary.Results, includeSensitiveKeys: true);
                    break;
                case ".txt":
                    await exportSvc.ExportTxtAsync(outPath, summary.Results, includeSensitiveKeys: true, includeSourceAndScope: true, settings.Language);
                    break;
                default:
                    await exportSvc.ExportHtmlReportAsync(outPath, summary.Results, includeSensitiveKeys: true, settings.Language);
                    break;
            }
            return 0;
        }
        catch
        {
            return 1;
        }
    }

    public static void ApplyLanguageDictionary(string language)
    {
        var dictPath = string.Equals(language, "en", StringComparison.OrdinalIgnoreCase)
            ? "Resources/Strings.en.xaml"
            : "Resources/Strings.ar.xaml";

        if (Current?.Resources?.MergedDictionaries is { Count: >= 2 } merged)
        {
            merged[1] = new ResourceDictionary { Source = new Uri(dictPath, UriKind.Relative) };
        }
    }
}
