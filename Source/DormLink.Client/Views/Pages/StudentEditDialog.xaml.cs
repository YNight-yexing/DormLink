using System.Windows;
using System.Windows.Controls;
using DormLink.Client.ViewModels;
using Microsoft.Win32;

namespace DormLink.Client.Views.Pages;

public partial class StudentEditDialog : Window
{
    private readonly EditorDialogViewModel _viewModel;
    private bool _saving;

    public StudentEditDialog(EditorDialogViewModel viewModel)
    {
        InitializeComponent();
        _viewModel = viewModel;
        DataContext = viewModel;
        Title = viewModel.Title;
    }

    private void ChooseImage_Click(object sender, RoutedEventArgs e)
    {
        var picker = new OpenFileDialog { Filter = "图片文件|*.png;*.jpg;*.jpeg;*.bmp|所有文件|*.*", Multiselect = false };
        if (picker.ShowDialog(this) == true)
            ((EditorField)((Button)sender).DataContext).Value = picker.FileName;
    }

    private void PasswordField_OnPasswordChanged(object sender, RoutedEventArgs e) =>
        ((EditorField)((PasswordBox)sender).DataContext).Value = ((PasswordBox)sender).Password;

    private async void Save_Click(object sender, RoutedEventArgs e)
    {
        if (_saving) return;
        _saving = true;
        try { if (await _viewModel.SubmitAsync()) DialogResult = true; }
        finally { _saving = false; }
    }

    private void Cancel_Click(object sender, RoutedEventArgs e) => DialogResult = false;
}
