using System.Net.Http;
using System.Net.Http.Json;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace InsightRecoveryKey.Infrastructure.Services;

public sealed class LocalLicenseState
{
    public string MaskedKey { get; set; } = string.Empty;
    public string LicenseToken { get; set; } = string.Empty;
    public string Status { get; set; } = "NotActivated";
    public string Plan { get; set; } = string.Empty;
    public DateTime? LastVerifiedUtc { get; set; }
}

[SupportedOSPlatform("windows")]
public sealed class LicenseActivationService
{
    public const string ProductId = "insight-recovery-key";
    public const string DefaultHubBaseUrl = "https://software.insight-ye.com";
    private readonly string _statePath;
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(15) };

    public LicenseActivationService(string? statePath = null)
    {
        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "InsightRecoveryKey");
        _statePath = statePath ?? Path.Combine(dir, "license.dat");
    }

    public LocalLicenseState LoadLocalState()
    {
        try
        {
            if (!File.Exists(_statePath)) return new LocalLicenseState();
            byte[] protectedBytes = File.ReadAllBytes(_statePath);
            byte[] plain = DpapiUnprotect(protectedBytes);
            return JsonSerializer.Deserialize<LocalLicenseState>(plain) ?? new LocalLicenseState();
        }
        catch
        {
            return new LocalLicenseState();
        }
    }

    public void SaveLocalState(LocalLicenseState state)
    {
        string? dir = Path.GetDirectoryName(_statePath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        byte[] plain = JsonSerializer.SerializeToUtf8Bytes(state);
        byte[] protectedBytes = DpapiProtect(plain);
        File.WriteAllBytes(_statePath, protectedBytes);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DATA_BLOB
    {
        public int cbData;
        public IntPtr pbData;
    }

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptProtectData(ref DATA_BLOB pDataIn, string? szDataDescr, IntPtr pOptionalEntropy, IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DATA_BLOB pDataOut);

    [DllImport("crypt32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern bool CryptUnprotectData(ref DATA_BLOB pDataIn, IntPtr ppszDataDescr, IntPtr pOptionalEntropy, IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, out DATA_BLOB pDataOut);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr hMem);

    private static byte[] DpapiProtect(byte[] data)
    {
        var inHandle = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            var inBlob = new DATA_BLOB { cbData = data.Length, pbData = inHandle.AddrOfPinnedObject() };
            if (!CryptProtectData(ref inBlob, null, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, out var outBlob))
                throw new InvalidOperationException("CryptProtectData failed.");
            try
            {
                byte[] res = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, res, 0, res.Length);
                return res;
            }
            finally { LocalFree(outBlob.pbData); }
        }
        finally { inHandle.Free(); }
    }

    private static byte[] DpapiUnprotect(byte[] data)
    {
        var inHandle = GCHandle.Alloc(data, GCHandleType.Pinned);
        try
        {
            var inBlob = new DATA_BLOB { cbData = data.Length, pbData = inHandle.AddrOfPinnedObject() };
            if (!CryptUnprotectData(ref inBlob, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, out var outBlob))
                throw new InvalidOperationException("CryptUnprotectData failed.");
            try
            {
                byte[] res = new byte[outBlob.cbData];
                Marshal.Copy(outBlob.pbData, res, 0, res.Length);
                return res;
            }
            finally { LocalFree(outBlob.pbData); }
        }
        finally { inHandle.Free(); }
    }

    public void ClearLocalState()
    {
        try { if (File.Exists(_statePath)) File.Delete(_statePath); } catch { }
    }

    public static string GetDeviceFingerprint()
    {
        string raw = $"{Environment.MachineName}|{Environment.UserName}|INSIGHT-RECOVERY-KEY";
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(raw));
        return Convert.ToHexString(hash).ToLowerInvariant();
    }

    public static string MaskSerial(string serial)
    {
        string s = serial.Trim();
        if (s.Length <= 8) return "••••••••";
        return $"{s[..4]}••••••••{s[^4..]}";
    }

    public async Task<(bool Ok, string MessageAr, string MessageEn, LocalLicenseState State)> ActivateAsync(string serialKey, CancellationToken ct = default)
    {
        string trimmed = serialKey.Trim();
        if (trimmed.Length is < 8 or > 100)
            return (false, "مفتاح الترخيص يجب أن يكون بين 8 و100 محرف.", "License key must be between 8 and 100 characters.", LoadLocalState());

        try
        {
            var payload = new
            {
                productId = ProductId,
                serialKey = trimmed,
                deviceFingerprint = GetDeviceFingerprint(),
                deviceName = Environment.MachineName,
                appVersion = "1.4.0-pro-preview"
            };
            using var resp = await Http.PostAsJsonAsync($"{DefaultHubBaseUrl}/api/license/activate", payload, ct);
            string body = await resp.Content.ReadAsStringAsync(ct);

            if (!resp.IsSuccessStatusCode)
            {
                return (false, $"تعذر التفعيل من الخادم ({(int)resp.StatusCode}).", $"Activation failed ({(int)resp.StatusCode}).", LoadLocalState());
            }

            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            bool valid = root.TryGetProperty("valid", out var vProp) && vProp.GetBoolean();
            bool ok = valid || (root.TryGetProperty("success", out var sProp) && sProp.GetBoolean()) || (root.TryGetProperty("ok", out var oProp) && oProp.GetBoolean());
            if (!ok)
            {
                string err = root.TryGetProperty("message", out var mProp) ? (mProp.GetString() ?? "Invalid key") : "Invalid key";
                return (false, $"مرفوض: {err}", $"Rejected: {err}", LoadLocalState());
            }

            string token = root.TryGetProperty("token", out var tProp) ? (tProp.GetString() ?? string.Empty) : string.Empty;
            string plan = root.TryGetProperty("plan", out var pProp) ? (pProp.GetString() ?? "Pro") : "Pro";

            var state = new LocalLicenseState
            {
                MaskedKey = MaskSerial(trimmed),
                LicenseToken = token,
                Status = "Activated",
                Plan = plan,
                LastVerifiedUtc = DateTime.UtcNow
            };
            SaveLocalState(state);
            return (true, $"تم تفعيل البرنامج بنجاح ({plan}).", $"Activated successfully ({plan}).", state);
        }
        catch (Exception ex)
        {
            return (false, $"تعذر الاتصال بخادم التراخيص: {ex.Message}", $"Could not reach license server: {ex.Message}", LoadLocalState());
        }
    }

    public async Task<(bool Ok, string MessageAr, string MessageEn)> UnbindDeviceAsync(string serialKey, CancellationToken ct = default)
    {
        string trimmed = serialKey.Trim();
        try
        {
            if (!string.IsNullOrWhiteSpace(trimmed))
            {
                var payload = new
                {
                    productId = ProductId,
                    serialKey = trimmed,
                    deviceFingerprint = GetDeviceFingerprint()
                };
                using var resp = await Http.PostAsJsonAsync($"{DefaultHubBaseUrl}/api/license/unbind-device", payload, ct);
            }
            ClearLocalState();
            return (true, "تم إلغاء ربط الجهاز محليًا.", "Device unbound locally.");
        }
        catch (Exception ex)
        {
            ClearLocalState();
            return (false, $"تم مسح الترخيص محليًا، تعذر إشعار الخادم: {ex.Message}", $"Cleared local license; server unreachable: {ex.Message}");
        }
    }
}
