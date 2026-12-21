using InsightRecoveryKey.Core.Interfaces;
using InsightRecoveryKey.Core.Models;
using InsightRecoveryKey.Core.Services;
using InsightRecoveryKey.Infrastructure.Abstractions;

namespace InsightRecoveryKey.Infrastructure.Providers;

public sealed class AshampooLicenseProvider : IRecoveryProvider
{
    public const string Id = "ashampoo-license";
    private readonly IVendorRegistryReader _vendorRegistry;

    public AshampooLicenseProvider(IVendorRegistryReader vendorRegistry)
    {
        _vendorRegistry = vendorRegistry;
    }

    public ProviderCapability Capability { get; } = new(
        ProviderId: Id,
        NameAr: "تراخيص Ashampoo المسجلة",
        NameEn: "Ashampoo Registered Keys",
        SupportedSources: [ScanSourceType.CurrentDevice],
        SupportStatus: CapabilitySupportStatus.HostTested,
        OfficialSource: @"HKCU\SOFTWARE\Ashampoo\<Product>\ash_inet\regKey",
        LimitationsAr: "يقرأ مفاتيح التسجيل النصية المخزنة في ash_inet\regKey فقط، ويرفض القيم غير الصالحة مثل free/true/false.",
        LimitationsEn: "Reads plain registration keys in ash_inet\regKey only; rejects placeholders like free/true/false.");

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
            progress?.Report(new ScanProgress(Id, "فحص مفاتيح Ashampoo المسجلة...", "Checking Ashampoo registered keys...", 0));
            var read = _vendorRegistry.ReadAshampooKeys();
            var grouped = new Dictionary<string, RecoveryResult>(StringComparer.OrdinalIgnoreCase);

            foreach (var entry in read.Entries)
            {
                ct.ThrowIfCancellationRequested();
                string raw = entry.ValueData?.Trim() ?? string.Empty;
                var valStatus = LicenseValueValidator.ValidateAshampooKey(raw);

                if (valStatus == ValidationStatus.Invalid)
                {
                    grouped[$"INV|{entry.ProductName}"] = new RecoveryResult
                    {
                        ProductName = entry.ProductName,
                        Publisher = "Ashampoo GmbH & Co. KG",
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
                        Limitations = "قيمة غير صالحة كمفتاح ترخيص (مثل free أو false أو قيمة قصيرة)."
                    };
                    continue;
                }

                // Group identical keys for the same product while keeping all sources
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
                    Publisher = "Ashampoo GmbH & Co. KG",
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
                    ProductName = "Ashampoo Registry",
                    Publisher = "Ashampoo GmbH & Co. KG",
                    ResultKind = ResultKind.SerialNumber,
                    RecoveredValue = string.Empty,
                    ValueAvailability = ValueAvailability.AccessDenied,
                    InstallationScope = InstallationScope.CurrentUser,
                    SourceReference = @"HKEY_CURRENT_USER\SOFTWARE\Ashampoo",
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
