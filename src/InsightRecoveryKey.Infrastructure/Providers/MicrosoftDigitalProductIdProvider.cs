using InsightRecoveryKey.Core.Interfaces;
using InsightRecoveryKey.Core.Models;
using InsightRecoveryKey.Core.Services;
using InsightRecoveryKey.Infrastructure.Abstractions;

namespace InsightRecoveryKey.Infrastructure.Providers;

public sealed class MicrosoftDigitalProductIdProvider : IRecoveryProvider
{
    public const string Id = "ms-digital-product-id";
    private readonly IDigitalProductIdReader _reader;

    public MicrosoftDigitalProductIdProvider(IDigitalProductIdReader reader)
    {
        _reader = reader;
    }

    public ProviderCapability Capability { get; } = new(
        ProviderId: Id,
        NameAr: "مفاتيح Microsoft / Office (DigitalProductId)",
        NameEn: "Microsoft & Office Keys (DigitalProductId)",
        SupportedSources: [ScanSourceType.CurrentDevice],
        SupportStatus: CapabilitySupportStatus.HostTested,
        OfficialSource: @"HKLM\SOFTWARE\Microsoft\Windows NT\CurrentVersion\DigitalProductId & Office\Registration",
        LimitationsAr: "يفك ترميز DigitalProductId الموثق لـ Windows وOffice؛ في أنظمة Windows 10/11 الرقمية قد يظهر المفتاح الافتراضي العام.",
        LimitationsEn: "Decodes documented Microsoft DigitalProductId for Windows/Office; digital-licensed Windows 10/11 may store a generic default key.");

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
            progress?.Report(new ScanProgress(Id, "فحص مفاتيح Microsoft وOffice من DigitalProductId...", "Checking Microsoft/Office DigitalProductId...", 0));
            var entries = _reader.ReadEntries(out var warnings, out bool denied);
            var results = new List<RecoveryResult>();

            foreach (var e in entries)
            {
                ct.ThrowIfCancellationRequested();
                string decoded = DecodeProductKey(e.DigitalProductId);
                var valStatus = LicenseValueValidator.ValidateMicrosoftOemKey(decoded);

                results.Add(new RecoveryResult
                {
                    ProductName = $"{e.ProductName} (Registry DigitalProductId)",
                    ProductVersion = e.ProductVersion,
                    Publisher = "Microsoft Corporation",
                    ResultKind = ResultKind.FullProductKey,
                    Category = KeyCategory.MicrosoftProducts,
                    RecoveredValue = valStatus == ValidationStatus.Invalid ? string.Empty : decoded,
                    ValueAvailability = valStatus == ValidationStatus.Invalid ? ValueAvailability.NotFound : ValueAvailability.Present,
                    InstallationScope = InstallationScope.Machine,
                    SoftwareClass = SoftwareClass.SystemComponent,
                    Architecture = e.Architecture,
                    SourceReference = e.RegistryKeyPath,
                    AllSources = [e.RegistryKeyPath],
                    ProviderId = Id,
                    EvidenceLevel = EvidenceLevel.VendorRegistryDocumented,
                    ValidationStatus = valStatus,
                    Limitations = Capability.LimitationsAr
                });
            }

            if (denied)
            {
                results.Add(new RecoveryResult
                {
                    ProductName = "Microsoft DigitalProductId",
                    Publisher = "Microsoft Corporation",
                    ResultKind = ResultKind.FullProductKey,
                    Category = KeyCategory.MicrosoftProducts,
                    RecoveredValue = string.Empty,
                    ValueAvailability = ValueAvailability.AccessDenied,
                    InstallationScope = InstallationScope.Machine,
                    SoftwareClass = SoftwareClass.SystemComponent,
                    SourceReference = @"HKLM\SOFTWARE\Microsoft",
                    ProviderId = Id,
                    EvidenceLevel = EvidenceLevel.VendorRegistryDocumented,
                    ValidationStatus = ValidationStatus.AccessDenied,
                    ErrorCode = "ACCESS_DENIED",
                    Limitations = string.Join(" | ", warnings)
                });
            }

            progress?.Report(new ScanProgress(Id, "اكتمل فحص DigitalProductId", "DigitalProductId check complete", results.Count));
            return results;
        }, ct);
    }

    /// <summary>
    /// Standard documented Microsoft Base24 DigitalProductId decoder (supports legacy and Win8+ v4 format).
    /// </summary>
    public static string DecodeProductKey(byte[] digitalProductId)
    {
        if (digitalProductId is null || digitalProductId.Length < 67)
            return string.Empty;

        const int keyStartIndex = 52;
        const string digits = "BCDFGHJKMPQRTVWXY2346789";

        var buffer = new byte[15];
        Array.Copy(digitalProductId, keyStartIndex, buffer, 0, 15);

        bool isWin8OrUp = ((buffer[14] / 6) & 1) == 1;
        if (isWin8OrUp)
            buffer[14] = (byte)((buffer[14] & 0xF7) | 0x08);

        var decodedChars = new char[25];
        int last = 0;
        for (int i = 24; i >= 0; i--)
        {
            int cur = 0;
            for (int j = 14; j >= 0; j--)
            {
                cur = (cur << 8) | buffer[j];
                buffer[j] = (byte)(cur / 24);
                cur %= 24;
            }
            decodedChars[i] = digits[cur];
            last = cur;
        }

        string raw = new(decodedChars);
        if (isWin8OrUp)
        {
            // Insert 'N' at index 'last' after stripping first placeholder char
            string withoutFirst = raw[1..];
            int insertPos = Math.Clamp(last, 0, withoutFirst.Length);
            raw = withoutFirst.Insert(insertPos, "N");
        }

        return $"{raw[..5]}-{raw[5..10]}-{raw[10..15]}-{raw[15..20]}-{raw[20..25]}";
    }
}
