using System.Text;
using System.Text.Json;
using InsightRecoveryKey.Core.Interfaces;
using InsightRecoveryKey.Core.Models;
using InsightRecoveryKey.Core.Services;

namespace InsightRecoveryKey.Infrastructure.Providers;

public sealed class UserLicenseFileProvider : IRecoveryProvider
{
    public const string Id = "user-license-file";
    public const long MaxLicenseFileBytes = 2 * 1024 * 1024; // 2 MB

    public ProviderCapability Capability { get; } = new(
        ProviderId: Id,
        NameAr: "قراءة ملفات التراخيص المحددة من المستخدم",
        NameEn: "User-Selected License File Reader",
        SupportedSources: [ScanSourceType.UserLicenseFile],
        SupportStatus: CapabilitySupportStatus.FixtureTested,
        OfficialSource: "User-selected .lic / .key / .txt / .json file",
        LimitationsAr: "يقرأ ملفات التراخيص النصية أو JSON التي يحددها المستخدم صراحة فقط دون تخمين أو فك تشفير.",
        LimitationsEn: "Reads explicit user-selected text or JSON license files only, without guessing or decryption.");

    public bool Supports(ScanSourceType sourceType) => sourceType == ScanSourceType.UserLicenseFile;

    public async Task<IReadOnlyList<RecoveryResult>> ScanAsync(
        ScanRequest request,
        IProgress<ScanProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (!Supports(request.SourceType)) return [];
        if (string.IsNullOrWhiteSpace(request.TargetPath) || !File.Exists(request.TargetPath))
        {
            return [MakeError("Selected License File", request.TargetPath ?? string.Empty, ValueAvailability.NotFound, "FILE_NOT_FOUND", "الملف المحدد غير موجود.")];
        }

        var fi = new FileInfo(request.TargetPath);
        if (fi.Length > MaxLicenseFileBytes)
        {
            return [MakeError(fi.Name, request.TargetPath, ValueAvailability.Error, "FILE_TOO_LARGE", "حجم ملف الترخيص يتجاوز الحد المسموح (2 MB).")];
        }

        progress?.Report(new ScanProgress(Id, "قراءة ملف الترخيص المحدد...", "Reading selected license file...", 0));

        try
        {
            string content = await File.ReadAllTextAsync(request.TargetPath, Encoding.UTF8, ct);
            string ext = Path.GetExtension(request.TargetPath).ToLowerInvariant();
            var results = new List<RecoveryResult>();

            if (ext == ".json")
            {
                using var doc = JsonDocument.Parse(content, new JsonDocumentOptions { MaxDepth = 8 });
                if (doc.RootElement.ValueKind == JsonValueKind.Object)
                {
                    string prod = TryGetProp(doc.RootElement, "product", "productName", "name") ?? Path.GetFileNameWithoutExtension(fi.Name);
                    string? key = TryGetProp(doc.RootElement, "licenseKey", "key", "serial", "serialNumber");
                    string? ver = TryGetProp(doc.RootElement, "version");
                    string? pub = TryGetProp(doc.RootElement, "publisher", "vendor");

                    if (!LicenseValueValidator.IsRejectedLiteralOrPath(key))
                    {
                        results.Add(new RecoveryResult
                        {
                            ProductName = prod,
                            ProductVersion = ver,
                            Publisher = pub,
                            ResultKind = ResultKind.SerialNumber,
                            RecoveredValue = key!.Trim(),
                            ValueAvailability = ValueAvailability.Present,
                            InstallationScope = InstallationScope.Unknown,
                            SoftwareClass = SoftwareClass.Application,
                            SourceReference = request.TargetPath,
                            AllSources = [request.TargetPath],
                            ProviderId = Id,
                            EvidenceLevel = EvidenceLevel.UserSelectedLicenseFile,
                            ValidationStatus = ValidationStatus.UnconfirmedCandidate,
                            Limitations = "مستورد من ملف ترخيص يحدده المستخدم (Candidate حتى التحقق من المنتج)."
                        });
                    }
                }
            }
            else
            {
                string prod = Path.GetFileNameWithoutExtension(fi.Name);
                foreach (string rawLine in content.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries))
                {
                    ct.ThrowIfCancellationRequested();
                    string line = rawLine.Trim();
                    if (line.StartsWith('#') || line.StartsWith(';')) continue;

                    int eq = line.IndexOf('=');
                    if (eq <= 0) continue;
                    string k = line[..eq].Trim();
                    string v = line[(eq + 1)..].Trim();

                    if (k.Equals("PRODUCT", StringComparison.OrdinalIgnoreCase) || k.Equals("NAME", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!string.IsNullOrWhiteSpace(v)) prod = v;
                        continue;
                    }

                    if (k.Equals("KEY", StringComparison.OrdinalIgnoreCase) ||
                        k.Equals("SERIAL", StringComparison.OrdinalIgnoreCase) ||
                        k.Equals("LICENSE", StringComparison.OrdinalIgnoreCase) ||
                        k.Equals("LICENSEKEY", StringComparison.OrdinalIgnoreCase))
                    {
                        if (!LicenseValueValidator.IsRejectedLiteralOrPath(v))
                        {
                            results.Add(new RecoveryResult
                            {
                                ProductName = prod,
                                ResultKind = ResultKind.SerialNumber,
                                RecoveredValue = v,
                                ValueAvailability = ValueAvailability.Present,
                                InstallationScope = InstallationScope.Unknown,
                                SoftwareClass = SoftwareClass.Application,
                                SourceReference = request.TargetPath,
                                AllSources = [request.TargetPath],
                                ProviderId = Id,
                                EvidenceLevel = EvidenceLevel.UserSelectedLicenseFile,
                                ValidationStatus = ValidationStatus.UnconfirmedCandidate,
                                Limitations = "مستورد من ملف ترخيص نصي يحدده المستخدم."
                            });
                        }
                    }
                }
            }

            if (results.Count == 0)
            {
                results.Add(MakeError(fi.Name, request.TargetPath, ValueAvailability.NotFound, "NO_VALID_KEY", "لم يُعثر على مفتاح صالح داخل الملف المحدد."));
            }

            return results;
        }
        catch (UnauthorizedAccessException ex)
        {
            return [MakeError(fi.Name, request.TargetPath, ValueAvailability.AccessDenied, "ACCESS_DENIED", ex.Message)];
        }
        catch (Exception ex)
        {
            return [MakeError(fi.Name, request.TargetPath, ValueAvailability.Error, "PARSE_ERROR", ex.Message)];
        }
    }

    private static string? TryGetProp(JsonElement obj, params string[] names)
    {
        foreach (var prop in obj.EnumerateObject())
        {
            if (names.Any(n => prop.Name.Equals(n, StringComparison.OrdinalIgnoreCase)) && prop.Value.ValueKind == JsonValueKind.String)
                return prop.Value.GetString();
        }
        return null;
    }

    private static RecoveryResult MakeError(string name, string path, ValueAvailability avail, string code, string msg) => new()
    {
        ProductName = name,
        ResultKind = ResultKind.SerialNumber,
        RecoveredValue = string.Empty,
        ValueAvailability = avail,
        SourceReference = path,
        ProviderId = Id,
        EvidenceLevel = EvidenceLevel.UserSelectedLicenseFile,
        ValidationStatus = ValidationStatus.NotApplicable,
        ErrorCode = code,
        Limitations = msg
    };
}
