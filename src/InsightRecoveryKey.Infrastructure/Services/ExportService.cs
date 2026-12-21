using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using InsightRecoveryKey.Core.Interfaces;
using InsightRecoveryKey.Core.Models;

namespace InsightRecoveryKey.Infrastructure.Services;

public sealed class ExportService : IExportService
{
    public const long MaxLoadFileBytes = 32 * 1024 * 1024;
    public const int MaxLoadResults = 50_000;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        MaxDepth = 16,
        Converters = { new ValidationStatusCompatConverter(), new JsonStringEnumConverter() }
    };

    private sealed class ValidationStatusCompatConverter : JsonConverter<ValidationStatus>
    {
        public override ValidationStatus Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.Number && reader.TryGetInt32(out int num) && Enum.IsDefined(typeof(ValidationStatus), num))
                return (ValidationStatus)num;

            string? s = reader.GetString();
            if (string.IsNullOrWhiteSpace(s)) return ValidationStatus.NotApplicable;
            if (Enum.TryParse<ValidationStatus>(s, ignoreCase: true, out var parsed)) return parsed;
            return s.ToLowerInvariant() switch
            {
                "confirmed" => ValidationStatus.MatchesExpectedFormat,
                "candidate" => ValidationStatus.UnconfirmedCandidate,
                "invalidrejected" => ValidationStatus.Invalid,
                _ => ValidationStatus.NotApplicable
            };
        }

        public override void Write(Utf8JsonWriter writer, ValidationStatus value, JsonSerializerOptions options)
            => writer.WriteStringValue(value.ToString());
    }

    public async Task ExportTxtAsync(string filePath, IEnumerable<RecoveryResult> results, bool includeSensitiveKeys, bool includeSourceAndScope, string language, CancellationToken ct = default)
    {
        EnsureParentDir(filePath);
        bool isAr = string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase);
        var sb = new StringBuilder();
        sb.AppendLine(isAr ? "=== تقرير تصدير Insight Recovery Key v1.3.0-rc1 ===" : "=== Insight Recovery Key v1.3.0-rc1 Export ===");
        sb.AppendLine(isAr
            ? $"التاريخ: {DateTime.Now:yyyy-MM-dd HH:mm} | المفاتيح الكاملة: {(includeSensitiveKeys ? "مضمنة" : "مخفية")}"
            : $"Date: {DateTime.Now:yyyy-MM-dd HH:mm} | Full Keys: {(includeSensitiveKeys ? "Included" : "Masked")}");
        sb.AppendLine(new string('-', 60));

        foreach (var r in results)
        {
            ct.ThrowIfCancellationRequested();
            string val = FormatExportValue(r, includeSensitiveKeys, isAr);
            string kindStr = FormatResultKind(r.ResultKind, isAr);
            string valStatusStr = FormatValidationStatus(r.ValidationStatus, r.ValueAvailability, isAr);
            sb.AppendLine($"{(isAr ? "البرنامج" : "Product")}: {r.ProductName}");
            sb.AppendLine($"{(isAr ? "الإصدار" : "Version")}: {(string.IsNullOrWhiteSpace(r.ProductVersion) ? "—" : r.ProductVersion)}");
            sb.AppendLine($"{(isAr ? "نوع القيمة" : "Kind")}: {kindStr}");
            sb.AppendLine($"{(isAr ? "القيمة" : "Value")}: {val}");
            sb.AppendLine($"{(isAr ? "حالة التحقق" : "Validation")}: {valStatusStr}");
            if (includeSourceAndScope)
            {
                sb.AppendLine($"{(isAr ? "النطاق" : "Scope")}: {r.InstallationScope}");
                sb.AppendLine($"{(isAr ? "المصدر" : "Source")}: {r.SourceReference}");
            }
            sb.AppendLine(new string('-', 40));
        }

        await AtomicWriteTextAsync(filePath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), ct);
    }

    public async Task ExportCsvAsync(string filePath, IEnumerable<RecoveryResult> results, bool includeSensitiveKeys, CancellationToken ct = default)
    {
        EnsureParentDir(filePath);
        var sb = new StringBuilder();
        sb.AppendLine("Id,ProductName,ProductVersion,Publisher,ResultKind,RecoveredValue,ValueAvailability,InstallationScope,SoftwareClass,Architecture,InstallLocation,SourceReference,ProviderId,EvidenceLevel,ValidationStatus,Limitations,TimestampUtc");

        foreach (var r in results)
        {
            ct.ThrowIfCancellationRequested();
            string val = FormatExportValue(r, includeSensitiveKeys, isAr: false);
            sb.Append(CsvEscapeSafe(r.Id.ToString())).Append(',')
              .Append(CsvEscapeSafe(r.ProductName)).Append(',')
              .Append(CsvEscapeSafe(r.ProductVersion ?? string.Empty)).Append(',')
              .Append(CsvEscapeSafe(r.Publisher ?? string.Empty)).Append(',')
              .Append(CsvEscapeSafe(r.ResultKind.ToString())).Append(',')
              .Append(CsvEscapeSafe(val)).Append(',')
              .Append(CsvEscapeSafe(r.ValueAvailability.ToString())).Append(',')
              .Append(CsvEscapeSafe(r.InstallationScope.ToString())).Append(',')
              .Append(CsvEscapeSafe(r.SoftwareClass.ToString())).Append(',')
              .Append(CsvEscapeSafe(r.Architecture)).Append(',')
              .Append(CsvEscapeSafe(r.InstallLocation ?? string.Empty)).Append(',')
              .Append(CsvEscapeSafe(r.SourceReference)).Append(',')
              .Append(CsvEscapeSafe(r.ProviderId)).Append(',')
              .Append(CsvEscapeSafe(r.EvidenceLevel.ToString())).Append(',')
              .Append(CsvEscapeSafe(r.ValidationStatus.ToString())).Append(',')
              .Append(CsvEscapeSafe(r.Limitations ?? string.Empty)).Append(',')
              .Append(CsvEscapeSafe(r.TimestampUtc.ToString("O")))
              .AppendLine();
        }

        await AtomicWriteTextAsync(filePath, sb.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), ct);
    }

    public async Task ExportJsonAsync(string filePath, IEnumerable<RecoveryResult> results, bool includeSensitiveKeys, CancellationToken ct = default)
    {
        EnsureParentDir(filePath);
        var exportItems = results.Select(r =>
        {
            bool masked = r.IsKeyOrSerial && r.ValueAvailability == ValueAvailability.Present && !includeSensitiveKeys;
            return new RecoveryResult
            {
                Id = r.Id,
                ProductName = r.ProductName,
                ProductVersion = r.ProductVersion,
                Publisher = r.Publisher,
                ResultKind = r.ResultKind,
                RecoveredValue = masked ? "••••••••••••" : r.RecoveredValue,
                ValueAvailability = masked ? ValueAvailability.Redacted : r.ValueAvailability,
                InstallationScope = r.InstallationScope,
                SoftwareClass = r.SoftwareClass,
                Architecture = r.Architecture,
                InstallLocation = r.InstallLocation,
                SourceReference = r.SourceReference,
                AllSources = [.. r.AllSources],
                ProviderId = r.ProviderId,
                EvidenceLevel = r.EvidenceLevel,
                ValidationStatus = r.ValidationStatus,
                Limitations = r.Limitations,
                TimestampUtc = r.TimestampUtc,
                ErrorCode = r.ErrorCode,
                ConnectionType = r.ConnectionType,
                IsLoadedFromExport = r.IsLoadedFromExport
            };
        }).ToList();

        var pkg = new ExportPackage
        {
            SchemaVersion = 2,
            Product = "Insight Recovery Key",
            ProductVersion = "1.3.0-rc1",
            ExportedAtUtc = DateTime.UtcNow,
            SecretsIncluded = includeSensitiveKeys,
            Results = exportItems
        };

        string json = JsonSerializer.Serialize(pkg, JsonOptions);
        await AtomicWriteTextAsync(filePath, json, Encoding.UTF8, ct);
    }

    public async Task<IReadOnlyList<RecoveryResult>> LoadPreviousExportJsonAsync(string filePath, CancellationToken ct = default)
    {
        var fi = new FileInfo(filePath);
        if (!fi.Exists) throw new FileNotFoundException("Export file not found.", filePath);
        if (fi.Length > MaxLoadFileBytes) throw new InvalidDataException("Export file exceeds 32 MB limit.");

        string json = await File.ReadAllTextAsync(filePath, Encoding.UTF8, ct);
        var pkg = JsonSerializer.Deserialize<ExportPackage>(json, JsonOptions)
            ?? throw new InvalidDataException("Invalid export package JSON.");

        if (pkg.SchemaVersion != 2)
            throw new NotSupportedException($"Unsupported export schema version: {pkg.SchemaVersion}. Expected schema v2.");

        if (pkg.Results is null)
            throw new InvalidDataException("Export results array is missing.");

        if (pkg.Results.Count > MaxLoadResults)
            throw new InvalidDataException($"Export file exceeds maximum allowed results ({MaxLoadResults}).");

        foreach (var r in pkg.Results)
        {
            if (string.IsNullOrWhiteSpace(r.ProductName))
                throw new InvalidDataException("Invalid record in export: ProductName is required.");

            r.IsLoadedFromExport = true;
            r.EvidenceLevel = EvidenceLevel.LoadedFromExport;
            // Enforce Redacted availability if secrets were masked or placeholder dots exist
            if (!pkg.SecretsIncluded || r.ValueAvailability == ValueAvailability.Redacted || RecoveryResult.IsRedactedPlaceholder(r.RecoveredValue))
            {
                if (r.IsKeyOrSerial && (r.ValueAvailability == ValueAvailability.Present || r.ValueAvailability == ValueAvailability.Redacted))
                {
                    r.ValueAvailability = ValueAvailability.Redacted;
                    r.RecoveredValue = "••••••••••••";
                }
            }
        }
        return pkg.Results;
    }

    public async Task ExportHtmlReportAsync(string filePath, IEnumerable<RecoveryResult> results, bool includeSensitiveKeys, string language, CancellationToken ct = default)
    {
        EnsureParentDir(filePath);
        bool isAr = string.Equals(language, "ar", StringComparison.OrdinalIgnoreCase);
        string dir = isAr ? "rtl" : "ltr";
        string lang = isAr ? "ar" : "en";
        string title = isAr ? "تقرير Insight Recovery Key" : "Insight Recovery Key Report";
        string sub = isAr
            ? $"تاريخ التصدير: {DateTime.Now:yyyy-MM-dd HH:mm} | المفاتيح الكاملة: {(includeSensitiveKeys ? "مضمنة بتأكيد المستخدم" : "مخفية افتراضيًا")}"
            : $"Exported: {DateTime.Now:yyyy-MM-dd HH:mm} | Full Keys: {(includeSensitiveKeys ? "Included (User Confirmed)" : "Masked by Default")}";

        var sb = new StringBuilder();
        sb.AppendLine($"<!DOCTYPE html><html lang=\"{lang}\" dir=\"{dir}\"><head><meta charset=\"UTF-8\">");
        sb.AppendLine($"<title>{WebUtility.HtmlEncode(title)}</title>");
        sb.AppendLine("<style>body{font-family:'Segoe UI',Tahoma,sans-serif;margin:24px;color:#0f172a;}h1{color:#0e2338;margin-bottom:4px;}p{color:#475569;margin-top:0;}table{width:100%;border-collapse:collapse;margin-top:16px;font-size:13px;}th,td{border:1px solid #cbd5e1;padding:8px;text-align:start;}th{background:#f1f5f9;}code{direction:ltr;unicode-bidi:embed;}@media print{body{margin:8px;}}</style>");
        sb.AppendLine("</head><body>");
        sb.AppendLine($"<h1>{WebUtility.HtmlEncode(title)}</h1>");
        sb.AppendLine($"<p>{WebUtility.HtmlEncode(sub)}</p>");
        sb.AppendLine("<table><thead><tr>");
        sb.AppendLine(isAr
            ? "<th>البرنامج</th><th>الفئة</th><th>الإصدار</th><th>نوع القيمة</th><th>القيمة</th><th>المصدر</th><th>الحالة</th>"
            : "<th>Product</th><th>Category</th><th>Version</th><th>Kind</th><th>Value</th><th>Source</th><th>Status</th>");
        sb.AppendLine("</tr></thead><tbody>");

        foreach (var r in results)
        {
            ct.ThrowIfCancellationRequested();
            string val = FormatExportValue(r, includeSensitiveKeys, isAr);
            string catColor = r.Category switch
            {
                KeyCategory.MicrosoftProducts => "#0284C7",
                KeyCategory.AntivirusAndSecurity => "#D97706",
                KeyCategory.PcGames => "#7C3AED",
                KeyCategory.HardwareAndSystemIds => "#15803D",
                _ => "#BE185D"
            };
            sb.Append("<tr>")
              .Append($"<td>{WebUtility.HtmlEncode(r.ProductName)}</td>")
              .Append($"<td><span style=\"color:{catColor};font-weight:bold\">{WebUtility.HtmlEncode(r.Category.ToString())}</span></td>")
              .Append($"<td>{WebUtility.HtmlEncode(r.ProductVersion ?? "")}</td>")
              .Append($"<td>{WebUtility.HtmlEncode(r.ResultKind.ToString())}</td>")
              .Append($"<td><code>{WebUtility.HtmlEncode(val)}</code></td>")
              .Append($"<td>{WebUtility.HtmlEncode(r.SourceReference)}</td>")
              .Append($"<td>{WebUtility.HtmlEncode(r.ValueAvailability.ToString())}</td>")
              .AppendLine("</tr>");
        }

        sb.AppendLine("</tbody></table></body></html>");
        await AtomicWriteTextAsync(filePath, sb.ToString(), Encoding.UTF8, ct);
    }

    public async Task ExportXmlAsync(string filePath, IEnumerable<RecoveryResult> results, bool includeSensitiveKeys, CancellationToken ct = default)
    {
        EnsureParentDir(filePath);
        var doc = new System.Xml.Linq.XDocument(
            new System.Xml.Linq.XDeclaration("1.0", "utf-8", "yes"),
            new System.Xml.Linq.XElement("InsightRecoveryKeyReport",
                new System.Xml.Linq.XAttribute("version", "1.4.0-pro-preview"),
                new System.Xml.Linq.XAttribute("exportedAtUtc", DateTime.UtcNow.ToString("O")),
                new System.Xml.Linq.XAttribute("secretsIncluded", includeSensitiveKeys),
                results.Select(r =>
                {
                    ct.ThrowIfCancellationRequested();
                    string val = FormatExportValue(r, includeSensitiveKeys, isAr: false);
                    return new System.Xml.Linq.XElement("RecoveryItem",
                        new System.Xml.Linq.XElement("Id", r.Id),
                        new System.Xml.Linq.XElement("ProductName", r.ProductName),
                        new System.Xml.Linq.XElement("ProductVersion", r.ProductVersion ?? string.Empty),
                        new System.Xml.Linq.XElement("Publisher", r.Publisher ?? string.Empty),
                        new System.Xml.Linq.XElement("Category", r.Category.ToString()),
                        new System.Xml.Linq.XElement("ResultKind", r.ResultKind.ToString()),
                        new System.Xml.Linq.XElement("RecoveredValue", val),
                        new System.Xml.Linq.XElement("ValueAvailability", r.ValueAvailability.ToString()),
                        new System.Xml.Linq.XElement("ValidationStatus", r.ValidationStatus.ToString()),
                        new System.Xml.Linq.XElement("InstallationScope", r.InstallationScope.ToString()),
                        new System.Xml.Linq.XElement("SourceReference", r.SourceReference)
                    );
                })
            )
        );
        await AtomicWriteTextAsync(filePath, doc.ToString(), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true), ct);
    }

    public static string FormatResultKind(ResultKind kind, bool isAr) => kind switch
    {
        ResultKind.FullProductKey => isAr ? "مفتاح منتج كامل" : "Full Product Key",
        ResultKind.SerialNumber => isAr ? "سيريال" : "Serial Number",
        ResultKind.PartialProductKey => isAr ? "مفتاح جزئي" : "Partial Key",
        ResultKind.LicenseInformation => isAr ? "معلومات ترخيص" : "License Info",
        ResultKind.SoftwareInventory => isAr ? "جرد برامج" : "Software Inventory",
        _ => kind.ToString()
    };

    public static string FormatValidationStatus(ValidationStatus status, ValueAvailability availability, bool isAr)
    {
        if (availability == ValueAvailability.Redacted) return isAr ? "مخفي (تصدير)" : "Redacted";
        if (availability == ValueAvailability.NotStored) return isAr ? "لا يتوفر مزود (جرد)" : "No Provider (Inventory)";
        if (availability == ValueAvailability.AccessDenied) return isAr ? "تعذر الوصول" : "Access Denied";
        if (availability == ValueAvailability.Unsupported) return isAr ? "غير مدعوم" : "Unsupported";
        return status switch
        {
            ValidationStatus.ReadFromKnownSource => isAr ? "مقروء من مصدر معروف" : "Read from Known Source",
            ValidationStatus.MatchesExpectedFormat => isAr ? "مطابق للصيغة المتوقعة" : "Matches Expected Format",
            ValidationStatus.MatchesIndependentReference => isAr ? "مطابق لمرجع مستقل" : "Matches Independent Reference",
            ValidationStatus.UnconfirmedCandidate => isAr ? "مرشح غير مؤكد" : "Unconfirmed Candidate",
            ValidationStatus.Invalid => isAr ? "غير صالح" : "Invalid",
            ValidationStatus.Unsupported => isAr ? "غير مدعوم" : "Unsupported",
            ValidationStatus.AccessDenied => isAr ? "تعذر الوصول" : "Access Denied",
            _ => isAr ? "غير منطبق" : "Not Applicable"
        };
    }

    public static string FormatExportValue(RecoveryResult r, bool includeSensitiveKeys, bool isAr)
    {
        if (r.ValueAvailability == ValueAvailability.Present && r.IsKeyOrSerial)
            return includeSensitiveKeys ? r.RecoveredValue : "••••••••••••";
        if (r.ValueAvailability == ValueAvailability.Present)
            return r.RecoveredValue;
        return r.ValueAvailability switch
        {
            ValueAvailability.Redacted => "••••••••••••",
            ValueAvailability.NotStored => isAr ? "غير مخزن (جرد فقط)" : "NotStored (Inventory Only)",
            ValueAvailability.NotFound => isAr ? "لم يُعثر على مفتاح" : "NotFound",
            ValueAvailability.AccessDenied => isAr ? "رُفض الوصول" : "AccessDenied",
            ValueAvailability.Unsupported => isAr ? "غير مدعوم" : "Unsupported",
            _ => isAr ? "غير متاح" : "Unavailable"
        };
    }

    public static string CsvEscapeSafe(string value)
    {
        if (string.IsNullOrEmpty(value)) return "\"\"";
        string safe = value;
        if (safe.StartsWith('=') || safe.StartsWith('+') || safe.StartsWith('-') || safe.StartsWith('@') || safe.StartsWith('\t') || safe.StartsWith('\r'))
            safe = "'" + safe;
        return "\"" + safe.Replace("\"", "\"\"") + "\"";
    }

    private static void EnsureParentDir(string filePath)
    {
        string? dir = Path.GetDirectoryName(filePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
    }

    private static async Task AtomicWriteTextAsync(string filePath, string content, Encoding encoding, CancellationToken ct)
    {
        string tmp = $"{filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await File.WriteAllTextAsync(tmp, content, encoding, ct);
            if (File.Exists(filePath))
                File.Replace(tmp, filePath, null, ignoreMetadataErrors: true);
            else
                File.Move(tmp, filePath);
        }
        catch
        {
            try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            throw;
        }
    }
}
