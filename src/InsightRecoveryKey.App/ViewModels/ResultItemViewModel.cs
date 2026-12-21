using CommunityToolkit.Mvvm.ComponentModel;
using InsightRecoveryKey.Core.Models;

namespace InsightRecoveryKey.App.ViewModels;

public partial class ResultItemViewModel : ObservableObject
{
    private bool _isArabic;
    private readonly Action<Guid, bool>? _selectionChanged;
    public RecoveryResult Model { get; }

    private bool _isSelected;

    public bool IsSelected { get => _isSelected; set { if (SetProperty(ref _isSelected, value)) OnIsSelectedChanged(value); } }
    private bool _isKeyRevealed;
    public bool IsKeyRevealed { get => _isKeyRevealed; set { if (SetProperty(ref _isKeyRevealed, value)) OnIsKeyRevealedChanged(value); } }
    public ResultItemViewModel(RecoveryResult model, bool isArabic, bool isSelected = false, Action<Guid, bool>? selectionChanged = null)
    {
        Model = model;
        _isArabic = isArabic;
        _isSelected = isSelected;
        _selectionChanged = selectionChanged;
    }

    private void OnIsSelectedChanged(bool value) => _selectionChanged?.Invoke(Model.Id, value);
    private void OnIsKeyRevealedChanged(bool value)
    {
        OnPropertyChanged(nameof(MaskedOrPlainValue));
        OnPropertyChanged(nameof(EyeToolTip));
        OnPropertyChanged(nameof(EyeAccessibleName));
        OnPropertyChanged(nameof(EyeLabel));
    }

    public void SetLanguage(bool isArabic)
    {
        _isArabic = isArabic;
        OnPropertyChanged(nameof(ResultKindDisplay));
        OnPropertyChanged(nameof(CategoryDisplay));
        OnPropertyChanged(nameof(ValidationDisplay));
        OnPropertyChanged(nameof(ScopeDisplay));
        OnPropertyChanged(nameof(EvidenceDisplay));
        OnPropertyChanged(nameof(MaskedOrPlainValue));
        OnPropertyChanged(nameof(EyeToolTip));
        OnPropertyChanged(nameof(CopyToolTip));
        OnPropertyChanged(nameof(EyeAccessibleName));
        OnPropertyChanged(nameof(CopyAccessibleName));
        OnPropertyChanged(nameof(EyeLabel));
    }

    public string ProductName => Model.ProductName;
    public string ProductVersion => Model.ProductVersion ?? "—";
    public string Publisher => Model.Publisher ?? "—";
    public string SourceReference => Model.SourceReference;
    public string AllSourcesSummary => Model.AllSources.Count > 1
        ? $"{Model.SourceReference} (+{Model.AllSources.Count - 1})"
        : Model.SourceReference;
    public bool CanRevealAndCopyFullKey => Model.CanRevealAndCopyFullKey;
    public bool CanCopyValue => Model.CanCopyValue;

    public string CategoryDisplay => Model.Category switch
    {
        KeyCategory.MicrosoftProducts => _isArabic ? "منتجات Microsoft" : "Microsoft",
        KeyCategory.AntivirusAndSecurity => _isArabic ? "الحماية والأمان" : "Security",
        KeyCategory.PcGames => _isArabic ? "ألعاب PC" : "PC Games",
        KeyCategory.HardwareAndSystemIds => _isArabic ? "العتاد ومعرفات النظام" : "Hardware & System",
        _ => _isArabic ? "برامج ومفاتيح" : "Software"
    };

    public string CategoryForegroundHex => Model.Category switch
    {
        KeyCategory.MicrosoftProducts => "#0369A1",
        KeyCategory.AntivirusAndSecurity => "#B45309",
        KeyCategory.PcGames => "#6D28D9",
        KeyCategory.HardwareAndSystemIds => "#15803D",
        _ => "#BE185D"
    };

    public string CategoryBackgroundHex => Model.Category switch
    {
        KeyCategory.MicrosoftProducts => "#E0F2FE",
        KeyCategory.AntivirusAndSecurity => "#FEF3C7",
        KeyCategory.PcGames => "#EDE9FE",
        KeyCategory.HardwareAndSystemIds => "#DCFCE7",
        _ => "#FCE7F3"
    };

    public string ResultKindDisplay => Model.ResultKind switch
    {
        ResultKind.FullProductKey => _isArabic ? "مفتاح منتج كامل" : "Full Product Key",
        ResultKind.SerialNumber => _isArabic ? "سيريال" : "Serial Number",
        ResultKind.PartialProductKey => _isArabic ? "مفتاح جزئي" : "Partial Key",
        ResultKind.LicenseInformation => _isArabic ? "معلومات ترخيص" : "License Info",
        ResultKind.HardwareSerial => _isArabic ? "معرف عتاد / نظام" : "Hardware / System ID",
        ResultKind.SoftwareInventory => _isArabic ? "جرد برامج" : "Software Inventory",
        _ => Model.ResultKind.ToString()
    };

    public string EyeLabel => IsKeyRevealed ? "🙈" : "👁";

    public string EyeToolTip => !CanRevealAndCopyFullKey
        ? (_isArabic ? "غير متاح للكشف (مخفي أو غير موجود)" : "Unavailable to reveal (redacted or missing)")
        : (IsKeyRevealed
            ? (_isArabic ? "إخفاء القيمة" : "Hide value")
            : (_isArabic ? "إظهار القيمة مؤقتًا" : "Reveal value temporarily"));

    public string CopyToolTip => !CanCopyValue
        ? (_isArabic ? "لا توجد قيمة متاحة للنسخ" : "No value available to copy")
        : (_isArabic ? "نسخ القيمة الأصلية" : "Copy original value");

    public string EyeAccessibleName => $"{EyeToolTip}: {ProductName}";
    public string CopyAccessibleName => $"{CopyToolTip}: {ProductName}";

    public string ValidationDisplay => Model.ValueAvailability switch
    {
        ValueAvailability.Present => Model.ValidationStatus switch
        {
            ValidationStatus.MatchesIndependentReference => _isArabic ? "مطابق لمرجع مستقل" : "Matches Reference",
            ValidationStatus.MatchesExpectedFormat => _isArabic ? "مطابق للصيغة المتوقعة" : "Matches Format",
            ValidationStatus.ReadFromKnownSource => _isArabic ? "مقروء من مصدر معروف" : "Known Source",
            ValidationStatus.UnconfirmedCandidate => _isArabic ? "مرشح غير مؤكد" : "Unconfirmed Candidate",
            _ => _isArabic ? "متاح" : "Present"
        },
        ValueAvailability.Redacted => _isArabic ? "مخفي (تصدير)" : "Redacted",
        ValueAvailability.NotStored => _isArabic ? "لا يتوفر مزود لهذا المنتج" : "No provider available",
        ValueAvailability.NotFound => Model.ValidationStatus == ValidationStatus.Invalid
            ? (_isArabic ? "غير صالح" : "Invalid")
            : (_isArabic ? "لم يُعثر على مفتاح" : "No Key Found"),
        ValueAvailability.AccessDenied => _isArabic ? "تعذر الوصول" : "Access Denied",
        ValueAvailability.Unsupported => _isArabic ? "غير مدعوم" : "Unsupported",
        _ => _isArabic ? "خطأ قراءة" : "Read Error"
    };

    public string ScopeDisplay => Model.InstallationScope switch
    {
        InstallationScope.CurrentUser => _isArabic ? "المستخدم الحالي" : "Current User",
        InstallationScope.Machine => _isArabic ? "الجهاز (Machine)" : "Machine",
        _ => _isArabic ? "غير معروف" : "Unknown"
    };

    public string EvidenceDisplay => Model.EvidenceLevel switch
    {
        EvidenceLevel.FirmwareOem => _isArabic ? "البرنامج الثابت (OEM)" : "OEM Firmware",
        EvidenceLevel.WindowsLicensingApi => _isArabic ? "واجهة ترخيص Windows" : "Windows Licensing API",
        EvidenceLevel.VendorRegistryDocumented => _isArabic ? "سجل المنتج الموثق" : "Documented Vendor Registry",
        EvidenceLevel.RegistryUninstall => _isArabic ? "سجل التثبيت (للقراءة فقط)" : "Uninstall Registry",
        EvidenceLevel.FileMetadata => _isArabic ? "بيانات الملف (دون تشغيل)" : "File Metadata",
        EvidenceLevel.UserSelectedLicenseFile => _isArabic ? "ملف ترخيص من المستخدم" : "User License File",
        EvidenceLevel.LoadedFromExport => _isArabic ? "محمّل من تصدير سابق" : "Loaded from Export",
        _ => Model.EvidenceLevel.ToString()
    };

    public string MaskedOrPlainValue
    {
        get
        {
            if (Model.ValueAvailability == ValueAvailability.Redacted) return "••••••••••••";
            if (Model.ValueAvailability == ValueAvailability.NotFound) return _isArabic ? "غير موجود" : "Not Found";
            if (Model.ValueAvailability == ValueAvailability.NotStored) return _isArabic ? "— (جرد)" : "— (Inventory)";
            if (Model.ValueAvailability is ValueAvailability.AccessDenied or ValueAvailability.Error)
                return Model.ErrorCode ?? ValidationDisplay;

            if (Model.IsKeyOrSerial && Model.ValueAvailability == ValueAvailability.Present)
                return IsKeyRevealed ? Model.RecoveredValue : "••••••••••••";

            return string.IsNullOrEmpty(Model.RecoveredValue) ? "—" : Model.RecoveredValue;
        }
    }

    public void RefreshDisplay() => OnPropertyChanged(nameof(MaskedOrPlainValue));
}
