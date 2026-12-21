using InsightRecoveryKey.Core.Models;

namespace InsightRecoveryKey.Core.Services;

public static class CategoryClassifier
{
    public static KeyCategory Classify(string productName, string? publisher, ResultKind kind)
    {
        if (kind == ResultKind.HardwareSerial)
            return KeyCategory.HardwareAndSystemIds;

        string combined = $"{productName} {publisher}".ToLowerInvariant();

        if (combined.Contains("windows") || combined.Contains("microsoft") || combined.Contains("office") ||
            combined.Contains("sql server") || combined.Contains("visual studio"))
            return KeyCategory.MicrosoftProducts;

        if (combined.Contains("kaspersky") || combined.Contains("eset") || combined.Contains("avast") ||
            combined.Contains("avg") || combined.Contains("malwarebytes") || combined.Contains("bitdefender") ||
            combined.Contains("norton") || combined.Contains("mcafee") || combined.Contains("steganos") ||
            combined.Contains("antivirus") || combined.Contains("security") || combined.Contains("vpn"))
            return KeyCategory.AntivirusAndSecurity;

        if (combined.Contains("steam") || combined.Contains("valve") || combined.Contains("ubisoft") ||
            combined.Contains("ea games") || combined.Contains("activision") || combined.Contains("epic games") ||
            combined.Contains("game"))
            return KeyCategory.PcGames;

        return KeyCategory.ThirdPartySoftware;
    }
}
