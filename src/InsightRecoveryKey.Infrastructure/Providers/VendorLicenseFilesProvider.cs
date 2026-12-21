using InsightRecoveryKey.Core.Interfaces;
using InsightRecoveryKey.Core.Models;
using InsightRecoveryKey.Infrastructure.Abstractions;

namespace InsightRecoveryKey.Infrastructure.Providers;

public sealed class VendorLicenseFilesProvider : IRecoveryProvider
{
    public const string Id = "vendor-license-files";
    private readonly IVendorLicenseFileScanner _scanner;

    public VendorLicenseFilesProvider(IVendorLicenseFileScanner scanner)
    {
        _scanner = scanner;
    }

    public ProviderCapability Capability { get; } = new(
        ProviderId: Id,
        NameAr: "ملفات التراخيص الموثقة",
        NameEn: "Vendor License Files",
        SupportedSources: [ScanSourceType.CurrentDevice],
        SupportStatus: CapabilitySupportStatus.HostTested,
        OfficialSource: @"%ProgramData%, %AppData%, %LocalAppData% (license.dat, *.lic, passport.userinfo, pcta.bin)",
        LimitationsAr: "يكتشف ملفات التراخيص المحلية قراءة فقط، ويستخرج المفاتيح النصية الواضحة أو يعرض مسار ملف الترخيص دون فك تشفير.",
        LimitationsEn: "Discovers local vendor license files read-only; extracts plain-text keys or reports license file path without decryption.");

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
            progress?.Report(new ScanProgress(Id, "فحص مجلدات ملفات التراخيص المحلية...", "Scanning local vendor license files...", 0));
            var candidates = _scanner.ScanKnownLocations();
            var results = new List<RecoveryResult>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var c in candidates)
            {
                ct.ThrowIfCancellationRequested();
                if (!seen.Add(c.FilePath)) continue;

                if (c.IsTextKey && !string.IsNullOrWhiteSpace(c.ExtractedValue))
                {
                    results.Add(new RecoveryResult
                    {
                        ProductName = c.ProductName,
                        Publisher = c.ProductName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(),
                        ResultKind = ResultKind.SerialNumber,
                        RecoveredValue = c.ExtractedValue!,
                        ValueAvailability = ValueAvailability.Present,
                        InstallationScope = c.Scope,
                        SoftwareClass = SoftwareClass.Application,
                        SourceReference = c.FilePath,
                        AllSources = [c.FilePath],
                        ProviderId = Id,
                        EvidenceLevel = EvidenceLevel.FileMetadata,
                        ValidationStatus = ValidationStatus.UnconfirmedCandidate,
                        Limitations = "مفتاح نصي مستخرج من ملف ترخيص محلي."
                    });
                }
                else
                {
                    results.Add(new RecoveryResult
                    {
                        ProductName = c.ProductName,
                        Publisher = c.ProductName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(),
                        ResultKind = ResultKind.LicenseInformation,
                        RecoveredValue = $"License File={c.FilePath}",
                        ValueAvailability = ValueAvailability.Present,
                        InstallationScope = c.Scope,
                        SoftwareClass = SoftwareClass.Application,
                        SourceReference = c.FilePath,
                        AllSources = [c.FilePath],
                        ProviderId = Id,
                        EvidenceLevel = EvidenceLevel.FileMetadata,
                        ValidationStatus = ValidationStatus.ReadFromKnownSource,
                        Limitations = "مرجع ملف ترخيص مكتشف (ملف ثنائي أو محمي؛ لم يُفك تشفيره)."
                    });
                }
            }

            progress?.Report(new ScanProgress(Id, "اكتمل فحص ملفات التراخيص", "Vendor license files scan complete", results.Count));
            return results;
        }, ct);
    }
}
