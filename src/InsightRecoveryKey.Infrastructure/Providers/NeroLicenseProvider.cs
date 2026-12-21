using InsightRecoveryKey.Core.Interfaces;
using InsightRecoveryKey.Core.Models;
using InsightRecoveryKey.Core.Services;
using InsightRecoveryKey.Infrastructure.Abstractions;

namespace InsightRecoveryKey.Infrastructure.Providers;

public sealed class NeroLicenseProvider : IRecoveryProvider
{
    public const string Id = "nero-serial";
    private readonly IVendorRegistryReader _vendorRegistry;

    public NeroLicenseProvider(IVendorRegistryReader vendorRegistry)
    {
        _vendorRegistry = vendorRegistry;
    }

    public ProviderCapability Capability { get; } = new(
        ProviderId: Id,
        NameAr: "سيريالات Nero المسجلة",
        NameEn: "Nero Registered Serials",
        SupportedSources: [ScanSourceType.CurrentDevice],
        SupportStatus: CapabilitySupportStatus.HostTested,
        OfficialSource: @"HKLM\SOFTWARE\[WOW6432Node\]Nero\Shared\NL*\Serial*",
        LimitationsAr: "يقرأ السيريالات المخزنة في مفاتيح Nero Shared\\NL* ويجمع النسخ المتطابقة لنفس المنتج مع الاحتفاظ بكل مصادرها.",
        LimitationsEn: "Reads serials in Nero Shared\\NL* and groups identical keys for the same product while preserving all sources.");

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
            progress?.Report(new ScanProgress(Id, "فحص سيريالات Nero المسجلة...", "Checking Nero registered serials...", 0));
            var read = _vendorRegistry.ReadNeroSerials();
            var grouped = new Dictionary<string, RecoveryResult>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in read.Entries)
            {
                ct.ThrowIfCancellationRequested();
                string raw = entry.ValueData?.Trim() ?? string.Empty;
                var valStatus = LicenseValueValidator.ValidateNeroSerial(raw);

                if (valStatus == ValidationStatus.Invalid)
                    continue;

                // Group identical serials for the same Nero NL* product while preserving all sources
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
                    Publisher = "Nero AG",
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
                    ProductName = "Nero Shared Registry",
                    Publisher = "Nero AG",
                    ResultKind = ResultKind.SerialNumber,
                    RecoveredValue = string.Empty,
                    ValueAvailability = ValueAvailability.AccessDenied,
                    InstallationScope = InstallationScope.Machine,
                    SourceReference = @"HKEY_LOCAL_MACHINE\SOFTWARE\Nero\Shared",
                    ProviderId = Id,
                    EvidenceLevel = EvidenceLevel.VendorRegistryDocumented,
                    ErrorCode = "ACCESS_DENIED",
                    Limitations = string.Join(" | ", read.Warnings)
                };
            }

            return (IReadOnlyList<RecoveryResult>)grouped.Values.ToList();
        }, ct);
    }
}
