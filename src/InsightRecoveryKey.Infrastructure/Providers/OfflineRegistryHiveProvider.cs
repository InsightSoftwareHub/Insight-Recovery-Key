using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using InsightRecoveryKey.Core.Interfaces;
using InsightRecoveryKey.Core.Models;
using InsightRecoveryKey.Core.Services;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace InsightRecoveryKey.Infrastructure.Providers;

[SupportedOSPlatform("windows")]
public sealed class OfflineRegistryHiveProvider : IRecoveryProvider
{
    public const string Id = "offline-registry-hive";

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int RegLoadAppKeyW(string lpFile, out SafeRegistryHandle phkResult, int samDesired, int dwOptions, int reserved);

    private const int KEY_READ = 0x20019;
    private const int REG_PROCESS_APPKEY = 0x00000001;

    public ProviderCapability Capability { get; } = new(
        ProviderId: Id,
        NameAr: "استرداد من مجلد Windows أو ملف سجل (Hive)",
        NameEn: "Windows Folder / Registry Hive Recovery",
        SupportedSources: [ScanSourceType.WindowsFolder, ScanSourceType.RegistryHiveFile],
        SupportStatus: CapabilitySupportStatus.Implemented,
        OfficialSource: @"<Windows>\System32\config\SOFTWARE | User-selected SOFTWARE Hive (RegLoadAppKeyW)",
        LimitationsAr: "يقرأ ملف SOFTWARE Hive غير المتصل قراءة فقط باستخدام RegLoadAppKeyW دون تعديل النظام.",
        LimitationsEn: "Reads offline SOFTWARE registry hive read-only via RegLoadAppKeyW without modifying the system.");

    public bool Supports(ScanSourceType sourceType) =>
        sourceType is ScanSourceType.WindowsFolder or ScanSourceType.RegistryHiveFile;

    public Task<IReadOnlyList<RecoveryResult>> ScanAsync(
        ScanRequest request,
        IProgress<ScanProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (!Supports(request.SourceType))
            return Task.FromResult<IReadOnlyList<RecoveryResult>>([]);

        return Task.Run<IReadOnlyList<RecoveryResult>>(() =>
        {
            var results = new List<RecoveryResult>();
            if (string.IsNullOrWhiteSpace(request.TargetPath))
            {
                results.Add(MakeError("Offline Registry Hive", "TARGET_PATH_MISSING", "يرجى تحديد مجلد Windows أو ملف السجل."));
                return results;
            }

            string hivePath = request.SourceType == ScanSourceType.WindowsFolder
                ? Path.Combine(request.TargetPath, "System32", "config", "SOFTWARE")
                : request.TargetPath;

            if (!File.Exists(hivePath))
            {
                results.Add(MakeError("Offline Registry Hive", "HIVE_NOT_FOUND", $"لم يُعثر على ملف السجل: {hivePath}"));
                return results;
            }

            progress?.Report(new ScanProgress(Id, "تحميل ملف السجل غير المتصل قراءة فقط...", "Loading offline registry hive read-only...", 0));
            int rc = RegLoadAppKeyW(hivePath, out SafeRegistryHandle handle, KEY_READ, REG_PROCESS_APPKEY, 0);
            if (rc != 0 || handle.IsInvalid)
            {
                bool denied = rc == 5; // ERROR_ACCESS_DENIED
                results.Add(new RecoveryResult
                {
                    ProductName = Path.GetFileName(hivePath),
                    ResultKind = ResultKind.LicenseInformation,
                    Category = KeyCategory.MicrosoftProducts,
                    RecoveredValue = string.Empty,
                    ValueAvailability = denied ? ValueAvailability.AccessDenied : ValueAvailability.Error,
                    ValidationStatus = denied ? ValidationStatus.AccessDenied : ValidationStatus.Invalid,
                    SourceReference = hivePath,
                    ProviderId = Id,
                    EvidenceLevel = EvidenceLevel.VendorRegistryDocumented,
                    ErrorCode = denied ? "ACCESS_DENIED" : $"REG_LOAD_ERR_{rc}",
                    Limitations = denied
                        ? "تعذر فتح ملف Hive (يتطلب صلاحيات قراءة للملف أو نسخه لمجلد متاح)."
                        : $"تعذر تحميل ملف السجل (Win32 error {rc})."
                });
                return results;
            }

            using (handle)
            using (var root = RegistryKey.FromHandle(handle))
            {
                ct.ThrowIfCancellationRequested();

                // 1. Offline Windows DigitalProductId
                using (var nt = root.OpenSubKey(@"Microsoft\Windows NT\CurrentVersion", writable: false))
                {
                    if (nt?.GetValue("DigitalProductId") is byte[] dpid && dpid.Length >= 67)
                    {
                        string key = MicrosoftDigitalProductIdProvider.DecodeProductKey(dpid);
                        var vs = LicenseValueValidator.ValidateMicrosoftOemKey(key);
                        if (vs != ValidationStatus.Invalid)
                        {
                            results.Add(new RecoveryResult
                            {
                                ProductName = $"{nt.GetValue("ProductName") ?? "Windows"} (Offline Hive)",
                                ProductVersion = nt.GetValue("DisplayVersion")?.ToString() ?? nt.GetValue("CurrentBuild")?.ToString(),
                                Publisher = "Microsoft Corporation",
                                ResultKind = ResultKind.FullProductKey,
                                Category = KeyCategory.MicrosoftProducts,
                                RecoveredValue = key,
                                ValueAvailability = ValueAvailability.Present,
                                InstallationScope = InstallationScope.Machine,
                                SoftwareClass = SoftwareClass.SystemComponent,
                                SourceReference = $@"{hivePath}\Microsoft\Windows NT\CurrentVersion\DigitalProductId",
                                ProviderId = Id,
                                EvidenceLevel = EvidenceLevel.VendorRegistryDocumented,
                                ValidationStatus = vs,
                                Limitations = "مقروء من ملف SOFTWARE Hive غير متصل."
                            });
                        }
                    }
                }

                // 2. Offline Nero Shared Serials
                foreach (string neroPath in new[] { @"Nero\Shared", @"WOW6432Node\Nero\Shared" })
                {
                    using var shared = root.OpenSubKey(neroPath, writable: false);
                    if (shared is null) continue;
                    foreach (string sub in shared.GetSubKeyNames().Where(s => s.StartsWith("NL", StringComparison.OrdinalIgnoreCase)))
                    {
                        ct.ThrowIfCancellationRequested();
                        using var nl = shared.OpenSubKey(sub, writable: false);
                        if (nl is null) continue;
                        foreach (string vn in nl.GetValueNames().Where(v => v.StartsWith("Serial", StringComparison.OrdinalIgnoreCase)))
                        {
                            string raw = nl.GetValue(vn)?.ToString()?.Trim() ?? string.Empty;
                            var vs = LicenseValueValidator.ValidateNeroSerial(raw);
                            if (vs == ValidationStatus.Invalid) continue;
                            results.Add(new RecoveryResult
                            {
                                ProductName = $"Nero ({sub}) [Offline]",
                                Publisher = "Nero AG",
                                ResultKind = ResultKind.SerialNumber,
                                Category = KeyCategory.ThirdPartySoftware,
                                RecoveredValue = raw,
                                ValueAvailability = ValueAvailability.Present,
                                InstallationScope = InstallationScope.Machine,
                                SoftwareClass = SoftwareClass.Application,
                                SourceReference = $@"{hivePath}\{neroPath}\{sub}\{vn}",
                                ProviderId = Id,
                                EvidenceLevel = EvidenceLevel.VendorRegistryDocumented,
                                ValidationStatus = vs,
                                Limitations = "مقروء من ملف SOFTWARE Hive غير متصل."
                            });
                        }
                    }
                }
            }

            progress?.Report(new ScanProgress(Id, "اكتمل فحص السجل غير المتصل", "Offline hive scan complete", results.Count));
            return results;
        }, ct);
    }

    private static RecoveryResult MakeError(string name, string code, string msg) => new()
    {
        ProductName = name,
        ResultKind = ResultKind.LicenseInformation,
        RecoveredValue = string.Empty,
        ValueAvailability = ValueAvailability.Error,
        ValidationStatus = ValidationStatus.Invalid,
        SourceReference = string.Empty,
        ProviderId = Id,
        EvidenceLevel = EvidenceLevel.VendorRegistryDocumented,
        ErrorCode = code,
        Limitations = msg
    };
}
