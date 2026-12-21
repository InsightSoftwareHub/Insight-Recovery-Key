namespace InsightRecoveryKey.Core.Models;

public enum ScanSourceType
{
    CurrentDevice,
    InternalDriveFolder,
    ExternalDriveFolder,
    WindowsFolder,
    RegistryHiveFile,
    UserLicenseFile,
    PreviousExportFile
}

public enum ResultKind
{
    FullProductKey,
    SerialNumber,
    PartialProductKey,
    LicenseInformation,
    HardwareSerial,
    SoftwareInventory
}

public enum KeyCategory
{
    MicrosoftProducts,
    AntivirusAndSecurity,
    PcGames,
    ThirdPartySoftware,
    HardwareAndSystemIds
}

public enum ValueAvailability
{
    Present,
    Redacted,
    NotStored,
    NotFound,
    Unsupported,
    AccessDenied,
    Error
}

public enum InstallationScope
{
    CurrentUser,
    Machine,
    Unknown
}

public enum SoftwareClass
{
    Application,
    SystemComponent,
    Runtime,
    Update,
    Unknown
}

public enum EvidenceLevel
{
    FirmwareOem,
    WindowsLicensingApi,
    VendorRegistryDocumented,
    RegistryUninstall,
    FileMetadata,
    UserSelectedLicenseFile,
    LoadedFromExport
}

public enum ValidationStatus
{
    ReadFromKnownSource,
    MatchesExpectedFormat,
    MatchesIndependentReference,
    UnconfirmedCandidate,
    Invalid,
    Unsupported,
    AccessDenied,
    NotApplicable
}

public enum ScanState
{
    Idle,
    Scanning,
    Completed,
    CompletedWithWarnings,
    Cancelled,
    Failed
}

public enum CapabilitySupportStatus
{
    Implemented,
    FixtureTested,
    HostTested,
    Unsupported,
    Blocked
}
