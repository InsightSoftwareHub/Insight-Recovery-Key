using System.Windows;
using System.Windows.Controls;

namespace InsightRecoveryKey.App.Views;

public partial class ExportDialogWindow : Window
{
    private readonly bool _isAr;
    public string SelectedFormat => (CmbFormat.SelectedItem as ComboBoxItem)?.Tag?.ToString() ?? "txt";
    public bool IncludeSensitiveKeys => ChkIncludeSecrets.IsChecked == true;
    public bool IncludeSourceAndScope => ChkIncludeSourceScope.IsChecked == true;

    public ExportDialogWindow(int recordCount, bool isArabic)
    {
        InitializeComponent();
        _isAr = isArabic;
        FlowDirection = _isAr ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        HeaderTitle.Text = _isAr ? $"تصدير {recordCount} نتيجة" : $"Export {recordCount} Result(s)";
        LblFormat.Text = _isAr ? "صيغة التصدير:" : "Export Format:";
        ChkIncludeSourceScope.Content = _isAr ? "تضمين المصدر والنطاق في ملف TXT" : "Include source & scope in TXT file";
        ChkIncludeSecrets.Content = _isAr ? "تضمين المفاتيح والسيريالات كاملة (غير مشفرة)" : "Include full keys/serials in plaintext";
        TxtWarning.Text = _isAr
            ? "افتراضيًا يتم إخفاء المفاتيح الكاملة في التصدير. تضمينها مكشوفة ينشئ ملفًا غير مشفر."
            : "Full keys are masked by default. Including them in plaintext creates an unencrypted file.";
        BtnCancel.Content = _isAr ? "إلغاء" : "Cancel";
        BtnExport.Content = _isAr ? "تصدير..." : "Export...";
        UpdateTxtOptionsVisibility();
    }

    private void CmbFormat_SelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateTxtOptionsVisibility();

    private void UpdateTxtOptionsVisibility()
    {
        if (ChkIncludeSourceScope is null) return;
        ChkIncludeSourceScope.Visibility = SelectedFormat == "txt" ? Visibility.Visible : Visibility.Collapsed;
    }

    private void BtnExport_Click(object sender, RoutedEventArgs e)
    {
        if (IncludeSensitiveKeys)
        {
            string msg = _isAr
                ? "تحذير: سيتم حفظ المفاتيح والسيريالات بشكل غير مشفر في الملف المصدر. هل تؤكد؟"
                : "Warning: Full keys/serials will be saved in plaintext. Confirm?";
            if (MessageBox.Show(msg, "Insight Recovery Key", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
                return;
        }
        DialogResult = true;
    }

    private void BtnCancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
