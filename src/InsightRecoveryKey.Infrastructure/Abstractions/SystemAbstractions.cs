using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using InsightRecoveryKey.Core.Models;
using Microsoft.Win32;

namespace InsightRecoveryKey.Infrastructure.Abstractions;

public sealed record WmiRecord(IReadOnlyDictionary<string, object?> Properties);

public interface IWmiClient
{
    Task<IReadOnlyList<WmiRecord>> QueryAsync(string wqlQuery, TimeSpan timeout, CancellationToken ct = default);
}

public sealed record RegistryUninstallEntry(
    string DisplayName,
    string? Publisher,
    string? DisplayVersion,
    string? InstallLocation,
    InstallationScope Scope,
    SoftwareClass SoftwareClass,
    string Architecture,
    string RegistryKeyPath);

public sealed record RegistryReadResult(
    IReadOnlyList<RegistryUninstallEntry> Entries,
    IReadOnlyList<string> Warnings,
    bool HadAccessDenied);

public sealed record VendorRegistryEntry(
    string ProductName,
    string ValueName,
    string? ValueData,
    InstallationScope Scope,
    string Architecture,
    string RegistryKeyPath);

public sealed record VendorRegistryReadResult(
    IReadOnlyList<VendorRegistryEntry> Entries,
    IReadOnlyList<string> Warnings,
    bool HadAccessDenied);

public interface IRegistryReader
{
    RegistryReadResult ReadInstalledSoftware();
}

public interface IVendorRegistryReader
{
    VendorRegistryReadResult ReadAshampooKeys();
    VendorRegistryReadResult ReadNeroSerials();
    VendorRegistryReadResult ReadIdmSerials();
    VendorRegistryReadResult ReadSoftOrbitsKeys();
}

public sealed record WinRarKeyFileEntry(
    string FilePath,
    string Content,
    InstallationScope Scope,
    string? ErrorCode = null,
    string? ErrorMessage = null);

public interface IWinRarLicenseReader
{
    IReadOnlyList<WinRarKeyFileEntry> ReadKeyFiles(string? extraFolderPath = null);
}

public sealed record DigitalProductIdEntry(
    string ProductName,
    string? ProductVersion,
    byte[] DigitalProductId,
    string Architecture,
    string RegistryKeyPath);

public interface IDigitalProductIdReader
{
    IReadOnlyList<DigitalProductIdEntry> ReadEntries(out IReadOnlyList<string> warnings, out bool hadAccessDenied);
}

public interface ISmartRegistryScanner
{
    VendorRegistryReadResult ScanLicenseValues();
}

public sealed record VendorLicenseFileCandidate(
    string ProductName,
    string FilePath,
    string? ExtractedValue,
    bool IsTextKey,
    InstallationScope Scope,
    string? ErrorCode = null,
    string? ErrorMessage = null);

public interface IVendorLicenseFileScanner
{
    IReadOnlyList<VendorLicenseFileCandidate> ScanKnownLocations(int maxDepth = 3, int maxFiles = 3000);
}

public interface IDriveInspector
{
    string GetConnectionType(string path);
}

[SupportedOSPlatform("windows")]
public sealed class SystemManagementWmiClient : IWmiClient
{
    public async Task<IReadOnlyList<WmiRecord>> QueryAsync(string wqlQuery, TimeSpan timeout, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        using var timeoutCts = new CancellationTokenSource(timeout);
        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct, timeoutCts.Token);

        var queryTask = Task.Run<IReadOnlyList<WmiRecord>>(() =>
        {
            linkedCts.Token.ThrowIfCancellationRequested();
            var list = new List<WmiRecord>();
            Type? locatorType = Type.GetTypeFromProgID("WbemScripting.SWbemLocator");
            if (locatorType is null)
                throw new PlatformNotSupportedException("WMI scripting locator is not available.");

            dynamic locator = Activator.CreateInstance(locatorType)!;
            try
            {
                locator.Security_.ImpersonationLevel = 3;
                dynamic service = locator.ConnectServer(".", @"root\cimv2");
                dynamic results = service.ExecQuery(wqlQuery);
                foreach (dynamic obj in results)
                {
                    linkedCts.Token.ThrowIfCancellationRequested();
                    var dict = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
                    foreach (dynamic prop in obj.Properties_)
                    {
                        try
                        {
                            string name = prop.Name;
                            object? val = prop.Value;
                            dict[name] = val;
                        }
                        catch { }
                    }
                    list.Add(new WmiRecord(dict));
                }
            }
            finally
            {
                if (Marshal.IsComObject(locator)) Marshal.ReleaseComObject(locator);
            }
            return list;
        }, linkedCts.Token);

        var completed = await Task.WhenAny(queryTask, Task.Delay(Timeout.Infinite, linkedCts.Token));
        if (completed != queryTask)
        {
            ct.ThrowIfCancellationRequested();
            throw new TimeoutException($"WMI query exceeded timeout of {timeout.TotalSeconds:F1}s.");
        }

        return await queryTask;
    }
}

[SupportedOSPlatform("windows")]
public sealed class WindowsRegistryReader : IRegistryReader, IVendorRegistryReader
{
    private const string UninstallSubKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    public RegistryReadResult ReadInstalledSoftware()
    {
        var results = new List<RegistryUninstallEntry>();
        var warnings = new List<string>();
        bool accessDenied = false;

        ReadHive(RegistryHive.LocalMachine, RegistryView.Registry64, InstallationScope.Machine, "x64", results, warnings, ref accessDenied);
        ReadHive(RegistryHive.LocalMachine, RegistryView.Registry32, InstallationScope.Machine, "x86", results, warnings, ref accessDenied);
        ReadHive(RegistryHive.CurrentUser, RegistryView.Default, InstallationScope.CurrentUser, Environment.Is64BitOperatingSystem ? "x64/User" : "x86/User", results, warnings, ref accessDenied);

        return new RegistryReadResult(results, warnings, accessDenied);
    }

    private static void ReadHive(
        RegistryHive hive,
        RegistryView view,
        InstallationScope scope,
        string arch,
        List<RegistryUninstallEntry> output,
        List<string> warnings,
        ref bool accessDenied)
    {
        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var uninstallKey = baseKey.OpenSubKey(UninstallSubKey, writable: false);
            if (uninstallKey is null) return;

            foreach (string subName in uninstallKey.GetSubKeyNames())
            {
                try
                {
                    using var sub = uninstallKey.OpenSubKey(subName, writable: false);
                    if (sub is null) continue;

                    string? name = sub.GetValue("DisplayName")?.ToString()?.Trim();
                    if (string.IsNullOrWhiteSpace(name)) continue;

                    bool isSysComp = sub.GetValue("SystemComponent") is int sc && sc == 1;
                    string? releaseType = sub.GetValue("ReleaseType")?.ToString()?.Trim();
                    var swClass = ClassifySoftware(name, isSysComp, releaseType);

                    output.Add(new RegistryUninstallEntry(
                        DisplayName: name,
                        Publisher: sub.GetValue("Publisher")?.ToString()?.Trim(),
                        DisplayVersion: sub.GetValue("DisplayVersion")?.ToString()?.Trim(),
                        InstallLocation: sub.GetValue("InstallLocation")?.ToString()?.Trim(),
                        Scope: scope,
                        SoftwareClass: swClass,
                        Architecture: arch,
                        RegistryKeyPath: $@"{hive}\{UninstallSubKey}\{subName}"));
                }
                catch (System.Security.SecurityException)
                {
                    accessDenied = true;
                    warnings.Add($"Access denied reading {hive}\\{UninstallSubKey}\\{subName}");
                }
                catch (UnauthorizedAccessException)
                {
                    accessDenied = true;
                    warnings.Add($"Unauthorized reading {hive}\\{UninstallSubKey}\\{subName}");
                }
                catch (Exception ex)
                {
                    warnings.Add($"Error reading {subName}: {ex.GetType().Name}");
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            accessDenied = true;
            warnings.Add($"Access denied opening {hive}\\{UninstallSubKey}");
        }
        catch (Exception ex)
        {
            warnings.Add($"Error opening {hive}\\{UninstallSubKey}: {ex.GetType().Name}");
        }
    }

    private static SoftwareClass ClassifySoftware(string name, bool isSysComp, string? releaseType)
    {
        if (isSysComp) return SoftwareClass.SystemComponent;
        if (!string.IsNullOrWhiteSpace(releaseType) &&
            (releaseType.Contains("Update", StringComparison.OrdinalIgnoreCase) ||
             releaseType.Contains("Hotfix", StringComparison.OrdinalIgnoreCase) ||
             releaseType.Contains("Security", StringComparison.OrdinalIgnoreCase)))
            return SoftwareClass.Update;

        if (name.Contains("Redistributable", StringComparison.OrdinalIgnoreCase) ||
            name.Contains(".NET", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("Runtime", StringComparison.OrdinalIgnoreCase) ||
            name.Contains("SDK", StringComparison.OrdinalIgnoreCase))
            return SoftwareClass.Runtime;

        return SoftwareClass.Application;
    }

    public VendorRegistryReadResult ReadAshampooKeys()
    {
        var entries = new List<VendorRegistryEntry>();
        var warnings = new List<string>();
        bool denied = false;

        try
        {
            using var ashRoot = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Ashampoo", writable: false);
            if (ashRoot is null)
                return new VendorRegistryReadResult(entries, warnings, false);

            foreach (string prodName in ashRoot.GetSubKeyNames())
            {
                try
                {
                    using var prodKey = ashRoot.OpenSubKey(prodName, writable: false);
                    using var inetKey = prodKey?.OpenSubKey("ash_inet", writable: false);
                    if (inetKey is null) continue;

                    object? val = inetKey.GetValue("regKey");
                    if (val is null) continue;

                    entries.Add(new VendorRegistryEntry(
                        ProductName: prodName,
                        ValueName: "regKey",
                        ValueData: val.ToString(),
                        Scope: InstallationScope.CurrentUser,
                        Architecture: "User",
                        RegistryKeyPath: $@"HKEY_CURRENT_USER\SOFTWARE\Ashampoo\{prodName}\ash_inet\regKey"));
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
                {
                    denied = true;
                    warnings.Add($"Access denied: HKCU\\SOFTWARE\\Ashampoo\\{prodName}\\ash_inet");
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            denied = true;
            warnings.Add("Access denied: HKCU\\SOFTWARE\\Ashampoo");
        }

        return new VendorRegistryReadResult(entries, warnings, denied);
    }

    public VendorRegistryReadResult ReadNeroSerials()
    {
        var entries = new List<VendorRegistryEntry>();
        var warnings = new List<string>();
        bool denied = false;

        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            string arch = view == RegistryView.Registry64 ? "x64" : "x86";
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var sharedKey = baseKey.OpenSubKey(@"SOFTWARE\Nero\Shared", writable: false);
                if (sharedKey is null) continue;

                foreach (string subName in sharedKey.GetSubKeyNames())
                {
                    if (!subName.StartsWith("NL", StringComparison.OrdinalIgnoreCase)) continue;
                    try
                    {
                        using var nlKey = sharedKey.OpenSubKey(subName, writable: false);
                        if (nlKey is null) continue;
                        foreach (string valName in nlKey.GetValueNames())
                        {
                            if (!valName.StartsWith("Serial", StringComparison.OrdinalIgnoreCase)) continue;
                            object? val = nlKey.GetValue(valName);
                            entries.Add(new VendorRegistryEntry(
                                ProductName: $"Nero ({subName})",
                                ValueName: valName,
                                ValueData: val?.ToString(),
                                Scope: InstallationScope.Machine,
                                Architecture: arch,
                                RegistryKeyPath: $@"HKEY_LOCAL_MACHINE\SOFTWARE\{(view == RegistryView.Registry32 ? @"WOW6432Node\" : "")}Nero\Shared\{subName}\{valName}"));
                        }
                    }
                    catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
                    {
                        denied = true;
                        warnings.Add($"Access denied: Nero\\Shared\\{subName}");
                    }
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
            {
                denied = true;
                warnings.Add($"Access denied: HKLM\\SOFTWARE\\Nero\\Shared ({arch})");
            }
        }

        return new VendorRegistryReadResult(entries, warnings, denied);
    }

    public VendorRegistryReadResult ReadIdmSerials()
    {
        var entries = new List<VendorRegistryEntry>();
        var warnings = new List<string>();
        bool denied = false;

        try
        {
            using var hkcuKey = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\DownloadManager", writable: false);
            if (hkcuKey is not null)
            {
                object? serial = hkcuKey.GetValue("Serial");
                if (serial is not null)
                {
                    entries.Add(new VendorRegistryEntry(
                        ProductName: "Internet Download Manager",
                        ValueName: "Serial",
                        ValueData: serial.ToString(),
                        Scope: InstallationScope.CurrentUser,
                        Architecture: "x86/x64",
                        RegistryKeyPath: @"HKEY_CURRENT_USER\SOFTWARE\DownloadManager\Serial"));
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            denied = true;
            warnings.Add(@"Access denied: HKCU\SOFTWARE\DownloadManager");
        }

        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            string arch = view == RegistryView.Registry64 ? "x64" : "x86";
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                using var idmKey = baseKey.OpenSubKey(@"SOFTWARE\Internet Download Manager", writable: false);
                object? serial = idmKey?.GetValue("Serial");
                if (serial is not null)
                {
                    entries.Add(new VendorRegistryEntry(
                        ProductName: "Internet Download Manager",
                        ValueName: "Serial",
                        ValueData: serial.ToString(),
                        Scope: InstallationScope.Machine,
                        Architecture: arch,
                        RegistryKeyPath: $@"HKEY_LOCAL_MACHINE\SOFTWARE\{(view == RegistryView.Registry32 ? @"WOW6432Node\" : "")}Internet Download Manager\Serial"));
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
            {
                denied = true;
                warnings.Add($@"Access denied: HKLM\SOFTWARE\Internet Download Manager ({arch})");
            }
        }

        return new VendorRegistryReadResult(entries, warnings, denied);
    }

    public VendorRegistryReadResult ReadSoftOrbitsKeys()
    {
        var entries = new List<VendorRegistryEntry>();
        var warnings = new List<string>();
        bool denied = false;

        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(@"SOFTWARE\SoftOrbits", writable: false);
            if (root is null)
                return new VendorRegistryReadResult(entries, warnings, false);

            foreach (string prodName in root.GetSubKeyNames())
            {
                try
                {
                    using var prodKey = root.OpenSubKey(prodName, writable: false);
                    if (prodKey is null) continue;

                    foreach (string valName in new[] { "Key", "actKey" })
                    {
                        object? val = prodKey.GetValue(valName);
                        if (val is null) continue;
                        entries.Add(new VendorRegistryEntry(
                            ProductName: $"SoftOrbits {prodName}",
                            ValueName: valName,
                            ValueData: val.ToString(),
                            Scope: InstallationScope.CurrentUser,
                            Architecture: "User",
                            RegistryKeyPath: $@"HKEY_CURRENT_USER\SOFTWARE\SoftOrbits\{prodName}\{valName}"));
                    }
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
                {
                    denied = true;
                    warnings.Add($@"Access denied: HKCU\SOFTWARE\SoftOrbits\{prodName}");
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            denied = true;
            warnings.Add(@"Access denied: HKCU\SOFTWARE\SoftOrbits");
        }

        return new VendorRegistryReadResult(entries, warnings, denied);
    }
}

[SupportedOSPlatform("windows")]
public sealed class WindowsWinRarLicenseReader : IWinRarLicenseReader
{
    public IReadOnlyList<WinRarKeyFileEntry> ReadKeyFiles(string? extraFolderPath = null)
    {
        var candidates = new List<(string Path, InstallationScope Scope)>();
        if (!string.IsNullOrWhiteSpace(extraFolderPath))
        {
            candidates.Add((Path.Combine(extraFolderPath, "rarreg.key"), InstallationScope.Unknown));
        }
        else
        {
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            if (!string.IsNullOrWhiteSpace(pf))
                candidates.Add((Path.Combine(pf, "WinRAR", "rarreg.key"), InstallationScope.Machine));
            if (!string.IsNullOrWhiteSpace(pf86))
                candidates.Add((Path.Combine(pf86, "WinRAR", "rarreg.key"), InstallationScope.Machine));
            if (!string.IsNullOrWhiteSpace(appData))
                candidates.Add((Path.Combine(appData, "WinRAR", "rarreg.key"), InstallationScope.CurrentUser));
        }

        var results = new List<WinRarKeyFileEntry>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var (path, scope) in candidates)
        {
            if (!seen.Add(path)) continue;
            try
            {
                if (!File.Exists(path)) continue;
                var fi = new FileInfo(path);
                if (fi.Length > 64 * 1024)
                {
                    results.Add(new WinRarKeyFileEntry(path, string.Empty, scope, "FILE_TOO_LARGE", "rarreg.key exceeds 64 KB."));
                    continue;
                }
                string content = File.ReadAllText(path);
                results.Add(new WinRarKeyFileEntry(path, content, scope));
            }
            catch (UnauthorizedAccessException ex)
            {
                results.Add(new WinRarKeyFileEntry(path, string.Empty, scope, "ACCESS_DENIED", ex.Message));
            }
            catch (Exception ex)
            {
                results.Add(new WinRarKeyFileEntry(path, string.Empty, scope, "READ_ERROR", ex.Message));
            }
        }

        return results;
    }
}

[SupportedOSPlatform("windows")]
public sealed class WindowsDigitalProductIdReader : IDigitalProductIdReader
{
    public IReadOnlyList<DigitalProductIdEntry> ReadEntries(out IReadOnlyList<string> warnings, out bool hadAccessDenied)
    {
        var list = new List<DigitalProductIdEntry>();
        var warnList = new List<string>();
        bool denied = false;

        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            string arch = view == RegistryView.Registry64 ? "x64" : "x86";
            try
            {
                using var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view);
                if (view == RegistryView.Registry64 || !Environment.Is64BitOperatingSystem)
                {
                    using var nt = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion", writable: false);
                    if (nt?.GetValue("DigitalProductId") is byte[] dpid && dpid.Length >= 67)
                    {
                        string prodName = nt.GetValue("ProductName")?.ToString() ?? "Windows";
                        string? ver = nt.GetValue("DisplayVersion")?.ToString() ?? nt.GetValue("CurrentBuild")?.ToString();
                        list.Add(new DigitalProductIdEntry(prodName, ver, dpid, arch, @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion\DigitalProductId"));
                    }
                }

                // Office Registration DigitalProductId
                using var office = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Office", writable: false);
                if (office is not null)
                {
                    foreach (string verKeyName in office.GetSubKeyNames())
                    {
                        using var verKey = office.OpenSubKey(verKeyName, writable: false);
                        using var regKey = verKey?.OpenSubKey("Registration", writable: false);
                        if (regKey is null) continue;
                        foreach (string guidName in regKey.GetSubKeyNames())
                        {
                            using var gKey = regKey.OpenSubKey(guidName, writable: false);
                            if (gKey?.GetValue("DigitalProductId") is byte[] oDpid && oDpid.Length >= 67)
                            {
                                string oName = gKey.GetValue("ProductName")?.ToString() ?? $"Microsoft Office {verKeyName}";
                                list.Add(new DigitalProductIdEntry(oName, verKeyName, oDpid, arch, $@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Office\{verKeyName}\Registration\{guidName}\DigitalProductId"));
                            }
                        }
                    }
                }
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
            {
                denied = true;
                warnList.Add($"Access denied reading DigitalProductId ({arch})");
            }
        }

        warnings = warnList;
        hadAccessDenied = denied;
        return list;
    }
}

[SupportedOSPlatform("windows")]
public sealed class WindowsSmartRegistryScanner : ISmartRegistryScanner
{
    private static readonly HashSet<string> SkippedRootKeys = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft", "Classes", "Policies", "Clients", "RegisteredApplications", "WOW6432Node", "ODBC",
        "Mozilla", "Google", "Chromium", "Intel", "NVIDIA", "AMD", "Realtek", "Synaptics",
        "Python", "dotnet", "NuGet", "Git", "Node.js", "Valve", "Khronos", "Vulkan",
        "Ashampoo", "Nero", "DownloadManager", "SoftOrbits", "Internet Download Manager"
    };

    private static readonly HashSet<string> ExactLicenseValueNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "Serial", "SerialNumber", "Serial Number", "SerialNo", "SerialKey", "SerialCode",
        "LicenseKey", "License Key", "LicenseCode", "License", "LicKey", "LicenseID",
        "RegKey", "RegCode", "RegNo", "RegistrationCode", "RegistrationKey", "Registration Key",
        "ActivationKey", "ActivationCode", "ProductKey", "Product Key", "UserKey", "AuthKey",
        "KeyCode", "CDKey", "UnlockCode", "Key", "SN", "Code", "LastCode", "Secret128",
        "CustomerID", "ClientID"
    };

    private static readonly string[] LicenseValueSuffixes =
    [
        "Serial", "SerialNumber", "LicenseKey", "RegKey", "RegCode", "ActivationCode", "ProductKey", "UserKey"
    ];

    public VendorRegistryReadResult ScanLicenseValues()
    {
        var entries = new List<VendorRegistryEntry>();
        var warnings = new List<string>();
        bool denied = false;

        ScanHiveRoot(RegistryHive.CurrentUser, RegistryView.Default, "User", InstallationScope.CurrentUser, entries, warnings, ref denied);
        ScanHiveRoot(RegistryHive.LocalMachine, RegistryView.Registry64, "x64", InstallationScope.Machine, entries, warnings, ref denied);
        ScanHiveRoot(RegistryHive.LocalMachine, RegistryView.Registry32, "x86", InstallationScope.Machine, entries, warnings, ref denied);

        return new VendorRegistryReadResult(entries, warnings, denied);
    }

    private static void ScanHiveRoot(
        RegistryHive hive,
        RegistryView view,
        string arch,
        InstallationScope scope,
        List<VendorRegistryEntry> entries,
        List<string> warnings,
        ref bool denied)
    {
        string hiveLabel = hive == RegistryHive.CurrentUser ? "HKEY_CURRENT_USER" : "HKEY_LOCAL_MACHINE";
        string wowPrefix = (hive == RegistryHive.LocalMachine && view == RegistryView.Registry32) ? @"WOW6432Node\" : string.Empty;

        try
        {
            using var baseKey = RegistryKey.OpenBaseKey(hive, view);
            using var swKey = baseKey.OpenSubKey("SOFTWARE", writable: false);
            if (swKey is null) return;

            foreach (string vendor in swKey.GetSubKeyNames())
            {
                if (SkippedRootKeys.Contains(vendor)) continue;
                try
                {
                    using var vKey = swKey.OpenSubKey(vendor, writable: false);
                    if (vKey is null) continue;
                    WalkKey(vKey, vendor, $@"{hiveLabel}\SOFTWARE\{wowPrefix}{vendor}", arch, scope, depth: 1, maxDepth: 5, entries, warnings, ref denied);
                }
                catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
                {
                    denied = true;
                    warnings.Add($@"Access denied: {hiveLabel}\SOFTWARE\{wowPrefix}{vendor}");
                }
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            denied = true;
            warnings.Add($@"Access denied: {hiveLabel}\SOFTWARE ({arch})");
        }
    }

    private static void WalkKey(
        RegistryKey key,
        string productDisplay,
        string fullPath,
        string arch,
        InstallationScope scope,
        int depth,
        int maxDepth,
        List<VendorRegistryEntry> entries,
        List<string> warnings,
        ref bool denied)
    {
        try
        {
            foreach (string valName in key.GetValueNames())
            {
                if (!IsLicenseValueName(valName)) continue;
                object? raw = key.GetValue(valName);
                string? strVal = raw switch
                {
                    string s => s.Trim(),
                    byte[] b when b.Length >= 12 && b.Length <= 64 => "[hex] " + BitConverter.ToString(b).Replace("-", " "),
                    _ => null
                };
                if (string.IsNullOrWhiteSpace(strVal)) continue;

                // For generic "Key" or "Code", require >= 12 chars so UI/window/state flags are skipped
                if ((valName.Equals("Key", StringComparison.OrdinalIgnoreCase) || valName.Equals("Code", StringComparison.OrdinalIgnoreCase) || valName.Equals("SN", StringComparison.OrdinalIgnoreCase))
                    && strVal.Length < 12)
                    continue;

                entries.Add(new VendorRegistryEntry(
                    ProductName: productDisplay.Replace('\\', ' '),
                    ValueName: valName,
                    ValueData: strVal,
                    Scope: scope,
                    Architecture: arch,
                    RegistryKeyPath: $@"{fullPath}\{valName}"));
            }
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
        {
            denied = true;
            warnings.Add($"Access denied: {fullPath}");
        }

        if (depth >= maxDepth) return;

        foreach (string subName in key.GetSubKeyNames())
        {
            if (subName.Equals("Uninstall", StringComparison.OrdinalIgnoreCase) ||
                subName.Equals("CLSID", StringComparison.OrdinalIgnoreCase) ||
                subName.Equals("TypeLib", StringComparison.OrdinalIgnoreCase) ||
                subName.Equals("Interface", StringComparison.OrdinalIgnoreCase))
                continue;

            try
            {
                using var subKey = key.OpenSubKey(subName, writable: false);
                if (subKey is null) continue;
                string nextProd = depth == 1 ? $"{productDisplay} {subName}" : productDisplay;
                WalkKey(subKey, nextProd, $@"{fullPath}\{subName}", arch, scope, depth + 1, maxDepth, entries, warnings, ref denied);
            }
            catch (Exception ex) when (ex is UnauthorizedAccessException or System.Security.SecurityException)
            {
                denied = true;
            }
        }
    }

    private static bool IsLicenseValueName(string valName)
    {
        if (string.IsNullOrWhiteSpace(valName)) return false;
        if (ExactLicenseValueNames.Contains(valName)) return true;
        return LicenseValueSuffixes.Any(s => valName.EndsWith(s, StringComparison.OrdinalIgnoreCase));
    }
}

[SupportedOSPlatform("windows")]
public sealed class WindowsVendorLicenseFileScanner : IVendorLicenseFileScanner
{
    private static readonly HashSet<string> ExactFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "license.dat", "license.key", "license.lic", "passport.userinfo", "pcta.bin", "reg.key", "key.dat", "key.txt", "info.file"
    };

    private static readonly HashSet<string> SkippedFolders = new(StringComparer.OrdinalIgnoreCase)
    {
        "Microsoft", "Google", "Mozilla", "Temp", "Cache", "Packages", "npm-cache", "NuGet", ".dotnet", "Windows", "Package Cache", "WinRAR"
    };

    public IReadOnlyList<VendorLicenseFileCandidate> ScanKnownLocations(int maxDepth = 3, int maxFiles = 3000)
    {
        var results = new List<VendorLicenseFileCandidate>();
        var roots = new (string Path, InstallationScope Scope)[]
        {
            (Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), InstallationScope.Machine),
            (Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), InstallationScope.CurrentUser),
            (Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), InstallationScope.CurrentUser)
        };

        foreach (var (root, scope) in roots)
        {
            if (string.IsNullOrWhiteSpace(root) || !Directory.Exists(root)) continue;
            int visited = 0;
            WalkDir(root, root, scope, 0, maxDepth, maxFiles, ref visited, results);
        }

        // Check Adobe PCD cache.db (CS6 / legacy offline serial cache)
        foreach (string basePf in new[] { Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFilesX86), Environment.GetFolderPath(Environment.SpecialFolder.CommonProgramFiles) })
        {
            if (string.IsNullOrWhiteSpace(basePf)) continue;
            string cacheDb = Path.Combine(basePf, "Adobe", "Adobe PCD", "cache", "cache.db");
            if (File.Exists(cacheDb))
            {
                string? adobeSerial = TryExtractAdobePcdSerial(cacheDb);
                results.Add(new VendorLicenseFileCandidate(
                    ProductName: "Adobe PCD / Photoshop",
                    FilePath: cacheDb,
                    ExtractedValue: adobeSerial,
                    IsTextKey: adobeSerial is not null,
                    Scope: InstallationScope.Machine));
            }
        }

        return results;
    }

    private static void WalkDir(
        string root,
        string dir,
        InstallationScope scope,
        int depth,
        int maxDepth,
        int maxFiles,
        ref int visited,
        List<VendorLicenseFileCandidate> results)
    {
        if (visited >= maxFiles || depth > maxDepth) return;
        try
        {
            foreach (string file in Directory.EnumerateFiles(dir))
            {
                if (++visited > maxFiles) return;
                string name = Path.GetFileName(file);
                if (!ExactFileNames.Contains(name) && !name.EndsWith(".lic", StringComparison.OrdinalIgnoreCase))
                    continue;

                var fi = new FileInfo(file);
                if (fi.Length == 0 || fi.Length > 256 * 1024) continue;

                string rel = Path.GetRelativePath(root, file);
                var relParts = rel.Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string topFolder = relParts.FirstOrDefault() ?? "Application";
                string subFolder = relParts.Length >= 3 ? relParts[1] : string.Empty;
                string prodName = string.IsNullOrWhiteSpace(subFolder) ? $"{topFolder} ({name})" : $"{topFolder} {subFolder}";

                // Generic single-line key files (any vendor) — require >= 12 chars without spaces unless hyphenated
                if ((name.Equals("key.txt", StringComparison.OrdinalIgnoreCase) || name.Equals("info.file", StringComparison.OrdinalIgnoreCase)) &&
                    !FileLooksLikeSingleLineKey(file))
                    continue;

                string? textKey = TryExtractPlainKey(file, name);
                results.Add(new VendorLicenseFileCandidate(
                    ProductName: prodName,
                    FilePath: file,
                    ExtractedValue: textKey,
                    IsTextKey: textKey is not null,
                    Scope: scope));
            }

            if (depth == maxDepth) return;
            foreach (string sub in Directory.EnumerateDirectories(dir))
            {
                string subName = Path.GetFileName(sub);
                if (SkippedFolders.Contains(subName)) continue;
                var di = new DirectoryInfo(sub);
                if ((di.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                WalkDir(root, sub, scope, depth + 1, maxDepth, maxFiles, ref visited, results);
                if (visited >= maxFiles) return;
            }
        }
        catch (UnauthorizedAccessException) { }
        catch (IOException) { }
    }

    private static bool FileLooksLikeSingleLineKey(string filePath)
    {
        try
        {
            var fi = new FileInfo(filePath);
            if (fi.Length < 10 || fi.Length > 256) return false;
            byte[] bytes = File.ReadAllBytes(filePath);
            if (bytes.Any(b => b == 0)) return false;
            string text = System.Text.Encoding.UTF8.GetString(bytes).Trim();
            if (text.Contains('\n') || text.Contains(' ') || text.Length < 10) return false;
            return !Core.Services.LicenseValueValidator.IsRejectedLiteralOrPath(text);
        }
        catch { return false; }
    }

    private static string? TryExtractPlainKey(string filePath, string fileName)
    {
        try
        {
            byte[] bytes = File.ReadAllBytes(filePath);
            if (bytes.Length > 16 * 1024 || bytes.Any(b => b == 0)) return null;
            string text = System.Text.Encoding.UTF8.GetString(bytes).Trim();

            // Direct single-line key files (e.g., Vovsoft key.txt, Abelssoft info.file)
            if ((fileName.Equals("key.txt", StringComparison.OrdinalIgnoreCase) || fileName.Equals("info.file", StringComparison.OrdinalIgnoreCase)) &&
                !text.Contains('\n') && text.Length is >= 8 and <= 128 &&
                !Core.Services.LicenseValueValidator.IsRejectedLiteralOrPath(text))
            {
                return text;
            }

            foreach (string line in text.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries))
            {
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                string k = line[..eq].Trim();
                string v = line[(eq + 1)..].Trim();
                if ((k.Equals("KEY", StringComparison.OrdinalIgnoreCase) ||
                     k.Equals("SERIAL", StringComparison.OrdinalIgnoreCase) ||
                     k.Equals("LICENSEKEY", StringComparison.OrdinalIgnoreCase)) &&
                    !Core.Services.LicenseValueValidator.IsRejectedLiteralOrPath(v))
                {
                    return v;
                }
            }
        }
        catch { }
        return null;
    }

    private static string? TryExtractAdobePcdSerial(string cacheDbPath)
    {
        try
        {
            byte[] bytes = File.ReadAllBytes(cacheDbPath);
            string ascii = System.Text.Encoding.ASCII.GetString(bytes);
            var m = System.Text.RegularExpressions.Regex.Match(ascii, @"\b(\d{4}-\d{4}-\d{4}-\d{4}-\d{4}-\d{4})\b");
            if (m.Success) return m.Groups[1].Value;
            var m24 = System.Text.RegularExpressions.Regex.Match(ascii, @"\b(1[0-9]{23})\b");
            if (m24.Success)
            {
                string s = m24.Groups[1].Value;
                return $"{s[..4]}-{s[4..8]}-{s[8..12]}-{s[12..16]}-{s[16..20]}-{s[20..24]}";
            }
        }
        catch { }
        return null;
    }
}

[SupportedOSPlatform("windows")]
public sealed class WindowsDriveInspector : IDriveInspector
{
    public string GetConnectionType(string path)
    {
        try
        {
            string? root = Path.GetPathRoot(path);
            if (string.IsNullOrWhiteSpace(root)) return "غير معروف / Unknown";
            var di = new DriveInfo(root);
            if (di.DriveType == DriveType.Removable) return "Removable (USB/Card)";
            if (di.DriveType == DriveType.Network) return "Network";
            return "غير معروف / Unknown";
        }
        catch
        {
            return "غير معروف / Unknown";
        }
    }
}
