namespace InsightRecoveryKey.Infrastructure.Services;

/// <summary>
/// Strict allowlist-only operational logger. Never accepts or logs license keys, secrets, or personal file paths.
/// </summary>
public sealed class AllowlistLogger
{
    private readonly string _logFilePath;
    private readonly object _sync = new();

    public AllowlistLogger(string? customLogDir = null)
    {
        string dir = customLogDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "INSIGHT Software", "Insight Recovery Key", "logs");
        Directory.CreateDirectory(dir);
        _logFilePath = Path.Combine(dir, $"scan-{DateTime.UtcNow:yyyyMMdd}.log");
    }

    public string LogFilePath => _logFilePath;

    public void LogEvent(
        string eventName,
        string providerId,
        string status,
        string? errorCode,
        int itemCount,
        long durationMs)
    {
        string safeEvent = SanitizeToken(eventName);
        string safeProvider = SanitizeToken(providerId);
        string safeStatus = SanitizeToken(status);
        string safeErr = string.IsNullOrWhiteSpace(errorCode) ? "None" : SanitizeToken(errorCode);

        string line = $"{DateTime.UtcNow:O} event={safeEvent} provider={safeProvider} status={safeStatus} error={safeErr} count={itemCount} durationMs={durationMs}{Environment.NewLine}";
        lock (_sync)
        {
            File.AppendAllText(_logFilePath, line);
        }
    }

    private static string SanitizeToken(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "Unknown";
        Span<char> buf = value.Length <= 64 ? stackalloc char[value.Length] : stackalloc char[64];
        int len = Math.Min(value.Length, 64);
        for (int i = 0; i < len; i++)
        {
            char c = value[i];
            buf[i] = (char.IsLetterOrDigit(c) || c == '-' || c == '_') ? c : '_';
        }
        return new string(buf[..len]);
    }
}
