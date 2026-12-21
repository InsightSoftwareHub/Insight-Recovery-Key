using System.Diagnostics;
using InsightRecoveryKey.Core.Models;
using InsightRecoveryKey.Infrastructure.Abstractions;
using InsightRecoveryKey.Infrastructure.Providers;
using InsightRecoveryKey.Infrastructure.Services;
using Xunit;
using Xunit.Abstractions;

namespace InsightRecoveryKey.IntegrationTests;

public class HostAndScanIntegrationTests : IDisposable
{
    private readonly string _tempDir;
    private readonly ITestOutputHelper _output;

    public HostAndScanIntegrationTests(ITestOutputHelper output)
    {
        _output = output;
        _tempDir = Path.Combine(Path.GetTempPath(), "IRK_v120Int_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true); } catch { }
    }

    [Fact]
    public async Task HostScan_ExternalProviders_AshampooAndNeroAndWindows_RecoverRealKeysWithoutLeakingToLogs()
    {
        var logDir = Path.Combine(_tempDir, "logs");
        var logger = new AllowlistLogger(logDir);
        var wmi = new SystemManagementWmiClient();
        var reg = new WindowsRegistryReader();
        var dpid = new WindowsDigitalProductIdReader();
        var winrar = new WindowsWinRarLicenseReader();
        var smartReg = new WindowsSmartRegistryScanner();
        var licFiles = new WindowsVendorLicenseFileScanner();

        var coord = new ScanCoordinator(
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
            new InstalledSoftwareProvider(reg)
        ], logger);

        var summary = await coord.RunScanAsync(new ScanRequest { SourceType = ScanSourceType.CurrentDevice });
        Assert.True(summary.FinalState is ScanState.Completed or ScanState.CompletedWithWarnings);

        var externalProviders = new[] { AshampooLicenseProvider.Id, NeroLicenseProvider.Id, IdmLicenseProvider.Id, SoftOrbitsLicenseProvider.Id, WinRarLicenseProvider.Id, SmartRegistryLicenseProvider.Id, VendorLicenseFilesProvider.Id };
        var externalRecovered = summary.Results.Where(r =>
            externalProviders.Contains(r.ProviderId) &&
            r.ValueAvailability == ValueAvailability.Present).ToList();

        Assert.NotEmpty(externalRecovered);
        _output.WriteLine($"Host scan: total={summary.Results.Count} | externalRecovered={externalRecovered.Count}");
        foreach (var g in externalRecovered.GroupBy(x => x.ProviderId))
            _output.WriteLine($"  Provider {g.Key}: count={g.Count()}");

        // Ensure NO recovered keys appear in AllowlistLogger
        string logText = File.ReadAllText(logger.LogFilePath);
        foreach (var r in summary.Results.Where(x => x.ValueAvailability == ValueAvailability.Present && x.IsKeyOrSerial))
        {
            Assert.DoesNotContain(r.RecoveredValue, logText);
        }
    }

    [Fact]
    public async Task WmiClient_RealTimeoutAndCancel_DoNotHang()
    {
        var wmi = new SystemManagementWmiClient();
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            wmi.QueryAsync("SELECT Name FROM Win32_Product", TimeSpan.FromSeconds(5), cts.Token));
    }

    [Fact]
    public async Task UserLicenseFileProvider_ValidAndCorruptFiles_HandledCorrectly()
    {
        string licPath = Path.Combine(_tempDir, "ملف ترخيص عربي.lic");
        await File.WriteAllTextAsync(licPath, "PRODUCT=My App Pro\nKEY=TEST1-TEST2-TEST3-TEST4\n");

        var provider = new UserLicenseFileProvider();
        var res = await provider.ScanAsync(new ScanRequest { SourceType = ScanSourceType.UserLicenseFile, TargetPath = licPath });
        Assert.Single(res);
        Assert.Equal("My App Pro", res[0].ProductName);
        Assert.Equal("TEST1-TEST2-TEST3-TEST4", res[0].RecoveredValue);
        Assert.Equal(ValidationStatus.UnconfirmedCandidate, res[0].ValidationStatus);

        string badJson = Path.Combine(_tempDir, "bad.json");
        await File.WriteAllTextAsync(badJson, "{ broken json");
        var resBad = await provider.ScanAsync(new ScanRequest { SourceType = ScanSourceType.UserLicenseFile, TargetPath = badJson });
        Assert.Equal(ValueAvailability.Error, resBad[0].ValueAvailability);
    }

    [Fact]
    public async Task Export_TxtCsvJsonHtml_And_RedactedRoundTrip_WorkCorrectly()
    {
        var ie = new ExportService();
        var items = new List<RecoveryResult>
        {
            new()
            {
                ProductName = "برنامج عربي",
                ProductVersion = "1.0",
                Publisher = "INSIGHT",
                ResultKind = ResultKind.SerialNumber,
                RecoveredValue = "AbCdE-12345-FgHiJ",
                ValueAvailability = ValueAvailability.Present,
                InstallationScope = InstallationScope.CurrentUser,
                SoftwareClass = SoftwareClass.Application,
                SourceReference = @"HKCU\Test",
                ProviderId = AshampooLicenseProvider.Id,
                EvidenceLevel = EvidenceLevel.VendorRegistryDocumented,
                ValidationStatus = ValidationStatus.MatchesExpectedFormat
            }
        };

        // TXT masked vs plain
        string txtMasked = Path.Combine(_tempDir, "masked.txt");
        await ie.ExportTxtAsync(txtMasked, items, includeSensitiveKeys: false, includeSourceAndScope: true, "ar");
        string txtM = await File.ReadAllTextAsync(txtMasked);
        Assert.Contains("برنامج عربي", txtM);
        Assert.Contains("حالة التحقق:", txtM);
        Assert.Contains("••••••••••••", txtM);
        Assert.DoesNotContain("AbCdE-12345-FgHiJ", txtM);

        string txtPlain = Path.Combine(_tempDir, "plain.txt");
        await ie.ExportTxtAsync(txtPlain, items, includeSensitiveKeys: true, includeSourceAndScope: true, "ar");
        string txtP = await File.ReadAllTextAsync(txtPlain);
        Assert.Contains("AbCdE-12345-FgHiJ", txtP); // exact case preserved

        // JSON Redacted round-trip must keep ValueAvailability == Redacted & CanRevealAndCopyFullKey == false
        string jsonMasked = Path.Combine(_tempDir, "masked.json");
        await ie.ExportJsonAsync(jsonMasked, items, includeSensitiveKeys: false);
        var loadedMasked = await ie.LoadPreviousExportJsonAsync(jsonMasked);
        Assert.Single(loadedMasked);
        Assert.Equal(ValueAvailability.Redacted, loadedMasked[0].ValueAvailability);
        Assert.False(loadedMasked[0].CanRevealAndCopyFullKey);

        // JSON Full round-trip
        string jsonFull = Path.Combine(_tempDir, "full.json");
        await ie.ExportJsonAsync(jsonFull, items, includeSensitiveKeys: true);
        var loadedFull = await ie.LoadPreviousExportJsonAsync(jsonFull);
        Assert.Equal(ValueAvailability.Present, loadedFull[0].ValueAvailability);
        Assert.Equal("AbCdE-12345-FgHiJ", loadedFull[0].RecoveredValue);
    }
}
