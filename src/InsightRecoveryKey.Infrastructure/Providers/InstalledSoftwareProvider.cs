using InsightRecoveryKey.Core.Interfaces;
using InsightRecoveryKey.Core.Models;
using InsightRecoveryKey.Infrastructure.Abstractions;

namespace InsightRecoveryKey.Infrastructure.Providers;

public sealed class InstalledSoftwareProvider : IRecoveryProvider
{
    public const string Id = "installed-software";
    private readonly IRegistryReader _registry;

    public InstalledSoftwareProvider(IRegistryReader registry)
    {
        _registry = registry;
    }

    public ProviderCapability Capability { get; } = new(
        ProviderId: Id,
        NameAr: "جرد البرامج المثبتة",
        NameEn: "Installed Software Inventory",
        SupportedSources: [ScanSourceType.CurrentDevice],
        SupportStatus: CapabilitySupportStatus.HostTested,
        OfficialSource: "Windows Uninstall Registry Keys (HKLM/HKCU 32/64-bit)",
        LimitationsAr: "جرد للبرامج المثبتة فقط (لا يعني استرداد مفاتيح تراخيصها). لا يستخدم Win32_Product.",
        LimitationsEn: "Software inventory only (does not recover license keys). Does not use Win32_Product.");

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
            progress?.Report(new ScanProgress(Id, "جرد البرامج المثبتة من مفاتيح التثبيت...", "Inventorying installed software from registry...", 0));
            var readResult = _registry.ReadInstalledSoftware();
            var results = new List<RecoveryResult>(readResult.Entries.Count);
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var e in readResult.Entries)
            {
                ct.ThrowIfCancellationRequested();
                string dedupKey = $"{e.DisplayName}|{e.DisplayVersion}|{e.Scope}|{e.Architecture}";
                if (!seen.Add(dedupKey)) continue;

                // Never store InstallLocation or Scope in RecoveredValue!
                results.Add(new RecoveryResult
                {
                    ProductName = e.DisplayName,
                    ProductVersion = e.DisplayVersion,
                    Publisher = e.Publisher,
                    ResultKind = ResultKind.SoftwareInventory,
                    RecoveredValue = string.Empty,
                    ValueAvailability = ValueAvailability.NotStored,
                    InstallationScope = e.Scope,
                    SoftwareClass = e.SoftwareClass,
                    Architecture = e.Architecture,
                    InstallLocation = e.InstallLocation,
                    SourceReference = e.RegistryKeyPath,
                    AllSources = [e.RegistryKeyPath],
                    ProviderId = Id,
                    EvidenceLevel = EvidenceLevel.RegistryUninstall,
                    ValidationStatus = ValidationStatus.NotApplicable,
                    Limitations = "جرد برامج مثبتة فقط — لا يتضمن مفتاح ترخيص"
                });
            }

            if (readResult.HadAccessDenied || readResult.Warnings.Count > 0)
            {
                results.Add(new RecoveryResult
                {
                    ProductName = "Registry Read Diagnostic",
                    ResultKind = ResultKind.SoftwareInventory,
                    RecoveredValue = string.Empty,
                    ValueAvailability = readResult.HadAccessDenied ? ValueAvailability.AccessDenied : ValueAvailability.Error,
                    InstallationScope = InstallationScope.Unknown,
                    SoftwareClass = SoftwareClass.SystemComponent,
                    SourceReference = "Uninstall Registry",
                    ProviderId = Id,
                    EvidenceLevel = EvidenceLevel.RegistryUninstall,
                    ValidationStatus = ValidationStatus.NotApplicable,
                    ErrorCode = readResult.HadAccessDenied ? "PARTIAL_ACCESS_DENIED" : "REGISTRY_WARNING",
                    Limitations = string.Join(" | ", readResult.Warnings.Take(5))
                });
            }

            progress?.Report(new ScanProgress(Id, "اكتمل جرد البرامج المثبتة", "Installed software inventory complete", results.Count));
            return results;
        }, ct);
    }
}
