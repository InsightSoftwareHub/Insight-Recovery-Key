namespace InsightRecoveryKey.Core.Models;

public sealed class ScanRequest
{
    public ScanSourceType SourceType { get; set; } = ScanSourceType.CurrentDevice;
    public string? TargetPath { get; set; }
    public List<string> SelectedProviderIds { get; set; } = [];
    public int MaxDepth { get; set; } = 5;
    public int MaxFiles { get; set; } = 5000;
}

public sealed class RecoveryResult
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string ProductName { get; set; } = string.Empty;
    public string? ProductVersion { get; set; }
    public string? Publisher { get; set; }
    public ResultKind ResultKind { get; set; }
    public KeyCategory Category { get; set; } = KeyCategory.ThirdPartySoftware;
    public string RecoveredValue { get; set; } = string.Empty;
    public ValueAvailability ValueAvailability { get; set; } = ValueAvailability.NotFound;
    public InstallationScope InstallationScope { get; set; } = InstallationScope.Unknown;
    public SoftwareClass SoftwareClass { get; set; } = SoftwareClass.Unknown;
    public string Architecture { get; set; } = "Unknown";
    public string? InstallLocation { get; set; }
    public string SourceReference { get; set; } = string.Empty;
    public List<string> AllSources { get; set; } = [];
    public string ProviderId { get; set; } = string.Empty;
    public EvidenceLevel EvidenceLevel { get; set; }
    public ValidationStatus ValidationStatus { get; set; } = ValidationStatus.NotApplicable;
    public string? Limitations { get; set; }
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
    public string? ErrorCode { get; set; }
    public string? ConnectionType { get; set; }
    public bool IsLoadedFromExport { get; set; }

    public bool IsKeyOrSerial => ResultKind is ResultKind.FullProductKey or ResultKind.SerialNumber;

    public bool CanCopyValue =>
        (IsKeyOrSerial || ResultKind == ResultKind.HardwareSerial) &&
        ValueAvailability == ValueAvailability.Present &&
        !string.IsNullOrWhiteSpace(RecoveredValue) &&
        !IsRedactedPlaceholder(RecoveredValue);

    public bool CanRevealAndCopyFullKey =>
        IsKeyOrSerial &&
        ValueAvailability == ValueAvailability.Present &&
        !string.IsNullOrWhiteSpace(RecoveredValue) &&
        !IsRedactedPlaceholder(RecoveredValue);

    public static bool IsRedactedPlaceholder(string? val) =>
        string.IsNullOrWhiteSpace(val) || val.All(c => c == '•' || c == '*');
}

public sealed record ProviderCapability(
    string ProviderId,
    string NameAr,
    string NameEn,
    IReadOnlyList<ScanSourceType> SupportedSources,
    CapabilitySupportStatus SupportStatus,
    string OfficialSource,
    string LimitationsAr,
    string LimitationsEn);

public sealed record ScanProgress(
    string ProviderId,
    string MessageAr,
    string MessageEn,
    int ItemsFoundSoFar);

public sealed record ScanSummary(
    ScanState FinalState,
    IReadOnlyList<RecoveryResult> Results,
    IReadOnlyList<string> Warnings,
    TimeSpan Duration);

public sealed class AppSettings
{
    public string Language { get; set; } = "ar";
    public int SecretRevealSeconds { get; set; } = 10;
    public int ClipboardClearSeconds { get; set; } = 30;
    public int MaxFolderScanDepth { get; set; } = 5;
    public int MaxFolderScanFiles { get; set; } = 5000;
}

public sealed class ExportPackage
{
    public int SchemaVersion { get; set; } = 2;
    public string Product { get; set; } = "Insight Recovery Key";
    public string ProductVersion { get; set; } = "1.4.0-pro-preview";
    public DateTime ExportedAtUtc { get; set; } = DateTime.UtcNow;
    public bool SecretsIncluded { get; set; }
    public List<RecoveryResult> Results { get; set; } = [];
}
