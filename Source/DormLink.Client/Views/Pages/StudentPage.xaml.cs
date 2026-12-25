using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using DormLink.Client.Services;
using DormLink.Client.ViewModels;

namespace DormLink.Client.Views.Pages;

public partial class StudentPage : UserControl
{
    private readonly StudentPageViewModel _viewModel;

    public StudentPage(StudentPageKind kind, IStudentDataService service, Action<string> navigate, Action backToRoles)
    {
        InitializeComponent();
        _viewModel = new(kind, service, navigate, backToRoles);
        DataContext = _viewModel;
        Loaded += async (_, _) => await _viewModel.LoadAsync();
    }

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await _viewModel.LoadAsync();

    private async void Create_Click(object sender, RoutedEventArgs e)
    {
        var editor = _viewModel.CreateEditor();
        var dialog = new StudentEditDialog(editor) { Owner = Window.GetWindow(this) };
        dialog.ShowDialog();
        await _viewModel.LoadAsync();
    }

    private async void View_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var row = (StudentRow)((Button)sender).DataContext;
            var details = await _viewModel.ViewAsync(row);
            if (string.IsNullOrEmpty(details)) return;
            var completeRotation = _viewModel.Kind == StudentPageKind.Rotation && row.ActionLabel == "已完成";
            var image = _viewModel.Kind == StudentPageKind.Feedback
                ? await _viewModel.GetFeedbackImageAsync(row.Id) : row.ImagePath;
            new StudentDetailDialog(row.Title, details, image,
                completeRotation ? "已完成" : null,
                completeRotation ? () => _viewModel.CompleteRotationFromDetailAsync(row.Id) : null)
                { Owner = Window.GetWindow(this) }.ShowDialog();
        }
        catch (Exception ex) { MessageBox.Show(ex.Message, "操作失败", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private async void Action_Click(object sender, RoutedEventArgs e)
    {
        var row = (StudentRow)((Button)sender).DataContext;
        if (_viewModel.Kind == StudentPageKind.Resources)
        {
            var link = _viewModel.GetResourceLink(row);
            if (Uri.TryCreate(link, UriKind.Absolute, out var uri) && (uri.Scheme == "http" || uri.Scheme == "https"))
            {
                try { Process.Start(new ProcessStartInfo(uri.AbsoluteUri) { UseShellExecute = true }); }
                catch (Exception ex) { MessageBox.Show(ex.Message, "无法打开链接"); }
            }
            return;
        }
        if (_viewModel.Kind == StudentPageKind.Affairs && row.ActionLabel == "标记完成")
        {
            new StudentEditDialog(_viewModel.CreateCompletionEditor(row)) { Owner = Window.GetWindow(this) }.ShowDialog();
            return;
        }
        await _viewModel.ActionAsync(row);
    }

    private async void Delete_Click(object sender, RoutedEventArgs e)
    {
        var row = (StudentRow)((Button)sender).DataContext;
        if (MessageBox.Show($"确定删除“{row.Title}”吗？", "删除确认", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        await _viewModel.DeleteAsync(row);
    }

    private async void ClearRotations_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("确定删除当前轮值安排吗？所有日期的安排、完成记录和轮值提醒都会清除。",
                "删除安排", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
            await _viewModel.ClearRotationsAsync();
    }

    private async void MarkAll_Click(object sender, RoutedEventArgs e)
    {
        try { await _viewModel.MarkAllReadAsync(); }
        catch (Exception ex) { MessageBox.Show(ex.Message, "操作失败", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }
    private void PreviousMonth_Click(object sender, RoutedEventArgs e) => _viewModel.ChangeCalendarMonth(-1);
    private void NextMonth_Click(object sender, RoutedEventArgs e) => _viewModel.ChangeCalendarMonth(1);
    private void Back_Click(object sender, RoutedEventArgs e) => _viewModel.BackToRoleSelection();
    private void ChangePassword_Click(object sender, RoutedEventArgs e) =>
        new StudentEditDialog(_viewModel.CreateChangePasswordEditor()) { Owner = Window.GetWindow(this) }.ShowDialog();
    private async void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show("确定重置学生端和宿管端的所有模拟数据吗？", "重置确认", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes)
        {
            try { await _viewModel.ResetAsync(); }
            catch (Exception ex) { MessageBox.Show(ex.Message, "重置失败", MessageBoxButton.OK, MessageBoxImage.Warning); }
        }
    }
}
