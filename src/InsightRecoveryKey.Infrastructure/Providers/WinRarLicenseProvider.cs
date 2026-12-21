using InsightRecoveryKey.Core.Interfaces;
using InsightRecoveryKey.Core.Models;
using InsightRecoveryKey.Core.Services;
using InsightRecoveryKey.Infrastructure.Abstractions;

namespace InsightRecoveryKey.Infrastructure.Providers;

public sealed class WinRarLicenseProvider : IRecoveryProvider
{
    public const string Id = "winrar-license";
    private readonly IWinRarLicenseReader _reader;

    public WinRarLicenseProvider(IWinRarLicenseReader reader)
    {
        _reader = reader;
    }

    public ProviderCapability Capability { get; } = new(
        ProviderId: Id,
        NameAr: "ملف ترخيص WinRAR (rarreg.key)",
        NameEn: "WinRAR License File (rarreg.key)",
        SupportedSources: [ScanSourceType.CurrentDevice, ScanSourceType.InternalDriveFolder, ScanSourceType.ExternalDriveFolder],
        SupportStatus: CapabilitySupportStatus.HostTested,
        OfficialSource: @"%ProgramFiles%\WinRAR\rarreg.key | %APPDATA%\WinRAR\rarreg.key",
        LimitationsAr: "يقرأ ملف rarreg.key الرسمي من مجلد التثبيت أو مجلد محدد قراءة فقط، ولا يكسر حماية أو يولد مفاتيح.",
        LimitationsEn: "Reads official rarreg.key from WinRAR folder or selected folder read-only; does not crack or generate keys.");

    public bool Supports(ScanSourceType sourceType) =>
        sourceType is ScanSourceType.CurrentDevice or ScanSourceType.InternalDriveFolder or ScanSourceType.ExternalDriveFolder;

    public Task<IReadOnlyList<RecoveryResult>> ScanAsync(
        ScanRequest request,
        IProgress<ScanProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (!Supports(request.SourceType))
            return Task.FromResult<IReadOnlyList<RecoveryResult>>([]);

        return Task.Run<IReadOnlyList<RecoveryResult>>(() =>
        {
            progress?.Report(new ScanProgress(Id, "فحص ملف ترخيص WinRAR (rarreg.key)...", "Checking WinRAR license file (rarreg.key)...", 0));
            string? extraFolder = request.SourceType == ScanSourceType.CurrentDevice ? null : request.TargetPath;
            var entries = _reader.ReadKeyFiles(extraFolder);
            var results = new List<RecoveryResult>();

            foreach (var entry in entries)
            {
                ct.ThrowIfCancellationRequested();
                if (entry.ErrorCode is not null)
                {
                    results.Add(new RecoveryResult
                    {
                        ProductName = "WinRAR",
                        Publisher = "win.rar GmbH",
                        ResultKind = ResultKind.SerialNumber,
                        RecoveredValue = string.Empty,
                        ValueAvailability = entry.ErrorCode == "ACCESS_DENIED" ? ValueAvailability.AccessDenied : ValueAvailability.Error,
                        InstallationScope = entry.Scope,
                        SoftwareClass = SoftwareClass.Application,
                        SourceReference = entry.FilePath,
                        AllSources = [entry.FilePath],
                        ProviderId = Id,
                        EvidenceLevel = EvidenceLevel.VendorRegistryDocumented,
                        ValidationStatus = entry.ErrorCode == "ACCESS_DENIED" ? ValidationStatus.AccessDenied : ValidationStatus.Invalid,
                        ErrorCode = entry.ErrorCode,
                        Limitations = entry.ErrorMessage
                    });
                    continue;
                }

                var lines = entry.Content.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries)
                    .Select(l => l.Trim())
                    .ToList();

                if (lines.Count < 4 || !lines[0].Equals("RAR registration data", StringComparison.OrdinalIgnoreCase))
                {
                    results.Add(new RecoveryResult
                    {
                        ProductName = "WinRAR",
                        Publisher = "win.rar GmbH",
                        ResultKind = ResultKind.SerialNumber,
                        RecoveredValue = string.Empty,
                        ValueAvailability = ValueAvailability.NotFound,
                        InstallationScope = entry.Scope,
                        SoftwareClass = SoftwareClass.Application,
                        SourceReference = entry.FilePath,
                        AllSources = [entry.FilePath],
                        ProviderId = Id,
                        EvidenceLevel = EvidenceLevel.VendorRegistryDocumented,
                        ValidationStatus = ValidationStatus.Invalid,
                        ErrorCode = "INVALID_RARREG_FORMAT",
                        Limitations = "ملف rarreg.key لا يطابق الصيغة الرسمية (RAR registration data)."
                    });
                    continue;
                }

                string licensee = lines.Count > 1 ? lines[1] : string.Empty;
                string licenseType = lines.Count > 2 ? lines[2] : string.Empty;
                string keyData = string.Join(" | ", lines.Skip(3));
                var valStatus = LicenseValueValidator.ValidateWinRarKeyData(string.Concat(lines.Skip(3)));

                results.Add(new RecoveryResult
                {
                    ProductName = string.IsNullOrWhiteSpace(licensee) ? "WinRAR" : $"WinRAR ({licensee})",
                    ProductVersion = licenseType,
                    Publisher = "win.rar GmbH",
                    ResultKind = ResultKind.SerialNumber,
                    RecoveredValue = entry.Content.Trim(),
                    ValueAvailability = ValueAvailability.Present,
                    InstallationScope = entry.Scope,
                    SoftwareClass = SoftwareClass.Application,
                    Architecture = entry.FilePath.Contains("Program Files (x86)", StringComparison.OrdinalIgnoreCase) ? "x86" : "x64",
                    InstallLocation = Path.GetDirectoryName(entry.FilePath),
                    SourceReference = entry.FilePath,
                    AllSources = [entry.FilePath],
                    ProviderId = Id,
                    EvidenceLevel = EvidenceLevel.VendorRegistryDocumented,
                    ValidationStatus = valStatus,
                    Limitations = Capability.LimitationsAr
                });
            }

            progress?.Report(new ScanProgress(Id, "اكتمل فحص WinRAR", "WinRAR license check complete", results.Count));
            return results;
        }, ct);
    }
}
