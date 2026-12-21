using InsightRecoveryKey.Core.Interfaces;
using InsightRecoveryKey.Core.Models;
using InsightRecoveryKey.Core.Services;
using InsightRecoveryKey.Infrastructure.Abstractions;

namespace InsightRecoveryKey.Infrastructure.Providers;

public sealed class SoftOrbitsLicenseProvider : IRecoveryProvider
{
    public const string Id = "softorbits-license";
    private readonly IVendorRegistryReader _vendorRegistry;

    public SoftOrbitsLicenseProvider(IVendorRegistryReader vendorRegistry)
    {
        _vendorRegistry = vendorRegistry;
    }

    public ProviderCapability Capability { get; } = new(
        ProviderId: Id,
        NameAr: "تراخيص SoftOrbits المسجلة",
        NameEn: "SoftOrbits Registered Keys",
        SupportedSources: [ScanSourceType.CurrentDevice],
        SupportStatus: CapabilitySupportStatus.HostTested,
        OfficialSource: @"HKCU\SOFTWARE\SoftOrbits\<Product>\Key | actKey",
        LimitationsAr: "يقرأ مفاتيح التسجيل النصية المخزنة في HKCU\\SOFTWARE\\SoftOrbits فقط.",
        LimitationsEn: "Reads plain registration keys in HKCU\\SOFTWARE\\SoftOrbits only.");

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
            progress?.Report(new ScanProgress(Id, "فحص مفاتيح SoftOrbits المسجلة...", "Checking SoftOrbits registered keys...", 0));
            var read = _vendorRegistry.ReadSoftOrbitsKeys();
            var grouped = new Dictionary<string, RecoveryResult>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in read.Entries)
            {
                ct.ThrowIfCancellationRequested();
                string raw = entry.ValueData?.Trim() ?? string.Empty;
                var valStatus = LicenseValueValidator.ValidateSoftOrbitsKey(raw);

                if (valStatus == ValidationStatus.Invalid)
                    continue;

                string groupKey = $"{entry.ProductName}|{raw}";
                if (grouped.TryGetValue(groupKey, out var existing))
                {
                    if (!existing.AllSources.Contains(entry.RegistryKeyPath, StringComparer.OrdinalIgnoreCase))
                        existing.AllSources.Add(entry.RegistryKeyPath);
                    continue;
                }

                grouped[groupKey] = new RecoveryResult
                {
                    ProductName = $"{entry.ProductName} ({entry.ValueName})",
                    Publisher = "SoftOrbits",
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
                    ProductName = "SoftOrbits Registry",
                    Publisher = "SoftOrbits",
                    ResultKind = ResultKind.SerialNumber,
                    RecoveredValue = string.Empty,
                    ValueAvailability = ValueAvailability.AccessDenied,
                    InstallationScope = InstallationScope.CurrentUser,
                    SoftwareClass = SoftwareClass.Application,
                    SourceReference = @"HKCU\SOFTWARE\SoftOrbits",
                    ProviderId = Id,
                    EvidenceLevel = EvidenceLevel.VendorRegistryDocumented,
                    ValidationStatus = ValidationStatus.AccessDenied,
                    ErrorCode = "ACCESS_DENIED",
                    Limitations = string.Join(" | ", read.Warnings)
                };
            }

            progress?.Report(new ScanProgress(Id, "اكتمل فحص مفاتيح SoftOrbits", "SoftOrbits key check complete", grouped.Count));
            return grouped.Values.ToList();
        }, ct);
    }
}
