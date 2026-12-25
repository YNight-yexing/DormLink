using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace DormLink.Client.Views.Pages;

public partial class StudentDetailDialog : Window
{
    private readonly Func<Task<string>>? _action;

    public StudentDetailDialog(string title, string details, string? imagePath,
        string? actionLabel = null, Func<Task<string>>? action = null)
    {
        InitializeComponent();
        _action = action;
        Title = title;
        Heading.Text = title;
        DetailText.Text = details;
        if (_action is not null && !string.IsNullOrWhiteSpace(actionLabel))
        {
            PrimaryAction.Content = actionLabel;
            PrimaryAction.Visibility = Visibility.Visible;
        }
        if (!string.IsNullOrWhiteSpace(imagePath) && File.Exists(imagePath))
        {
            MomentImage.Source = new BitmapImage(new Uri(imagePath!));
            MomentImage.Visibility = Visibility.Visible;
        }
        else if (imagePath?.StartsWith("data:image/", StringComparison.Ordinal) == true)
        {
            try
            {
                var comma = imagePath.IndexOf(',');
                using var stream = new MemoryStream(Convert.FromBase64String(imagePath[(comma + 1)..]));
                var bitmap = new BitmapImage();
                bitmap.BeginInit(); bitmap.CacheOption = BitmapCacheOption.OnLoad; bitmap.StreamSource = stream; bitmap.EndInit(); bitmap.Freeze();
                MomentImage.Source = bitmap;
                MomentImage.Visibility = Visibility.Visible;
            }
            catch (Exception) { ActionError.Text = "图片无法显示。"; }
        }
    }

    private async void Action_Click(object sender, RoutedEventArgs e)
    {
        if (_action is null) return;
        PrimaryAction.IsEnabled = false;
        ActionError.Text = "";
        try
        {
            DetailText.Text = await _action();
            PrimaryAction.Visibility = Visibility.Collapsed;
        }
        catch (Exception ex)
        {
            ActionError.Text = ex.Message;
            PrimaryAction.IsEnabled = true;
        }
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void MomentImage_Click(object sender, MouseButtonEventArgs e)
    {
        if (MomentImage.Source is null) return;
        new Window
        {
            Title = "查看大图",
            Owner = this,
            Width = 920,
            Height = 720,
            MinWidth = 420,
            MinHeight = 320,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Brushes.Black,
            Content = new Image { Source = MomentImage.Source, Stretch = Stretch.Uniform, Margin = new Thickness(12) }
        }.ShowDialog();
    }
}
