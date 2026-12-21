using System.Diagnostics;
using InsightRecoveryKey.Core.Interfaces;
using InsightRecoveryKey.Core.Models;
using InsightRecoveryKey.Infrastructure.Abstractions;

namespace InsightRecoveryKey.Infrastructure.Providers;

public sealed class PortableFolderInventoryProvider : IRecoveryProvider
{
    public const string Id = "portable-folder-inventory";
    private readonly IDriveInspector _driveInspector;

    public PortableFolderInventoryProvider(IDriveInspector driveInspector)
    {
        _driveInspector = driveInspector;
    }

    public ProviderCapability Capability { get; } = new(
        ProviderId: Id,
        NameAr: "جرد البرامج المحمولة في مجلد محدد",
        NameEn: "Portable Software Folder Inventory",
        SupportedSources: [ScanSourceType.InternalDriveFolder, ScanSourceType.ExternalDriveFolder],
        SupportStatus: CapabilitySupportStatus.FixtureTested,
        OfficialSource: "FileVersionInfo (Read-Only, No Execution)",
        LimitationsAr: "يفحص بيانات الملفات التنفيذية (.exe) داخل المجلد المحدد فقط بحد أقصى للعمق والملفات، ولا ينفذ أي ملف ولا يستخرج مفاتيح.",
        LimitationsEn: "Reads .exe FileVersionInfo in the selected folder within depth/file bounds; never executes files or extracts keys.");

    public bool Supports(ScanSourceType sourceType) =>
        sourceType is ScanSourceType.InternalDriveFolder or ScanSourceType.ExternalDriveFolder;

    public Task<IReadOnlyList<RecoveryResult>> ScanAsync(
        ScanRequest request,
        IProgress<ScanProgress>? progress = null,
        CancellationToken ct = default)
    {
        if (!Supports(request.SourceType))
            return Task.FromResult<IReadOnlyList<RecoveryResult>>([]);

        return Task.Run<IReadOnlyList<RecoveryResult>>(() =>
        {
            if (string.IsNullOrWhiteSpace(request.TargetPath) || !Directory.Exists(request.TargetPath))
            {
                return
                [
                    new RecoveryResult
                    {
                        ProductName = "Selected Folder",
                        ResultKind = ResultKind.SoftwareInventory,
                        RecoveredValue = string.Empty,
                        ValueAvailability = ValueAvailability.Error,
                        SourceReference = request.TargetPath ?? string.Empty,
                        ProviderId = Id,
                        EvidenceLevel = EvidenceLevel.FileMetadata,
                        ErrorCode = "FOLDER_NOT_FOUND",
                        Limitations = "المجلد غير موجود أو القرص مفصول / Folder not found or drive disconnected."
                    }
                ];
            }

            string connectionType = _driveInspector.GetConnectionType(request.TargetPath);
            int maxDepth = Math.Clamp(request.MaxDepth, 1, 12);
            int maxFiles = Math.Clamp(request.MaxFiles, 10, 50_000);

            var results = new List<RecoveryResult>();
            var queue = new Queue<(string Dir, int Depth)>();
            queue.Enqueue((request.TargetPath, 0));
            int filesScanned = 0;

            progress?.Report(new ScanProgress(Id, "فحص بيانات البرامج المحمولة...", "Scanning portable file metadata...", 0));

            while (queue.Count > 0 && filesScanned < maxFiles)
            {
                ct.ThrowIfCancellationRequested();
                var (currentDir, depth) = queue.Dequeue();

                string[] files;
                try
                {
                    files = Directory.GetFiles(currentDir, "*.exe", SearchOption.TopDirectoryOnly);
                }
                catch (UnauthorizedAccessException)
                {
                    continue;
                }
                catch (IOException)
                {
                    results.Add(new RecoveryResult
                    {
                        ProductName = currentDir,
                        ResultKind = ResultKind.SoftwareInventory,
                        RecoveredValue = string.Empty,
                        ValueAvailability = ValueAvailability.Error,
                        SourceReference = currentDir,
                        ProviderId = Id,
                        EvidenceLevel = EvidenceLevel.FileMetadata,
                        ErrorCode = "DRIVE_IO_ERROR",
                        ConnectionType = connectionType,
                        Limitations = "تعذر قراءة المجلد أو فُصل القرص أثناء الفحص."
                    });
                    break;
                }

                foreach (string file in files)
                {
                    ct.ThrowIfCancellationRequested();
                    if (filesScanned >= maxFiles) break;
                    filesScanned++;

                    try
                    {
                        var vi = FileVersionInfo.GetVersionInfo(file);
                        string prodName = !string.IsNullOrWhiteSpace(vi.ProductName)
                            ? vi.ProductName.Trim()
                            : Path.GetFileNameWithoutExtension(file);

                        results.Add(new RecoveryResult
                        {
                            ProductName = prodName,
                            ProductVersion = string.IsNullOrWhiteSpace(vi.ProductVersion) ? vi.FileVersion?.Trim() : vi.ProductVersion.Trim(),
                            Publisher = string.IsNullOrWhiteSpace(vi.CompanyName) ? null : vi.CompanyName.Trim(),
                            ResultKind = ResultKind.SoftwareInventory,
                            RecoveredValue = string.Empty,
                            ValueAvailability = ValueAvailability.NotStored,
                            InstallationScope = InstallationScope.Unknown,
                            SoftwareClass = SoftwareClass.Application,
                            InstallLocation = Path.GetDirectoryName(file),
                            SourceReference = file,
                            AllSources = [file],
                            ProviderId = Id,
                            EvidenceLevel = EvidenceLevel.FileMetadata,
                            ValidationStatus = ValidationStatus.NotApplicable,
                            ConnectionType = connectionType,
                            Limitations = "جرد ملف محمول للقراءة فقط (لم يتم تشغيله)"
                        });
                    }
                    catch { }
                }

                if (depth < maxDepth)
                {
                    try
                    {
                        foreach (string sub in Directory.GetDirectories(currentDir))
                        {
                            if ((File.GetAttributes(sub) & FileAttributes.ReparsePoint) != 0)
                                continue;
                            queue.Enqueue((sub, depth + 1));
                        }
                    }
                    catch { }
                }
            }

            if (results.Count == 0)
            {
                results.Add(new RecoveryResult
                {
                    ProductName = request.TargetPath,
                    ResultKind = ResultKind.SoftwareInventory,
                    RecoveredValue = string.Empty,
                    ValueAvailability = ValueAvailability.NotFound,
                    SourceReference = request.TargetPath,
                    ProviderId = Id,
                    EvidenceLevel = EvidenceLevel.FileMetadata,
                    ConnectionType = connectionType,
                    Limitations = "لم يُعثر على ملفات تنفيذية (.exe) ضمن الحدود المحددة."
                });
            }

            return results;
        }, ct);
    }
}
