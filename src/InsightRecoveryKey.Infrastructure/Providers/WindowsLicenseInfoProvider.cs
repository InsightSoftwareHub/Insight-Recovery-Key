using InsightRecoveryKey.Core.Interfaces;
using InsightRecoveryKey.Core.Models;
using InsightRecoveryKey.Infrastructure.Abstractions;

namespace InsightRecoveryKey.Infrastructure.Providers;

public sealed class WindowsLicenseInfoProvider : IRecoveryProvider
{
    public const string Id = "win-license-info";
    private const string WindowsAppId = "55c92734-d682-4d71-983e-d6ec3f16059f";
    private readonly IWmiClient _wmi;
    private readonly TimeSpan _timeout;

    public WindowsLicenseInfoProvider(IWmiClient wmi, TimeSpan? timeout = null)
    {
        _wmi = wmi;
        _timeout = timeout ?? TimeSpan.FromSeconds(10);
    }

    public ProviderCapability Capability { get; } = new(
        ProviderId: Id,
        NameAr: "معلومات ترخيص Windows الحالي",
        NameEn: "Current Windows License Info",
        SupportedSources: [ScanSourceType.CurrentDevice],
        SupportStatus: CapabilitySupportStatus.HostTested,
        OfficialSource: "WMI SoftwareLicensingProduct (Windows AppId)",
        LimitationsAr: "يعرض حالة الترخيص وآخر 5 محارف (PartialProductKey) فقط، وليس مفتاحًا كاملًا.",
        LimitationsEn: "Displays license status and 5-character PartialProductKey only; not a full recovered key.");

    public bool Supports(ScanSourceType sourceType) => sourceType == ScanSourceType.CurrentDevice;

    public async Task<IReadOnlyList<RecoveryResult>> ScanAsync(
        ScanRequest request,
        IProgress<ScanProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (!Supports(request.SourceType)) return [];
        progress?.Report(new ScanProgress(Id, "قراءة معلومات ترخيص Windows الحالي...", "Reading current Windows license status...", 0));

        try
        {
            var rows = await _wmi.QueryAsync(
                "SELECT Name, LicenseStatus, PartialProductKey, ProductKeyChannel FROM SoftwareLicensingProduct WHERE PartialProductKey IS NOT NULL",
                _timeout, ct);

            var results = new List<RecoveryResult>();
            foreach (var row in rows)
            {
                string name = GetStr(row, "Name") ?? "Windows License";
                string? channel = GetStr(row, "ProductKeyChannel");
                string? partial = GetStr(row, "PartialProductKey");
                int statusNum = GetInt(row, "LicenseStatus");
                string statusText = MapLicenseStatus(statusNum);

                if (!string.IsNullOrWhiteSpace(partial))
                {
                    results.Add(new RecoveryResult
                    {
                        ProductName = name,
                        ProductVersion = channel,
                        Publisher = "Microsoft",
                        ResultKind = ResultKind.PartialProductKey,
                        RecoveredValue = $"XXXXX-XXXXX-XXXXX-XXXXX-{partial}",
                        ValueAvailability = ValueAvailability.Present,
                        InstallationScope = InstallationScope.Machine,
                        SoftwareClass = SoftwareClass.SystemComponent,
                        Architecture = Environment.Is64BitOperatingSystem ? "x64" : "x86",
                        SourceReference = "SoftwareLicensingProduct.PartialProductKey",
                        AllSources = ["SoftwareLicensingProduct.PartialProductKey"],
                        ProviderId = Id,
                        EvidenceLevel = EvidenceLevel.WindowsLicensingApi,
                        ValidationStatus = ValidationStatus.ReadFromKnownSource,
                        Limitations = Capability.LimitationsAr
                    });
                }

                results.Add(new RecoveryResult
                {
                    ProductName = $"{name} (Status)",
                    ProductVersion = channel,
                    Publisher = "Microsoft",
                    ResultKind = ResultKind.LicenseInformation,
                    RecoveredValue = statusText,
                    ValueAvailability = ValueAvailability.Present,
                    InstallationScope = InstallationScope.Machine,
                    SoftwareClass = SoftwareClass.SystemComponent,
                    Architecture = Environment.Is64BitOperatingSystem ? "x64" : "x86",
                    SourceReference = "SoftwareLicensingProduct.LicenseStatus",
                    AllSources = ["SoftwareLicensingProduct.LicenseStatus"],
                    ProviderId = Id,
                    EvidenceLevel = EvidenceLevel.WindowsLicensingApi,
                    ValidationStatus = ValidationStatus.ReadFromKnownSource,
                    Limitations = "حالة الترخيص الرسمية من نظام Windows / Official Windows license status"
                });
            }

            if (results.Count == 0)
            {
                results.Add(new RecoveryResult
                {
                    ProductName = "Windows License Status",
                    Publisher = "Microsoft",
                    ResultKind = ResultKind.LicenseInformation,
                    RecoveredValue = string.Empty,
                    ValueAvailability = ValueAvailability.NotFound,
                    InstallationScope = InstallationScope.Machine,
                    SoftwareClass = SoftwareClass.SystemComponent,
                    SourceReference = "SoftwareLicensingProduct",
                    ProviderId = Id,
                    EvidenceLevel = EvidenceLevel.WindowsLicensingApi,
                    ValidationStatus = ValidationStatus.NotApplicable,
                    Limitations = "لم يُعثر على ترخيص نشط بمفتاح جزئي."
                });
            }

            return results;
        }
        catch (UnauthorizedAccessException ex)
        {
            return [ErrorResult(ValueAvailability.AccessDenied, "ACCESS_DENIED", ex.Message)];
        }
        catch (TimeoutException ex)
        {
            return [ErrorResult(ValueAvailability.Error, "WMI_TIMEOUT", ex.Message)];
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            return [ErrorResult(ValueAvailability.Error, "WMI_ERROR", ex.Message)];
        }
    }

    public static string MapLicenseStatus(int status) => status switch
    {
        0 => "Unlicensed (غير مرخص)",
        1 => "Licensed (مرخص)",
        2 => "OOBGrace (فترة سماح أولية)",
        3 => "OOTGrace (فترة سماح انتهاء)",
        4 => "NonGenuineGrace (فترة سماح غير أصلية)",
        5 => "Notification (إشعار تفعيل)",
        6 => "ExtendedGrace (فترة سماح ممتدة)",
        _ => $"Unknown ({status})"
    };

    private static string? GetStr(WmiRecord r, string key) =>
        r.Properties.TryGetValue(key, out var v) ? v?.ToString()?.Trim() : null;

    private static int GetInt(WmiRecord r, string key) =>
        r.Properties.TryGetValue(key, out var v) && v is not null ? Convert.ToInt32(v) : -1;

    private static RecoveryResult ErrorResult(ValueAvailability avail, string code, string msg) => new()
    {
        ProductName = "Windows License Info",
        Publisher = "Microsoft",
        ResultKind = ResultKind.LicenseInformation,
        RecoveredValue = string.Empty,
        ValueAvailability = avail,
        InstallationScope = InstallationScope.Machine,
        SoftwareClass = SoftwareClass.SystemComponent,
        SourceReference = "SoftwareLicensingProduct",
        ProviderId = Id,
        EvidenceLevel = EvidenceLevel.WindowsLicensingApi,
        ValidationStatus = ValidationStatus.NotApplicable,
        ErrorCode = code,
        Limitations = msg
    };
}
