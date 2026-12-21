using InsightRecoveryKey.Core.Interfaces;
using InsightRecoveryKey.Core.Models;
using InsightRecoveryKey.Core.Services;
using InsightRecoveryKey.Infrastructure.Abstractions;

namespace InsightRecoveryKey.Infrastructure.Providers;

public sealed class SmartRegistryLicenseProvider : IRecoveryProvider
{
    public const string Id = "smart-registry-scan";
    private readonly ISmartRegistryScanner _scanner;

    public SmartRegistryLicenseProvider(ISmartRegistryScanner scanner)
    {
        _scanner = scanner;
    }

    public ProviderCapability Capability { get; } = new(
        ProviderId: Id,
        NameAr: "المسح الذكي لمفاتيح السجل",
        NameEn: "Smart Registry License Scan",
        SupportedSources: [ScanSourceType.CurrentDevice],
        SupportStatus: CapabilitySupportStatus.HostTested,
        OfficialSource: @"HKCU\SOFTWARE\* & HKLM\SOFTWARE\* (64/32-bit, Read-Only)",
        LimitationsAr: "يفحص قيم التراخيص الشائعة (Serial, LicenseKey, RegKey, RegCode, ActivationCode...) مع رفض القيم الوهمية والضوضاء.",
        LimitationsEn: "Scans common license value names (Serial, LicenseKey, RegKey, RegCode, ActivationCode...) while filtering placeholders and noise.");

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
            progress?.Report(new ScanProgress(Id, "المسح الذكي لسجل التراخيص...", "Running smart registry license scan...", 0));
            var read = _scanner.ScanLicenseValues();
            var grouped = new Dictionary<string, RecoveryResult>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in read.Entries)
            {
                ct.ThrowIfCancellationRequested();
                string raw = entry.ValueData?.Trim() ?? string.Empty;
                bool isHex = raw.StartsWith("[hex]", StringComparison.OrdinalIgnoreCase);

                if (!isHex && LicenseValueValidator.IsRejectedLiteralOrPath(raw))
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
                    ProductName = entry.ProductName,
                    Publisher = entry.ProductName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(),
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
                    ValidationStatus = isHex ? ValidationStatus.UnconfirmedCandidate : ValidationStatus.ReadFromKnownSource,
                    Limitations = isHex
                        ? "قيمة ثنائية (Hex) مقروءة من حقل ترخيص في السجل — مرشح غير مؤكد."
                        : "مقروء من حقل ترخيص معروف في السجل (المسح الذكي)."
                };
            }

            if (read.HadAccessDenied && read.Warnings.Count > 0)
            {
                grouped["ERR|ACCESS"] = new RecoveryResult
                {
                    ProductName = "Smart Registry Scan (Partial Access Denied)",
                    ResultKind = ResultKind.LicenseInformation,
                    RecoveredValue = string.Empty,
                    ValueAvailability = ValueAvailability.AccessDenied,
                    InstallationScope = InstallationScope.Machine,
                    SoftwareClass = SoftwareClass.SystemComponent,
                    SourceReference = @"HKLM\SOFTWARE",
                    ProviderId = Id,
                    EvidenceLevel = EvidenceLevel.VendorRegistryDocumented,
                    ValidationStatus = ValidationStatus.AccessDenied,
                    ErrorCode = "PARTIAL_ACCESS_DENIED",
                    Limitations = string.Join(" | ", read.Warnings.Take(5))
                };
            }

            progress?.Report(new ScanProgress(Id, "اكتمل المسح الذكي للسجل", "Smart registry license scan complete", grouped.Count));
            return grouped.Values.ToList();
        }, ct);
    }
}
