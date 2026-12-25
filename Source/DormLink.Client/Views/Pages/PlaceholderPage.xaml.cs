using System.Windows.Controls;

namespace DormLink.Client.Views.Pages;

public partial class PlaceholderPage : UserControl
{
    public PlaceholderPage(string title, string description)
    {
        InitializeComponent();
        PageTitle.Text = title;
        PageDescription.Text = description;
    }
}
