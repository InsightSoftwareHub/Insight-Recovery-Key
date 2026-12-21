using InsightRecoveryKey.Core.Interfaces;
using InsightRecoveryKey.Core.Models;
using InsightRecoveryKey.Core.Services;
using InsightRecoveryKey.Infrastructure.Abstractions;

namespace InsightRecoveryKey.Infrastructure.Providers;

public sealed class IdmLicenseProvider : IRecoveryProvider
{
    public const string Id = "idm-license";
    private readonly IVendorRegistryReader _vendorRegistry;

    public IdmLicenseProvider(IVendorRegistryReader vendorRegistry)
    {
        _vendorRegistry = vendorRegistry;
    }

    public ProviderCapability Capability { get; } = new(
        ProviderId: Id,
        NameAr: "ترخيص Internet Download Manager",
        NameEn: "Internet Download Manager Serial",
        SupportedSources: [ScanSourceType.CurrentDevice],
        SupportStatus: CapabilitySupportStatus.HostTested,
        OfficialSource: @"HKCU\SOFTWARE\DownloadManager\Serial | HKLM\SOFTWARE\Internet Download Manager\Serial",
        LimitationsAr: "يقرأ رقم التسلسل المسجل في سجل Tonec IDM قراءة فقط، ويرفض القيم غير الصالحة.",
        LimitationsEn: "Reads registered serial from Tonec IDM registry keys read-only; rejects invalid values.");

    public bool Supports(ScanSourceType sourceType) => sourceType == ScanSourceType.CurrentDevice;

    public Task<IReadOnlyList<RecoveryResult>> ScanAsync(
        ScanRequest request,
        IProgress<ScanProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (!Supports(request.SourceType))
            return Task.FromResult<IReadOnlyList<RecoveryResult>>([]);

        return Task.Run<IReadOnlyList<RecoveryResult>>(() =>
        {
            progress?.Report(new ScanProgress(Id, "فحص ترخيص Internet Download Manager...", "Checking Internet Download Manager serial...", 0));
            var read = _vendorRegistry.ReadIdmSerials();
            var grouped = new Dictionary<string, RecoveryResult>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in read.Entries)
            {
                ct.ThrowIfCancellationRequested();
                string raw = entry.ValueData?.Trim() ?? string.Empty;
                var valStatus = LicenseValueValidator.ValidateIdmSerial(raw);

                if (valStatus == ValidationStatus.Invalid)
                {
                    grouped[$"INV|{entry.ProductName}"] = new RecoveryResult
                    {
                        ProductName = entry.ProductName,
                        Publisher = "Tonec Inc.",
                        ResultKind = ResultKind.SerialNumber,
                        RecoveredValue = string.Empty,
                        ValueAvailability = ValueAvailability.NotFound,
                        InstallationScope = entry.Scope,
                        SoftwareClass = SoftwareClass.Application,
                        Architecture = entry.Architecture,
                        SourceReference = entry.RegistryKeyPath,
                        AllSources = [entry.RegistryKeyPath],
                        ProviderId = Id,
                        EvidenceLevel = EvidenceLevel.VendorRegistryDocumented,
                        ValidationStatus = ValidationStatus.Invalid,
                        Limitations = "قيمة غير صالحة كسيريال IDM."
                    };
                    continue;
                }

                string groupKey = $"{entry.ProductName}|{raw}";
                if (grouped.TryGetValue(groupKey, out var existing))
                {
                    if (!existing.AllSources.Contains(entry.RegistryKeyPath, StringComparer.OrdinalIgnoreCase))
                        existing.AllSources.Add(entry.RegistryKeyPath);
                    continue;
                }

                grouped[groupKey] = new RecoveryResult
                {
                    ProductName = entry.ProductName,
                    Publisher = "Tonec Inc.",
                    ResultKind = ResultKind.SerialNumber,
                    RecoveredValue = raw,
                    ValueAvailability = ValueAvailability.Present,
                    InstallationScope = entry.Scope,
                    SoftwareClass = SoftwareClass.Application,
                    Architecture = entry.Architecture,
                    SourceReference = entry.RegistryKeyPath,
                    AllSources = [entry.RegistryKeyPath],
                    ProviderId = Id,
                    EvidenceLevel = EvidenceLevel.VendorRegistryDocumented,
                    ValidationStatus = valStatus,
                    Limitations = Capability.LimitationsAr
                };
            }

            if (read.HadAccessDenied)
            {
                grouped["ERR|ACCESS"] = new RecoveryResult
                {
                    ProductName = "Internet Download Manager",
                    Publisher = "Tonec Inc.",
                    ResultKind = ResultKind.SerialNumber,
                    RecoveredValue = string.Empty,
                    ValueAvailability = ValueAvailability.AccessDenied,
                    InstallationScope = InstallationScope.Machine,
                    SoftwareClass = SoftwareClass.Application,
                    SourceReference = @"HKCU\SOFTWARE\DownloadManager",
                    ProviderId = Id,
                    EvidenceLevel = EvidenceLevel.VendorRegistryDocumented,
                    ValidationStatus = ValidationStatus.AccessDenied,
                    ErrorCode = "ACCESS_DENIED",
                    Limitations = string.Join(" | ", read.Warnings)
                };
            }

            progress?.Report(new ScanProgress(Id, "اكتمل فحص ترخيص IDM", "IDM serial check complete", grouped.Count));
            return grouped.Values.ToList();
        }, ct);
    }
}
