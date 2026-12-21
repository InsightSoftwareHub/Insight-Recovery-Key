using System.Text.RegularExpressions;
using InsightRecoveryKey.Core.Models;

namespace InsightRecoveryKey.Core.Services;

public static partial class LicenseValueValidator
{
    private static readonly HashSet<string> RejectedLiterals = new(StringComparer.OrdinalIgnoreCase)
    {
        "true", "false", "null", "none", "free", "trial", "demo", "unknown", "machine", "currentuser", "n/a",
        "en-us", "ar-sa", "de-de", "fr-fr", "-updates-", "-upgrades-", "-cross-", "esc", "default", "evaluation"
    };

    public static bool IsRejectedLiteralOrPath(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return true;
        string trimmed = value.Trim();
        if (RejectedLiterals.Contains(trimmed)) return true;
        if (trimmed.Contains(":\\") || trimmed.StartsWith("\\\\")) return true; // file/UNC path
        if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return true;
        if (trimmed.StartsWith("S-1-5-", StringComparison.OrdinalIgnoreCase)) return true; // Windows SID
        if (Guid.TryParse(trimmed, out _)) return true; // raw GUID is not a license key
        if (trimmed.Length < 8) return true;
        if (trimmed.Length < 9 && trimmed.All(char.IsDigit)) return true; // short pure numeric IDs/flags
        return false;
    }

    public static ValidationStatus ValidateMicrosoftOemKey(string? key)
    {
        if (IsRejectedLiteralOrPath(key)) return ValidationStatus.Invalid;
        return MicrosoftKeyRegex().IsMatch(key!.Trim()) ? ValidationStatus.MatchesExpectedFormat : ValidationStatus.UnconfirmedCandidate;
    }

    public static ValidationStatus ValidateAshampooKey(string? key)
    {
        if (IsRejectedLiteralOrPath(key)) return ValidationStatus.Invalid;
        return AshampooKeyRegex().IsMatch(key!.Trim()) ? ValidationStatus.MatchesExpectedFormat : ValidationStatus.UnconfirmedCandidate;
    }

    public static ValidationStatus ValidateNeroSerial(string? key)
    {
        if (IsRejectedLiteralOrPath(key)) return ValidationStatus.Invalid;
        string t = key!.Trim();
        return (t.Contains('-') && t.Length >= 24) ? ValidationStatus.MatchesExpectedFormat : ValidationStatus.UnconfirmedCandidate;
    }

    public static ValidationStatus ValidateIdmSerial(string? key)
    {
        if (IsRejectedLiteralOrPath(key)) return ValidationStatus.Invalid;
        string t = key!.Trim();
        if (IdmSerialRegex().IsMatch(t)) return ValidationStatus.MatchesExpectedFormat;
        return (t.Contains('-') && t.Length >= 16) ? ValidationStatus.ReadFromKnownSource : ValidationStatus.UnconfirmedCandidate;
    }

    public static ValidationStatus ValidateSoftOrbitsKey(string? key)
    {
        if (IsRejectedLiteralOrPath(key)) return ValidationStatus.Invalid;
        string t = key!.Trim();
        if (t.Length >= 16 && t.All(c => char.IsLetterOrDigit(c) || c == '-'))
            return ValidationStatus.ReadFromKnownSource;
        return ValidationStatus.UnconfirmedCandidate;
    }

    public static ValidationStatus ValidateWinRarKeyData(string? keyBlock)
    {
        if (IsRejectedLiteralOrPath(keyBlock)) return ValidationStatus.Invalid;
        string t = keyBlock!.Trim();
        return t.Length >= 40 ? ValidationStatus.MatchesExpectedFormat : ValidationStatus.ReadFromKnownSource;
    }

    [GeneratedRegex(@"^[A-Z0-9]{5}(?:-[A-Z0-9]{5}){4}$", RegexOptions.IgnoreCase)]
    private static partial Regex MicrosoftKeyRegex();

    [GeneratedRegex(@"^[A-Z0-9]{6}-[A-Z0-9]{6}-[A-Z0-9]{6}$", RegexOptions.IgnoreCase)]
    private static partial Regex AshampooKeyRegex();

    [GeneratedRegex(@"^[A-Z0-9]{5}(?:-[A-Z0-9]{5}){3}$", RegexOptions.IgnoreCase)]
    private static partial Regex IdmSerialRegex();
}
