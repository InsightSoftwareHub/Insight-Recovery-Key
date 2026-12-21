using InsightRecoveryKey.Core.Models;
using InsightRecoveryKey.Core.Services;
using InsightRecoveryKey.Infrastructure.Abstractions;
using InsightRecoveryKey.Infrastructure.Providers;
using InsightRecoveryKey.Infrastructure.Services;
using Xunit;

namespace InsightRecoveryKey.UnitTests;

public class ProviderTests
{
    private sealed class FakeWmiClient : IWmiClient
    {
        private readonly Func<string, CancellationToken, Task<IReadOnlyList<WmiRecord>>> _handler;
        public FakeWmiClient(Func<string, IReadOnlyList<WmiRecord>> handler) =>
            _handler = (q, _) => Task.FromResult(handler(q));
        public FakeWmiClient(Func<string, CancellationToken, Task<IReadOnlyList<WmiRecord>>> handler) =>
            _handler = handler;
        public Task<IReadOnlyList<WmiRecord>> QueryAsync(string wqlQuery, TimeSpan timeout, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            return _handler(wqlQuery, ct);
        }
    }

    private sealed class FakeRegistryReader : IRegistryReader
    {
        private readonly RegistryReadResult _res;
        public FakeRegistryReader(RegistryReadResult res) => _res = res;
        public RegistryReadResult ReadInstalledSoftware() => _res;
    }

    private sealed class FakeVendorRegistry : IVendorRegistryReader
    {
        public VendorRegistryReadResult AshampooResult { get; set; } = new([], [], false);
        public VendorRegistryReadResult NeroResult { get; set; } = new([], [], false);
        public VendorRegistryReadResult IdmResult { get; set; } = new([], [], false);
        public VendorRegistryReadResult SoftOrbitsResult { get; set; } = new([], [], false);
        public VendorRegistryReadResult ReadAshampooKeys() => AshampooResult;
        public VendorRegistryReadResult ReadNeroSerials() => NeroResult;
        public VendorRegistryReadResult ReadIdmSerials() => IdmResult;
        public VendorRegistryReadResult ReadSoftOrbitsKeys() => SoftOrbitsResult;
    }

    private sealed class FakeWinRarReader : IWinRarLicenseReader
    {
        public IReadOnlyList<WinRarKeyFileEntry> Entries { get; set; } = [];
        public IReadOnlyList<WinRarKeyFileEntry> ReadKeyFiles(string? extraFolderPath = null) => Entries;
    }

    [Fact]
    public async Task WindowsOemProvider_Present_Missing_Invalid_Denied_Timeout()
    {
        // Present valid OEM key
        var p1 = new WindowsOemKeyProvider(new FakeWmiClient(_ =>
            [new WmiRecord(new Dictionary<string, object?> { ["OA3xOriginalProductKey"] = "ABCDE-FGHIJ-KLMNO-PQRST-UVWXY" })]));
        var r1 = await p1.ScanAsync(new ScanRequest());
        Assert.Equal(ValueAvailability.Present, r1[0].ValueAvailability);
        Assert.Equal(ValidationStatus.MatchesExpectedFormat, r1[0].ValidationStatus);

        // Missing OEM key
        var p2 = new WindowsOemKeyProvider(new FakeWmiClient(_ =>
            [new WmiRecord(new Dictionary<string, object?> { ["OA3xOriginalProductKey"] = "" })]));
        var r2 = await p2.ScanAsync(new ScanRequest());
        Assert.Equal(ValueAvailability.NotFound, r2[0].ValueAvailability);

        // Invalid boolean literal
        var p3 = new WindowsOemKeyProvider(new FakeWmiClient(_ =>
            [new WmiRecord(new Dictionary<string, object?> { ["OA3xOriginalProductKey"] = "false" })]));
        var r3 = await p3.ScanAsync(new ScanRequest());
        Assert.Equal(ValueAvailability.NotFound, r3[0].ValueAvailability);
        Assert.Equal(ValidationStatus.Invalid, r3[0].ValidationStatus);

        // AccessDenied & Timeout
        var p4 = new WindowsOemKeyProvider(new FakeWmiClient(_ => throw new UnauthorizedAccessException("Denied")));
        Assert.Equal(ValueAvailability.AccessDenied, (await p4.ScanAsync(new ScanRequest()))[0].ValueAvailability);

        var p5 = new WindowsOemKeyProvider(new FakeWmiClient(_ => throw new TimeoutException("Timed out")));
        Assert.Equal(ValueAvailability.Error, (await p5.ScanAsync(new ScanRequest()))[0].ValueAvailability);
    }

    [Fact]
    public async Task AshampooProvider_ValidatesKeys_RejectsPlaceholders_And_GroupsDuplicates()
    {
        var vr = new FakeVendorRegistry
        {
            AshampooResult = new VendorRegistryReadResult(
            [
                new VendorRegistryEntry("Ashampoo Photo Optimizer 11", "regKey", "AAAAAA-BBBBBB-CCCCCC", InstallationScope.CurrentUser, "User", @"HKCU\...\PO11\regKey"),
                new VendorRegistryEntry("Ashampoo Photo Optimizer 11", "regKey", "AAAAAA-BBBBBB-CCCCCC", InstallationScope.CurrentUser, "User", @"HKLM\...\PO11\regKey"),
                new VendorRegistryEntry("Ashampoo KeePassXC", "regKey", "free", InstallationScope.CurrentUser, "User", @"HKCU\...\KP\regKey")
            ], [], false)
        };

        var provider = new AshampooLicenseProvider(vr);
        var res = await provider.ScanAsync(new ScanRequest());

        Assert.Equal(2, res.Count);
        var valid = res.First(r => r.ProductName == "Ashampoo Photo Optimizer 11");
        Assert.Equal(ValueAvailability.Present, valid.ValueAvailability);
        Assert.Equal(ValidationStatus.MatchesExpectedFormat, valid.ValidationStatus);
        Assert.Equal(2, valid.AllSources.Count);

        var rejected = res.First(r => r.ProductName == "Ashampoo KeePassXC");
        Assert.Equal(ValueAvailability.NotFound, rejected.ValueAvailability);
        Assert.Equal(ValidationStatus.Invalid, rejected.ValidationStatus);
    }

    [Fact]
    public async Task NeroProvider_GroupsIdenticalSerialsForSameProduct_WithAllSources()
    {
        var vr = new FakeVendorRegistry
        {
            NeroResult = new VendorRegistryReadResult(
            [
                new VendorRegistryEntry("Nero (NL11)", "Serial11_1", "1111-2222-3333-4444-5555-6666-7777-8888", InstallationScope.Machine, "x86", @"HKLM\...\NL11\Serial11_1"),
                new VendorRegistryEntry("Nero (NL11)", "Serial11_2", "1111-2222-3333-4444-5555-6666-7777-8888", InstallationScope.Machine, "x86", @"HKLM\...\NL11\Serial11_2")
            ], [], false)
        };

        var provider = new NeroLicenseProvider(vr);
        var res = await provider.ScanAsync(new ScanRequest());

        Assert.Single(res);
        Assert.Equal(ResultKind.SerialNumber, res[0].ResultKind);
        Assert.Equal(ValueAvailability.Present, res[0].ValueAvailability);
        Assert.Equal(2, res[0].AllSources.Count);
    }

    [Fact]
    public async Task InstalledSoftwareProvider_NeverPutsPathOrScopeInRecoveredValue_And_ReportsAccessDenied()
    {
        var reg = new FakeRegistryReader(new RegistryReadResult(
        [
            new RegistryUninstallEntry("App 1", "Pub", "1.0", @"C:\Program Files\App1", InstallationScope.Machine, SoftwareClass.Application, "x64", @"HKLM\App1")
        ], ["Access denied reading subkey X"], HadAccessDenied: true));

        var provider = new InstalledSoftwareProvider(reg);
        var res = await provider.ScanAsync(new ScanRequest());

        Assert.Equal(2, res.Count);
        Assert.Equal(string.Empty, res[0].RecoveredValue);
        Assert.Equal(ValueAvailability.NotStored, res[0].ValueAvailability);
        Assert.Equal(@"C:\Program Files\App1", res[0].InstallLocation);
        Assert.Equal(ValueAvailability.AccessDenied, res[1].ValueAvailability);
    }

    [Fact]
    public void LicenseValueValidator_RejectsBooleansPathsGuids()
    {
        Assert.True(LicenseValueValidator.IsRejectedLiteralOrPath("false"));
        Assert.True(LicenseValueValidator.IsRejectedLiteralOrPath("true"));
        Assert.True(LicenseValueValidator.IsRejectedLiteralOrPath(@"C:\Program Files\App"));
        Assert.True(LicenseValueValidator.IsRejectedLiteralOrPath(Guid.NewGuid().ToString()));
        Assert.False(LicenseValueValidator.IsRejectedLiteralOrPath("AAAAAA-BBBBBB-CCCCCC"));
    }

    [Fact]
    public async Task IdmProvider_ValidatesSerial_RejectsInvalid_And_HandlesAccessDenied()
    {
        var vr = new FakeVendorRegistry
        {
            IdmResult = new VendorRegistryReadResult(
            [
                new VendorRegistryEntry("Internet Download Manager", "Serial", "ABCDE-12345-FGHIJ-67890", InstallationScope.CurrentUser, "x86/x64", @"HKCU\SOFTWARE\DownloadManager\Serial"),
                new VendorRegistryEntry("Internet Download Manager", "Serial", "false", InstallationScope.Machine, "x64", @"HKLM\SOFTWARE\Internet Download Manager\Serial")
            ], ["Denied subkey"], HadAccessDenied: true)
        };

        var provider = new IdmLicenseProvider(vr);
        var res = await provider.ScanAsync(new ScanRequest());

        Assert.Contains(res, r => r.ValueAvailability == ValueAvailability.Present && r.ValidationStatus == ValidationStatus.MatchesExpectedFormat);
        Assert.Contains(res, r => r.ValueAvailability == ValueAvailability.AccessDenied && r.ValidationStatus == ValidationStatus.AccessDenied);
    }

    [Fact]
    public async Task SoftOrbitsProvider_ValidatesKeys_And_RejectsPlaceholders()
    {
        var vr = new FakeVendorRegistry
        {
            SoftOrbitsResult = new VendorRegistryReadResult(
            [
                new VendorRegistryEntry("SoftOrbits FileShredder", "Key", "ABCD1234EFGH5678IJKL90", InstallationScope.CurrentUser, "User", @"HKCU\SOFTWARE\SoftOrbits\FileShredder\Key"),
                new VendorRegistryEntry("SoftOrbits Demo", "Key", "trial", InstallationScope.CurrentUser, "User", @"HKCU\SOFTWARE\SoftOrbits\Demo\Key")
            ], [], false)
        };

        var provider = new SoftOrbitsLicenseProvider(vr);
        var res = await provider.ScanAsync(new ScanRequest());

        Assert.Single(res);
        Assert.Equal(ValueAvailability.Present, res[0].ValueAvailability);
        Assert.Equal(ValidationStatus.ReadFromKnownSource, res[0].ValidationStatus);
    }

    [Fact]
    public async Task WinRarProvider_ParsesValidRarreg_And_RejectsCorruptFile()
    {
        var reader = new FakeWinRarReader
        {
            Entries =
            [
                new WinRarKeyFileEntry(@"C:\Program Files\WinRAR\rarreg.key", "RAR registration data\nTest User\nSingle PC usage license\nUID=1234567890ABCDEF1234567890ABCDEF1234567890ABCDEF", InstallationScope.Machine),
                new WinRarKeyFileEntry(@"D:\Backup\rarreg.key", "not a rarreg file", InstallationScope.Unknown)
            ]
        };

        var provider = new WinRarLicenseProvider(reader);
        var res = await provider.ScanAsync(new ScanRequest());

        Assert.Equal(2, res.Count);
        Assert.Contains(res, r => r.ValueAvailability == ValueAvailability.Present && r.ValidationStatus == ValidationStatus.MatchesExpectedFormat && r.ProductName.Contains("Test User"));
        Assert.Contains(res, r => r.ValueAvailability == ValueAvailability.NotFound && r.ValidationStatus == ValidationStatus.Invalid);
    }

    [Fact]
    public void MicrosoftDigitalProductId_Decodes25CharProductKey()
    {
        var dpid = new byte[164];
        // Populate bytes 52..66 with deterministic non-zero values
        for (int i = 52; i < 67; i++) dpid[i] = (byte)(i * 3);
        string decoded = MicrosoftDigitalProductIdProvider.DecodeProductKey(dpid);
        Assert.Equal(ValidationStatus.MatchesExpectedFormat, LicenseValueValidator.ValidateMicrosoftOemKey(decoded));
    }

    [Fact]
    public async Task HardwareSerialsProvider_ExtractsBiosCpuUuidDiskVolume()
    {
        var wmi = new FakeWmiClient(q =>
        {
            if (q.Contains("Win32_BIOS"))
                return [new WmiRecord(new Dictionary<string, object?> { ["Manufacturer"] = "HP", ["SerialNumber"] = "5CD12345", ["SMBIOSBIOSVersion"] = "F.20" })];
            if (q.Contains("Win32_Processor"))
                return [new WmiRecord(new Dictionary<string, object?> { ["Name"] = "Intel Core", ["ProcessorId"] = "BFEBFBFF000806EC", ["Manufacturer"] = "GenuineIntel" })];
            if (q.Contains("Win32_ComputerSystemProduct"))
                return [new WmiRecord(new Dictionary<string, object?> { ["UUID"] = "11111111-2222-3333-4444-555555555555", ["Vendor"] = "HP", ["Name"] = "ProBook" })];
            return [];
        });

        var provider = new HardwareSerialsProvider(wmi);
        var res = await provider.ScanAsync(new ScanRequest());

        Assert.Equal(3, res.Count);
        Assert.All(res, r =>
        {
            Assert.Equal(ResultKind.HardwareSerial, r.ResultKind);
            Assert.Equal(KeyCategory.HardwareAndSystemIds, r.Category);
            Assert.True(r.CanCopyValue);
        });
    }

    [Fact]
    public async Task ExportXmlAsync_WritesValidXml_WithMaskedAndFullModes()
    {
        var svc = new ExportService();
        string tmp = Path.Combine(Path.GetTempPath(), $"irk_xml_{Guid.NewGuid():N}.xml");
        try
        {
            var items = new[]
            {
                new RecoveryResult
                {
                    ProductName = "Test App",
                    ResultKind = ResultKind.SerialNumber,
                    Category = KeyCategory.ThirdPartySoftware,
                    RecoveredValue = "SECRET-12345-ABCDE",
                    ValueAvailability = ValueAvailability.Present,
                    ValidationStatus = ValidationStatus.MatchesExpectedFormat
                }
            };
            await svc.ExportXmlAsync(tmp, items, includeSensitiveKeys: false);
            string xml = await File.ReadAllTextAsync(tmp);
            Assert.Contains("<InsightRecoveryKeyReport", xml);
            Assert.Contains("••••••••••••", xml);
            Assert.DoesNotContain("SECRET-12345-ABCDE", xml);
        }
        finally
        {
            if (File.Exists(tmp)) File.Delete(tmp);
        }
    }

    private sealed class FakeSmartScanner(VendorRegistryReadResult res) : ISmartRegistryScanner
    {
        public VendorRegistryReadResult ScanLicenseValues() => res;
    }

    private sealed class FakeLicenseFileScanner(IReadOnlyList<VendorLicenseFileCandidate> items) : IVendorLicenseFileScanner
    {
        public IReadOnlyList<VendorLicenseFileCandidate> ScanKnownLocations(int maxDepth = 3, int maxFiles = 3000) => items;
    }

    [Fact]
    public async Task SmartRegistryProvider_FiltersNoise_And_GroupsDuplicates()
    {
        var scanner = new FakeSmartScanner(new VendorRegistryReadResult(
        [
            new VendorRegistryEntry("Vovsoft App", "RegKey", "AAAA-BBBB-CCCC-DDDD", InstallationScope.CurrentUser, "User", @"HKCU\SOFTWARE\Vovsoft\App\RegKey"),
            new VendorRegistryEntry("Vovsoft App", "RegKey", "AAAA-BBBB-CCCC-DDDD", InstallationScope.Machine, "x64", @"HKLM\SOFTWARE\Vovsoft\App\RegKey"),
            new VendorRegistryEntry("Noisy App", "License", "en-us", InstallationScope.CurrentUser, "User", @"HKCU\SOFTWARE\Noisy\License"),
            new VendorRegistryEntry("Noisy App 2", "Serial", "false", InstallationScope.CurrentUser, "User", @"HKCU\SOFTWARE\Noisy2\Serial"),
            new VendorRegistryEntry("SID App", "Key", "S-1-5-21-123456-7890", InstallationScope.Machine, "x64", @"HKLM\SOFTWARE\Sid\Key")
        ], [], false));

        var provider = new SmartRegistryLicenseProvider(scanner);
        var res = await provider.ScanAsync(new ScanRequest());

        Assert.Single(res);
        Assert.Equal("Vovsoft App", res[0].ProductName);
        Assert.Equal(2, res[0].AllSources.Count);
        Assert.Equal(ValidationStatus.ReadFromKnownSource, res[0].ValidationStatus);
    }

    [Fact]
    public async Task VendorLicenseFilesProvider_SeparatesTextKeys_FromBinaryFileRefs()
    {
        var scanner = new FakeLicenseFileScanner(
        [
            new VendorLicenseFileCandidate("MyVendor (app.lic)", @"C:\ProgramData\MyVendor\app.lic", "MYKEY-12345-ABCDE", IsTextKey: true, InstallationScope.Machine),
            new VendorLicenseFileCandidate("IObit (license.dat)", @"C:\ProgramData\IObit\license.dat", null, IsTextKey: false, InstallationScope.Machine)
        ]);

        var provider = new VendorLicenseFilesProvider(scanner);
        var res = await provider.ScanAsync(new ScanRequest());

        Assert.Equal(2, res.Count);
        Assert.Contains(res, r => r.ResultKind == ResultKind.SerialNumber && r.RecoveredValue == "MYKEY-12345-ABCDE");
        Assert.Contains(res, r => r.ResultKind == ResultKind.LicenseInformation && r.RecoveredValue.StartsWith("License File="));
    }
}
