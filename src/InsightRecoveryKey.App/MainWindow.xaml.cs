using System.Windows;
using System.Windows.Controls;
using InsightRecoveryKey.App.ViewModels;
using InsightRecoveryKey.App.Views;
using InsightRecoveryKey.Core.Interfaces;
using InsightRecoveryKey.Core.Models;
using Microsoft.Win32;

namespace InsightRecoveryKey.App;

public partial class MainWindow : Window
{
    private readonly ScanViewModel _vm;
    private readonly IExportService _exportService;

    public MainWindow(ScanViewModel vm, IExportService exportService)
    {
        InitializeComponent();
        _vm = vm;
        _exportService = exportService;
        DataContext = _vm;

        var wa = SystemParameters.WorkArea;
        Width = Math.Min(1100, Math.Max(760, wa.Width - 40));
        Height = Math.Min(760, Math.Max(520, wa.Height - 40));

        _vm.SettingsVm.LanguageChanged += _ => RefreshDataGridColumnHeaders();
        Loaded += (_, _) => RefreshDataGridColumnHeaders();
    }

    private void RefreshDataGridColumnHeaders()
    {
        if (ResultsGrid.Columns.Count < 8) return;
        string[] keys = ["", "Col_Product", "Col_Category", "Col_Version", "Col_Kind", "Col_Value", "Col_Validation", "Col_Actions"];
        for (int i = 1; i < keys.Length; i++)
        {
            if (Application.Current?.TryFindResource(keys[i]) is string text)
                ResultsGrid.Columns[i].Header = text;
        }
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton rb && rb.Tag is string tag && Enum.TryParse<NavSection>(tag, out var sec))
            _vm.CurrentSection = sec;
    }

    private void Src_Checked(object sender, RoutedEventArgs e)
    {
        if (sender is RadioButton rb && rb.Tag is string tag && Enum.TryParse<ScanSourceType>(tag, out var src))
            _vm.SelectedSourceType = src;
    }

    private void BtnPickSourcePath_Click(object sender, RoutedEventArgs e)
    {
        if (_vm.SelectedSourceType == ScanSourceType.PreviousExportFile)
        {
            var ofd = new OpenFileDialog { Filter = "JSON Export (*.json)|*.json|All Files (*.*)|*.*" };
            if (ofd.ShowDialog(this) == true) _vm.TargetPath = ofd.FileName;
        }
        else if (_vm.SelectedSourceType == ScanSourceType.UserLicenseFile)
        {
            var ofd = new OpenFileDialog { Filter = "License Files (*.lic;*.key;*.txt;*.json)|*.lic;*.key;*.txt;*.json|All Files (*.*)|*.*" };
            if (ofd.ShowDialog(this) == true) _vm.TargetPath = ofd.FileName;
        }
        else if (_vm.SelectedSourceType == ScanSourceType.RegistryHiveFile)
        {
            var ofd = new OpenFileDialog { Filter = "Registry Hive Files (SOFTWARE;*)|*" };
            if (ofd.ShowDialog(this) == true) _vm.TargetPath = ofd.FileName;
        }
        else
        {
            var folderDlg = new OpenFolderDialog();
            if (folderDlg.ShowDialog(this) == true) _vm.TargetPath = folderDlg.FolderName;
        }
    }

    private async void BtnExportSelected_Click(object sender, RoutedEventArgs e)
    {
        var items = _vm.Results.GetSelectedResults();
        if (items.Count == 0)
        {
            _vm.StatusMessage = _vm.IsArabic
                ? "لم يتم تحديد أي صفوف. حدد صفوفًا أو استخدم «تصدير المعروض»."
                : "No rows selected. Select rows or use Export Displayed.";
            return;
        }
        await RunExportAsync(items);
    }

    private async void BtnExportDisplayed_Click(object sender, RoutedEventArgs e)
    {
        var items = _vm.Results.GetDisplayedResults();
        if (items.Count == 0)
        {
            _vm.StatusMessage = _vm.IsArabic ? "لا توجد نتائج معروضة لتصديرها." : "No displayed results to export.";
            return;
        }
        await RunExportAsync(items);
    }

    private async Task RunExportAsync(IReadOnlyList<RecoveryResult> items)
    {
        var dlg = new ExportDialogWindow(items.Count, _vm.IsArabic) { Owner = this };
        if (dlg.ShowDialog() != true) return;

        string fmt = dlg.SelectedFormat;
        var sfd = new SaveFileDialog
        {
            Filter = fmt switch
            {
                "txt" => "Text File (*.txt)|*.txt",
                "csv" => "CSV File (*.csv)|*.csv",
                "json" => "JSON File (*.json)|*.json",
                "xml" => "XML Report (*.xml)|*.xml",
                _ => "HTML Report (*.html)|*.html"
            },
            FileName = $"InsightRecoveryKey-Export.{fmt}"
        };
        if (sfd.ShowDialog(this) != true) return;

        if (fmt == "txt") await _exportService.ExportTxtAsync(sfd.FileName, items, dlg.IncludeSensitiveKeys, dlg.IncludeSourceAndScope, _vm.SettingsVm.Language);
        else if (fmt == "csv") await _exportService.ExportCsvAsync(sfd.FileName, items, dlg.IncludeSensitiveKeys);
        else if (fmt == "json") await _exportService.ExportJsonAsync(sfd.FileName, items, dlg.IncludeSensitiveKeys);
        else if (fmt == "xml") await _exportService.ExportXmlAsync(sfd.FileName, items, dlg.IncludeSensitiveKeys);
        else await _exportService.ExportHtmlReportAsync(sfd.FileName, items, dlg.IncludeSensitiveKeys, _vm.SettingsVm.Language);

        _vm.StatusMessage = _vm.IsArabic ? "تم تصدير النتائج بنجاح." : "Results exported successfully.";
    }

    protected override void OnClosed(EventArgs e)
    {
        _vm.Dispose();
        base.OnClosed(e);
    }
}
