using InsightRecoveryKey.Core.Interfaces;
using InsightRecoveryKey.Core.Models;
using InsightRecoveryKey.Core.Services;
using InsightRecoveryKey.Infrastructure.Abstractions;

namespace InsightRecoveryKey.Infrastructure.Providers;

public sealed class WindowsOemKeyProvider : IRecoveryProvider
{
    public const string Id = "win-oem-key";
    private readonly IWmiClient _wmi;
    private readonly TimeSpan _timeout;

    public WindowsOemKeyProvider(IWmiClient wmi, TimeSpan? timeout = null)
    {
        _wmi = wmi;
        _timeout = timeout ?? TimeSpan.FromSeconds(10);
    }

    public ProviderCapability Capability { get; } = new(
        ProviderId: Id,
        NameAr: "مفتاح Windows OEM من البرنامج الثابت",
        NameEn: "Windows Firmware OEM Key",
        SupportedSources: [ScanSourceType.CurrentDevice],
        SupportStatus: CapabilitySupportStatus.HostTested,
        OfficialSource: "WMI SoftwareLicensingService.OA3xOriginalProductKey",
        LimitationsAr: "للقراءة فقط. قد يعيد NotFound في الأجهزة غير المصنعة بـ OEM أو الأجهزة الافتراضية، ولا يضمن قابلية النقل لجهاز آخر.",
        LimitationsEn: "Read-only. May return NotFound on non-OEM/retail/VM systems, and does not imply transferability.");

    public bool Supports(ScanSourceType sourceType) => sourceType == ScanSourceType.CurrentDevice;

    public async Task<IReadOnlyList<RecoveryResult>> ScanAsync(
        ScanRequest request,
        IProgress<ScanProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (!Supports(request.SourceType)) return [];
        progress?.Report(new ScanProgress(Id, "فحص مفتاح OEM من البرنامج الثابت...", "Checking firmware OEM key...", 0));

        try
        {
            var rows = await _wmi.QueryAsync("SELECT OA3xOriginalProductKey, Version FROM SoftwareLicensingService", _timeout, ct);
            var row = rows.FirstOrDefault();
            string? key = row?.Properties.TryGetValue("OA3xOriginalProductKey", out var val) == true ? val?.ToString()?.Trim() : null;
            string? svcVersion = row?.Properties.TryGetValue("Version", out var vVal) == true ? vVal?.ToString()?.Trim() : null;

            if (string.IsNullOrWhiteSpace(key))
            {
                return [MakeResult(string.Empty, svcVersion, ValueAvailability.NotFound, ValidationStatus.NotApplicable, null, Capability.LimitationsAr)];
            }

            var valStatus = LicenseValueValidator.ValidateMicrosoftOemKey(key);
            if (valStatus == ValidationStatus.Invalid)
            {
                return [MakeResult(string.Empty, svcVersion, ValueAvailability.NotFound, ValidationStatus.Invalid, null, "Rejected non-key value from WMI.")];
            }

            return [MakeResult(key, svcVersion, ValueAvailability.Present, valStatus, null, Capability.LimitationsAr)];
        }
        catch (UnauthorizedAccessException ex)
        {
            return [MakeResult(string.Empty, null, ValueAvailability.AccessDenied, ValidationStatus.AccessDenied, "ACCESS_DENIED", ex.Message)];
        }
        catch (TimeoutException ex)
        {
            return [MakeResult(string.Empty, null, ValueAvailability.Error, ValidationStatus.NotApplicable, "WMI_TIMEOUT", ex.Message)];
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            bool denied = ex.Message.Contains("Access", StringComparison.OrdinalIgnoreCase);
            return [MakeResult(string.Empty, null, denied ? ValueAvailability.AccessDenied : ValueAvailability.Error, denied ? ValidationStatus.AccessDenied : ValidationStatus.NotApplicable, denied ? "ACCESS_DENIED" : "WMI_ERROR", ex.Message)];
        }
    }

    private static RecoveryResult MakeResult(string key, string? version, ValueAvailability avail, ValidationStatus valStatus, string? err, string? notes) => new()
    {
        ProductName = "Windows Firmware OEM Key",
        ProductVersion = version,
        Publisher = "Microsoft / Device OEM",
        ResultKind = ResultKind.FullProductKey,
        RecoveredValue = key,
        ValueAvailability = avail,
        InstallationScope = InstallationScope.Machine,
        SoftwareClass = SoftwareClass.SystemComponent,
        Architecture = Environment.Is64BitOperatingSystem ? "x64" : "x86",
        SourceReference = "SoftwareLicensingService.OA3xOriginalProductKey",
        AllSources = ["SoftwareLicensingService.OA3xOriginalProductKey"],
        ProviderId = Id,
        EvidenceLevel = EvidenceLevel.FirmwareOem,
        ValidationStatus = valStatus,
        ErrorCode = err,
        Limitations = notes
    };
}
