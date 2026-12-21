using InsightRecoveryKey.Core.Interfaces;
using InsightRecoveryKey.Core.Models;
using InsightRecoveryKey.Infrastructure.Abstractions;

namespace InsightRecoveryKey.Infrastructure.Providers;

public sealed class HardwareSerialsProvider : IRecoveryProvider
{
    public const string Id = "hardware-serials";
    private readonly IWmiClient _wmi;
    private readonly TimeSpan _timeout;

    public HardwareSerialsProvider(IWmiClient wmi, TimeSpan? timeout = null)
    {
        _wmi = wmi;
        _timeout = timeout ?? TimeSpan.FromSeconds(8);
    }

    public ProviderCapability Capability { get; } = new(
        ProviderId: Id,
        NameAr: "أرقام تسلسل العتاد ومعرفات النظام",
        NameEn: "Hardware Serials & System IDs",
        SupportedSources: [ScanSourceType.CurrentDevice],
        SupportStatus: CapabilitySupportStatus.HostTested,
        OfficialSource: "WMI (Win32_BIOS, Win32_BaseBoard, Win32_Processor, Win32_ComputerSystemProduct, Win32_DiskDrive, Win32_LogicalDisk)",
        LimitationsAr: "يقرأ معرفات العتاد وأرقام تسلسل الأقراص وUUID النظام قراءة فقط.",
        LimitationsEn: "Reads hardware serial numbers, disk IDs, and System UUID read-only via WMI.");

    public bool Supports(ScanSourceType sourceType) => sourceType == ScanSourceType.CurrentDevice;

    public async Task<IReadOnlyList<RecoveryResult>> ScanAsync(
        ScanRequest request,
        IProgress<ScanProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (!Supports(request.SourceType))
            return [];

        progress?.Report(new ScanProgress(Id, "قراءة معرفات العتاد وأرقام التسلسل...", "Reading hardware serials and system IDs...", 0));
        var results = new List<RecoveryResult>();

        await TryQueryAsync("SELECT Manufacturer, SerialNumber, SMBIOSBIOSVersion FROM Win32_BIOS", "BIOS Serial", "Win32_BIOS", rows =>
        {
            foreach (var r in rows)
            {
                string? sn = GetProp(r, "SerialNumber");
                if (IsValidHwVal(sn))
                    results.Add(MakeHw($"BIOS ({GetProp(r, "Manufacturer") ?? "OEM"})", GetProp(r, "SMBIOSBIOSVersion"), GetProp(r, "Manufacturer"), sn!, "Win32_BIOS.SerialNumber"));
            }
        }, ct);

        await TryQueryAsync("SELECT Manufacturer, Product, SerialNumber FROM Win32_BaseBoard", "Motherboard Serial", "Win32_BaseBoard", rows =>
        {
            foreach (var r in rows)
            {
                string? sn = GetProp(r, "SerialNumber");
                if (IsValidHwVal(sn))
                    results.Add(MakeHw($"Motherboard ({GetProp(r, "Product") ?? "BaseBoard"})", null, GetProp(r, "Manufacturer"), sn!, "Win32_BaseBoard.SerialNumber"));
            }
        }, ct);

        await TryQueryAsync("SELECT Name, ProcessorId, Manufacturer FROM Win32_Processor", "CPU Processor ID", "Win32_Processor", rows =>
        {
            foreach (var r in rows)
            {
                string? pid = GetProp(r, "ProcessorId");
                if (IsValidHwVal(pid))
                    results.Add(MakeHw($"CPU ({GetProp(r, "Name") ?? "Processor"})", null, GetProp(r, "Manufacturer"), pid!, "Win32_Processor.ProcessorId"));
            }
        }, ct);

        await TryQueryAsync("SELECT UUID, Vendor, Name FROM Win32_ComputerSystemProduct", "System UUID", "Win32_ComputerSystemProduct", rows =>
        {
            foreach (var r in rows)
            {
                string? uuid = GetProp(r, "UUID");
                if (IsValidHwVal(uuid))
                    results.Add(MakeHw($"System UUID ({GetProp(r, "Name") ?? "PC"})", null, GetProp(r, "Vendor"), uuid!, "Win32_ComputerSystemProduct.UUID"));
            }
        }, ct);

        await TryQueryAsync("SELECT Model, SerialNumber, InterfaceType FROM Win32_DiskDrive", "Disk Drive Serial", "Win32_DiskDrive", rows =>
        {
            foreach (var r in rows)
            {
                string? sn = GetProp(r, "SerialNumber");
                if (IsValidHwVal(sn))
                    results.Add(MakeHw($"Disk ({GetProp(r, "Model") ?? "Drive"})", GetProp(r, "InterfaceType"), null, sn!, "Win32_DiskDrive.SerialNumber"));
            }
        }, ct);

        await TryQueryAsync("SELECT DeviceID, VolumeSerialNumber, FileSystem FROM Win32_LogicalDisk WHERE DriveType=3", "Volume Serial", "Win32_LogicalDisk", rows =>
        {
            foreach (var r in rows)
            {
                string? vsn = GetProp(r, "VolumeSerialNumber");
                if (IsValidHwVal(vsn))
                    results.Add(MakeHw($"Volume {GetProp(r, "DeviceID")}", GetProp(r, "FileSystem"), "Windows Volume", vsn!, $"Win32_LogicalDisk({GetProp(r, "DeviceID")}).VolumeSerialNumber"));
            }
        }, ct);

        progress?.Report(new ScanProgress(Id, "اكتملت قراءة معرفات العتاد", "Hardware serials scan complete", results.Count));
        return results;
    }

    private async Task TryQueryAsync(string wql, string label, string src, Action<IReadOnlyList<WmiRecord>> onRows, CancellationToken ct)
    {
        try
        {
            var rows = await _wmi.QueryAsync(wql, _timeout, ct);
            onRows(rows);
        }
        catch (OperationCanceledException) { throw; }
        catch
        {
            // Non-fatal per WMI class so one unsupported class (e.g. battery on desktop) never blocks others
        }
    }

    private static string? GetProp(WmiRecord r, string key) =>
        r.Properties.TryGetValue(key, out var val) ? val?.ToString()?.Trim() : null;

    private static bool IsValidHwVal(string? val) =>
        !string.IsNullOrWhiteSpace(val) &&
        !val.Equals("To be filled by O.E.M.", StringComparison.OrdinalIgnoreCase) &&
        !val.Equals("Default string", StringComparison.OrdinalIgnoreCase) &&
        !val.Equals("None", StringComparison.OrdinalIgnoreCase);

    private static RecoveryResult MakeHw(string name, string? version, string? publisher, string value, string source) => new()
    {
        ProductName = name,
        ProductVersion = version,
        Publisher = publisher ?? "Hardware / System",
        ResultKind = ResultKind.HardwareSerial,
        Category = KeyCategory.HardwareAndSystemIds,
        RecoveredValue = value,
        ValueAvailability = ValueAvailability.Present,
        InstallationScope = InstallationScope.Machine,
        SoftwareClass = SoftwareClass.SystemComponent,
        Architecture = Environment.Is64BitOperatingSystem ? "x64" : "x86",
        SourceReference = source,
        AllSources = [source],
        ProviderId = Id,
        EvidenceLevel = EvidenceLevel.WindowsLicensingApi,
        ValidationStatus = ValidationStatus.ReadFromKnownSource,
        Limitations = "معرف عتاد/نظام مقروء من WMI (ليس مفتاح ترخيص برنامج)."
    };
}
