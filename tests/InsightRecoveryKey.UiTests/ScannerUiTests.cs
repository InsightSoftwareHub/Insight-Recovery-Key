using System.Diagnostics;
using System.IO;
using System.Windows;
using InsightRecoveryKey.App.ViewModels;
using InsightRecoveryKey.Core.Models;
using InsightRecoveryKey.Infrastructure.Abstractions;
using InsightRecoveryKey.Infrastructure.Providers;
using InsightRecoveryKey.Infrastructure.Services;
using Xunit;
using Xunit.Abstractions;

namespace InsightRecoveryKey.UiTests;

public class ScannerUiTests : IDisposable
{
    private readonly string _tempDir;
    private readonly ITestOutputHelper _output;

    public ScannerUiTests(ITestOutputHelper output)
    {
        _output = output;
        _tempDir = Path.Combine(Path.GetTempPath(), "IRK_v120UiTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        try { if (Directory.Exists(_tempDir)) Directory.Delete(_tempDir, true); } catch { }
    }

    private sealed class FakeWmi : IWmiClient
    {
        public Task<IReadOnlyList<WmiRecord>> QueryAsync(string wqlQuery, TimeSpan timeout, CancellationToken ct = default)
        {
            if (wqlQuery.Contains("SoftwareLicensingService"))
            {
                return Task.FromResult<IReadOnlyList<WmiRecord>>(
                [
                    new WmiRecord(new Dictionary<string, object?> { ["OA3xOriginalProductKey"] = "TEST1-TEST2-TEST3-TEST4-TEST5" })
                ]);
            }
            return Task.FromResult<IReadOnlyList<WmiRecord>>(
            [
                new WmiRecord(new Dictionary<string, object?> { ["Name"] = "Windows Pro", ["LicenseStatus"] = 1, ["PartialProductKey"] = "TEST5" })
            ]);
        }
    }

    private sealed class FakeReg : IRegistryReader, IVendorRegistryReader
    {
        public RegistryReadResult ReadInstalledSoftware() => new(
        [
            new RegistryUninstallEntry("Sample App", "Vendor", "1.0", @"C:\Sample", InstallationScope.Machine, SoftwareClass.Application, "x64", "HKLM")
        ], [], false);

        public VendorRegistryReadResult ReadAshampooKeys() => new(
        [
            new VendorRegistryEntry("Ashampoo Optimizer", "regKey", "AAAAAA-BBBBBB-CCCCCC", InstallationScope.CurrentUser, "User", @"HKCU\Ashampoo")
        ], [], false);

        public VendorRegistryReadResult ReadNeroSerials() => new([], [], false);
        public VendorRegistryReadResult ReadIdmSerials() => new([], [], false);
        public VendorRegistryReadResult ReadSoftOrbitsKeys() => new([], [], false);
    }

    [Fact]
    public async Task ScanViewModel_PreservesSelectionAcrossFilters_And_SeparatesCounters()
    {
        var logger = new AllowlistLogger(Path.Combine(_tempDir, "logs"));
        var wmi = new FakeWmi();
        var reg = new FakeReg();

        var coord = new ScanCoordinator(
        [
            new WindowsOemKeyProvider(wmi),
            new WindowsLicenseInfoProvider(wmi),
            new AshampooLicenseProvider(reg),
            new NeroLicenseProvider(reg),
            new InstalledSoftwareProvider(reg)
        ], logger);

        var exportSvc = new ExportService();
        var resultsVm = new ResultsViewModel();
        var settingsVm = new SettingsViewModel(new SettingsService(Path.Combine(_tempDir, "settings.json")));
        using var scanVm = new ScanViewModel(coord, exportSvc, resultsVm, settingsVm);

        await scanVm.RunScanAsync();
        Assert.Equal(ScanState.Completed, scanVm.ScanState);
        Assert.Equal(1, resultsVm.FullKeysCount);
        Assert.Equal(1, resultsVm.SerialNumbersCount);
        Assert.Equal(2, resultsVm.PartialResultsCount);
        Assert.Equal(1, resultsVm.NoKeyAppsCount);

        // Select Ashampoo item in KeysAndSerials tab
        var ashItem = resultsVm.VisibleResults.First(r => r.ProductName == "Ashampoo Optimizer");
        ashItem.IsSelected = true;
        Assert.Equal(1, resultsVm.SelectedCount);

        // Filter search so Ashampoo disappears, then clear search -> selection must be preserved!
        resultsVm.SearchText = "Windows";
        Assert.DoesNotContain(resultsVm.VisibleResults, r => r.ProductName == "Ashampoo Optimizer");
        Assert.True(resultsVm.HasHiddenSelection);
        Assert.Equal(1, resultsVm.HiddenSelectedCount);
        resultsVm.SearchText = string.Empty;
        Assert.False(resultsVm.HasHiddenSelection);

        // Per-row Eye reveal: select row 1, toggle eye on row 2 -> ONLY row 2 reveals!
        Assert.True(resultsVm.VisibleResults.Count >= 2);
        var row1 = resultsVm.VisibleResults[0];
        var row2 = resultsVm.VisibleResults[1];
        resultsVm.SelectedResult = row1;
        resultsVm.ToggleRevealRow(row2);
        Assert.False(row1.IsKeyRevealed);
        Assert.True(row2.IsKeyRevealed);
        Assert.NotEqual("••••••••••••", row2.MaskedOrPlainValue);
        resultsVm.HideAllRevealedKeys();
        Assert.False(row2.IsKeyRevealed);
        var ashAgain = resultsVm.VisibleResults.First(r => r.ProductName == "Ashampoo Optimizer");
        Assert.True(ashAgain.IsSelected);
        Assert.Single(resultsVm.GetSelectedResults());

        // Language switch
        settingsVm.SwitchLanguage("en");
        Assert.Equal(FlowDirection.LeftToRight, scanVm.WindowFlowDirection);
        Assert.Equal("Matches Format", ashAgain.ValidationDisplay);
    }

    [Fact]
    public void ResultsViewModel_UiObservableCollection_5000And10000_FilterBenchmark()
    {
        foreach (int count in new[] { 5000, 10000 })
        {
            var items = Enumerable.Range(0, count).Select(i => new RecoveryResult
            {
                ProductName = $"Product {i}",
                Publisher = $"Pub {i % 15}",
                ResultKind = ResultKind.SoftwareInventory,
                ValueAvailability = ValueAvailability.NotStored,
                InstallationScope = InstallationScope.Machine,
                SoftwareClass = SoftwareClass.Application,
                SourceReference = $"HKLM\\{i}"
            }).ToList();

            using var vm = new ResultsViewModel();
            vm.ActiveSection = NavSection.SoftwareInventory;
            vm.SetResults(items);

            var times = new List<double>();
            for (int iter = 0; iter < 20; iter++)
            {
                var sw = Stopwatch.StartNew();
                vm.SearchText = $"Product {count - 10 - iter}";
                sw.Stop();
                times.Add(sw.Elapsed.TotalMilliseconds);
                Assert.NotEmpty(vm.VisibleResults);
            }
            times.Sort();
            double p95 = times[(int)(times.Count * 0.95) - 1];
            _output.WriteLine($"UI ObservableCollection Filter Count={count} | p95={p95:F2}ms");
            Assert.True(p95 < 150.0);
        }
    }
}
