using InsightRecoveryKey.Core.Models;

namespace InsightRecoveryKey.Core.Interfaces;

public interface IRecoveryProvider
{
    ProviderCapability Capability { get; }
    bool Supports(ScanSourceType sourceType);
    Task<IReadOnlyList<RecoveryResult>> ScanAsync(
        ScanRequest request,
        IProgress<ScanProgress>? progress = null,
        CancellationToken ct = default);
}

public interface IScanCoordinator
{
    IReadOnlyList<ProviderCapability> GetAllCapabilities();
    IReadOnlyList<ProviderCapability> GetCapabilitiesForSource(ScanSourceType sourceType);
    Task<ScanSummary> RunScanAsync(
        ScanRequest request,
        IProgress<ScanProgress>? progress = null,
        CancellationToken ct = default);
}

public interface IExportService
{
    Task ExportTxtAsync(string filePath, IEnumerable<RecoveryResult> results, bool includeSensitiveKeys, bool includeSourceAndScope, string language, CancellationToken ct = default);
    Task ExportCsvAsync(string filePath, IEnumerable<RecoveryResult> results, bool includeSensitiveKeys, CancellationToken ct = default);
    Task ExportJsonAsync(string filePath, IEnumerable<RecoveryResult> results, bool includeSensitiveKeys, CancellationToken ct = default);
    Task ExportXmlAsync(string filePath, IEnumerable<RecoveryResult> results, bool includeSensitiveKeys, CancellationToken ct = default);
    Task ExportHtmlReportAsync(string filePath, IEnumerable<RecoveryResult> results, bool includeSensitiveKeys, string language, CancellationToken ct = default);
    Task<IReadOnlyList<RecoveryResult>> LoadPreviousExportJsonAsync(string filePath, CancellationToken ct = default);
}

public interface ISettingsService
{
    AppSettings Load();
    void Save(AppSettings settings);
}
