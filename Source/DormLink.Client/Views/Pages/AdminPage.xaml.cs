using System.Windows;
using System.Windows.Controls;
using System.IO;
using DormLink.Client.Services;
using DormLink.Client.ViewModels;
using Microsoft.Win32;

namespace DormLink.Client.Views.Pages;

public partial class AdminPage : UserControl
{
    private readonly AdminPageViewModel _viewModel;

    public AdminPage(AdminPageKind kind, IAdminDataService service, Action<string> navigate,
        Action<Guid> openDorm, Guid? initialDormId = null)
    {
        InitializeComponent();
        _viewModel = new(kind, service, navigate, openDorm, initialDormId);
        DataContext = _viewModel;
        Loaded += async (_, _) => await _viewModel.LoadAsync();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await _viewModel.LoadAsync();
    private void Back_Click(object sender, RoutedEventArgs e) => _viewModel.BackToDormList();
    private void Stat_Click(object sender, RoutedEventArgs e) =>
        _viewModel.NavigateStat((AdminStat)((Button)sender).DataContext);

    private void ShowEditor(EditorDialogViewModel? editor)
    {
        if (editor is null) return;
        new StudentEditDialog(editor) { Owner = Window.GetWindow(this) }.ShowDialog();
    }

    private void Create_Click(object sender, RoutedEventArgs e) => ShowEditor(_viewModel.CreateEditor());
    private void Template_Click(object sender, RoutedEventArgs e)
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Templates", "宿舍批量导入模板.xlsx");
        var save = new SaveFileDialog { Title = "保存宿舍批量导入模板", Filter = "Excel 工作簿 (*.xlsx)|*.xlsx",
            FileName = "宿舍批量导入模板.xlsx", DefaultExt = ".xlsx", AddExtension = true };
        if (save.ShowDialog(Window.GetWindow(this)) != true) return;
        try { File.Copy(source, save.FileName, true); MessageBox.Show("模板已保存，请填写后使用“批量添加宿舍”导入。", "模板已保存"); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "保存模板失败", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private async void BulkCreate_Click(object sender, RoutedEventArgs e)
    {
        var file = new OpenFileDialog { Title = "选择宿舍批量导入文件", Filter = "Excel 工作簿 (*.xlsx)|*.xlsx", Multiselect = false };
        if (file.ShowDialog(Window.GetWindow(this)) != true) return;
        try
        {
            var request = DormImportWorkbook.Read(file.FileName);
            var count = request.Dorms.Sum(x => x.Students.Count);
            var confirmation = new ConfirmDialog($"将导入{request.Dorms.Count}间宿舍、{count}名学生。请确认文件内容已经检查。")
                { Owner = Window.GetWindow(this) };
            if (confirmation.ShowDialog() == true) await _viewModel.ImportDormsAsync(request);
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "导入文件无效", MessageBoxButton.OK, MessageBoxImage.Error); }
    }
    private void EditDorm_Click(object sender, RoutedEventArgs e) => ShowEditor(_viewModel.CreateDormEditor());

    private async void RevokeImport_Click(object sender, RoutedEventArgs e)
    {
        var batch = (DormLink.Contracts.DormImportBatchDto)((Button)sender).DataContext;
        var confirmation = new ConfirmDialog($"确定撤回这次批量导入吗？将删除{batch.DormCount}间宿舍、{batch.StudentCount}名学生及其登录账号。此操作不可恢复。")
            { Owner = Window.GetWindow(this) };
        if (confirmation.ShowDialog() == true) await _viewModel.RevokeImportAsync(batch.Id);
    }

    private async void View_Click(object sender, RoutedEventArgs e)
    {
        var row = (AdminRow)((Button)sender).DataContext;
        var details = await _viewModel.ViewRowAsync(row);
        if (details is not null)
        {
            var image = _viewModel.Kind == AdminPageKind.Feedback
                ? await _viewModel.GetFeedbackImageAsync(row.Id) : row.ImagePath;
            new StudentDetailDialog(row.Title, details, image) { Owner = Window.GetWindow(this) }.ShowDialog();
        }
    }

    private void Action_Click(object sender, RoutedEventArgs e)
    {
        var row = (AdminRow)((Button)sender).DataContext;
        if (_viewModel.Kind == AdminPageKind.Roster) { _viewModel.OpenDorm(row); return; }
        ShowEditor(_viewModel.CreateActionEditor(row));
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        var row = (AdminRow)((Button)sender).DataContext;
        if (_viewModel.Kind == AdminPageKind.Dorms && !_viewModel.IsDormDetail)
        {
            var confirmation = new ConfirmDialog($"确定删除“{row.Title}”及其学生账号和关联业务吗？此操作不可恢复。")
                { Owner = Window.GetWindow(this) };
            if (confirmation.ShowDialog() == true) await _viewModel.DeleteAsync(row);
            return;
        }
        var action = _viewModel.IsDormDetail ? "移出宿舍" : "删除";
        if (MessageBox.Show($"确定{action}“{row.Title}”吗？", "操作确认", MessageBoxButton.YesNo,
                MessageBoxImage.Warning) == MessageBoxResult.Yes)
            await _viewModel.DeleteAsync(row);
    }

    private void SelectAll_Checked(object sender, RoutedEventArgs e)
    {
        foreach (var row in _viewModel.Rows) row.IsSelected = true;
        _viewModel.RefreshSelection();
    }
    private void SelectAll_Unchecked(object sender, RoutedEventArgs e)
    {
        foreach (var row in _viewModel.Rows) row.IsSelected = false;
        _viewModel.RefreshSelection();
    }
    private async void DeleteSelected_Click(object sender, RoutedEventArgs e)
    {
        var count = _viewModel.Rows.Count(x => x.IsSelected);
        if (count == 0) { MessageBox.Show("请先选择宿舍。", "批量删除"); return; }
        var confirmation = new ConfirmDialog($"确定删除选中的 {count} 间宿舍及其学生账号和关联业务吗？此操作不可恢复。")
            { Owner = Window.GetWindow(this) };
        if (confirmation.ShowDialog() == true) await _viewModel.DeleteSelectedDormsAsync();
    }

    private async void ExportAccounts_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var accounts = await _viewModel.GetStudentAccountsAsync();
            if (accounts.Count == 0)
            {
                MessageBox.Show("当前没有可导出的学生账号。", "导出学生账号信息");
                return;
            }
            var save = new SaveFileDialog
            {
                Title = "导出学生账号信息",
                Filter = "Excel 工作簿 (*.xlsx)|*.xlsx",
                DefaultExt = ".xlsx",
                AddExtension = true,
                FileName = "DormLink-学生账号信息.xlsx"
            };
            if (save.ShowDialog(Window.GetWindow(this)) != true) return;
            using var stream = new FileStream(save.FileName, FileMode.Create, FileAccess.Write);
            StudentAccountWorkbook.Write(stream, accounts);
            MessageBox.Show($"已导出 {accounts.Count} 名学生的账号信息。请妥善保管含密码的文件。", "导出完成");
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "导出失败", MessageBoxButton.OK, MessageBoxImage.Error); }
    }

    private async void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("确定重置学生端和宿管端的所有模拟数据吗？", "重置确认",
                MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
        {
            try { await _viewModel.ResetAsync(); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "重置失败", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }
}
