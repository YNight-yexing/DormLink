using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;

namespace DormLink.Client.ViewModels;

public sealed class NavigationItemViewModel(string title, Func<UserControl> createPage) : ObservableObject
{
    private bool _isSelected;
    private int _unreadCount;
    public string Title { get; } = title;
    public Func<UserControl> CreatePage { get; } = createPage;
    public int UnreadCount
    {
        get => _unreadCount;
        set
        {
            if (SetProperty(ref _unreadCount, value)) OnPropertyChanged(nameof(HasUnread));
        }
    }
    public bool HasUnread => UnreadCount > 0;
    public bool IsSelected
    {
        get => _isSelected;
        set => SetProperty(ref _isSelected, value);
    }
}
