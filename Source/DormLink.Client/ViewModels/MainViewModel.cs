using System.Collections.ObjectModel;
using System.Windows.Controls;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using DormLink.Client.Services;
using DormLink.Client.Views.Pages;
using DormLink.Contracts;

namespace DormLink.Client.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private readonly IStudentDataService _studentData;
    private readonly IAdminDataService _adminData;
    private readonly DemoIdentity _identity;
    private readonly ApiTransport _api;
    private readonly ClientSettings _settings;
    private Screen _screen = Screen.Login;
    private UserRole _role;
    private string _account = "";
    private string _statusMessage = "";
    private string _currentPageName = "未选择页面";
    private UserControl? _currentPage;
    private int _unreadRefreshVersion;

    public MainViewModel(IStudentDataService studentData, IAdminDataService adminData,
        DemoIdentity identity, ApiTransport api, ClientSettings settings)
    {
        _studentData = studentData;
        _adminData = adminData;
        _identity = identity;
        _api = api;
        _settings = settings;
        _studentData.Changed += OnStudentDataChanged;
        var hygienePoll = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        hygienePoll.Tick += async (_, _) =>
        {
            hygienePoll.Stop();
            try { if (_settings.IsApi) await RefreshUnreadCountsAsync(); }
            finally { hygienePoll.Start(); }
        };
        hygienePoll.Start();
        LogoutCommand = new RelayCommand(ReturnToLogin);
        LoginCommand = new AsyncRelayCommand(LoginAsync);
        NavigateCommand = new RelayCommand<NavigationItemViewModel>(Navigate);
    }

    public ObservableCollection<NavigationItemViewModel> NavigationItems { get; } = [];
    public IRelayCommand LogoutCommand { get; }
    public IAsyncRelayCommand LoginCommand { get; }
    public string DataModeLabel => _settings.IsApi ? "API 模式 · SQLite 数据" : "Mock 模式 · 本地模拟数据";
    public IRelayCommand<NavigationItemViewModel> NavigateCommand { get; }

    public bool IsLogin => _screen == Screen.Login;
    public bool IsShell => _screen == Screen.Shell;
    public string RoleName => _role == UserRole.Student ? "学生" : "宿管";
    public string Password { get; set; } = "";
    public string Account { get => _account; set => SetProperty(ref _account, value); }
    public string StatusMessage { get => _statusMessage; set => SetProperty(ref _statusMessage, value); }
    public string CurrentPageName { get => _currentPageName; private set => SetProperty(ref _currentPageName, value); }
    public UserControl? CurrentPage { get => _currentPage; private set => SetProperty(ref _currentPage, value); }

    private void ReturnToLogin()
    {
        _identity.UserId = null;
        Interlocked.Increment(ref _unreadRefreshVersion);
        Account = "";
        Password = "";
        StatusMessage = "";
        CurrentPage = null;
        CurrentPageName = "未选择页面";
        NavigationItems.Clear();
        SetScreen(Screen.Login);
    }

    private async Task LoginAsync()
    {
        if (string.IsNullOrWhiteSpace(Account) || string.IsNullOrWhiteSpace(Password))
        {
            StatusMessage = "请输入账号和密码。";
            return;
        }
        StatusMessage = "";
        try
        {
            if (!_settings.IsApi)
            {
                StatusMessage = "Mock 模式仅供界面预览，登录请使用 Api 模式。";
                return;
            }
            var loginResult = await _api.PostAsync<DemoLoginResponse>("api/auth/demo-login",
                new AccountLoginRequest(Account.Trim(), Password));
            _identity.UserId = loginResult.UserId;
            _role = loginResult.Role;
            OnPropertyChanged(nameof(RoleName));
            if (loginResult.Role == UserRole.Student)
            {
                await _studentData.SelectStudentAsync(loginResult.Account, loginResult.UserId);
                await _studentData.GetSnapshotAsync(StudentDataScope.Dorm);
            }
            else await _adminData.GetSnapshotAsync(AdminDataScope.Home);
            Account = loginResult.Account;
            Password = "";
            StatusMessage = $"欢迎，{loginResult.Name}。";
            EnterShell();
        }
        catch (Exception ex) { _identity.UserId = null; StatusMessage = ex.Message; }
    }

    private void EnterShell()
    {
        Interlocked.Increment(ref _unreadRefreshVersion);
        BuildNavigation();
        CurrentPage = null;
        CurrentPageName = "未选择页面";
        SetScreen(Screen.Shell);
        if (NavigationItems.Count > 0) Navigate(NavigationItems[0]);
        _ = RefreshUnreadCountsAsync();
    }

    private void Navigate(NavigationItemViewModel? item)
    {
        if (item is null) return;
        foreach (var navigationItem in NavigationItems)
            navigationItem.IsSelected = navigationItem == item;
        CurrentPage = item.CreatePage();
        CurrentPageName = item.Title;
    }

    private void NavigateTo(string title) => Navigate(NavigationItems.FirstOrDefault(x => x.Title == title));
    private void NavigateToDorm(Guid dormId)
    {
        var item = NavigationItems.FirstOrDefault(x => x.Title == "宿舍信息管理");
        if (item is null) return;
        foreach (var navigationItem in NavigationItems) navigationItem.IsSelected = navigationItem == item;
        CurrentPage = new AdminPage(AdminPageKind.Dorms, _adminData, NavigateTo, NavigateToDorm, dormId);
        CurrentPageName = item.Title;
    }

    private void OnStudentDataChanged(object? sender, EventArgs e) => _ = RefreshUnreadCountsAsync();

    private async Task RefreshUnreadCountsAsync()
    {
        if (_screen != Screen.Shell || _role != UserRole.Student) return;
        var version = Interlocked.Increment(ref _unreadRefreshVersion);
        if (_settings.IsApi)
        {
            try
            {
                var notices = await _api.GetAsync<List<StudentNoticeDetail>>("api/student/notifications");
                await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    if (_screen != Screen.Shell || _role != UserRole.Student ||
                        version != Volatile.Read(ref _unreadRefreshVersion)) return;
                    foreach (var item in NavigationItems)
                    {
                        if (item.Title == "消息通知") item.UnreadCount = notices.Count(x => !x.IsRead);
                    }
                });
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"读取通知红点失败：{ex}"); }
            try
            {
                var pending = await _api.GetAsync<int>("api/student/hygiene/pending-count");
                await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
                {
                    if (_screen != Screen.Shell || _role != UserRole.Student ||
                        version != Volatile.Read(ref _unreadRefreshVersion)) return;
                    var item = NavigationItems.FirstOrDefault(x => x.Title == "卫生整改");
                    if (item is not null) item.UnreadCount = pending;
                });
            }
            catch (Exception ex) { System.Diagnostics.Debug.WriteLine($"读取待整改数量失败：{ex}"); }
        }
        try
        {
            var snapshot = await _studentData.GetSnapshotAsync(StudentDataScope.Unread);
            var unreadNotifications = snapshot.Notifications.Where(x => !x.IsRead).ToArray();
            await System.Windows.Application.Current.Dispatcher.InvokeAsync(() =>
            {
                if (_screen != Screen.Shell || _role != UserRole.Student ||
                    version != Volatile.Read(ref _unreadRefreshVersion)) return;
                foreach (var item in NavigationItems)
                {
                    if (item.Title == "卫生整改") continue;
                    item.UnreadCount = item.Title switch
                    {
                        "消息通知" => unreadNotifications.Length,
                        "查看公告" => snapshot.Announcements.Count(x => !x.IsRead),
                        "公共事务" => snapshot.Affairs.Count(StudentUnreadRules.HasUnreadAffair),
                        "共同账本" => snapshot.Expenses.Count(StudentUnreadRules.HasUnreadExpense),
                        "轮值日程" => snapshot.Rotations.Count(x => StudentUnreadRules.HasPendingTodayRotation(
                            x, snapshot.RotationCompletions, snapshot.Today, snapshot.CurrentStudentId)),
                        "故障报修" => snapshot.Repairs.Count(x => x.StudentId == snapshot.CurrentStudentId && StudentUnreadRules.HasUnreadRepairResult(x)),
                        "意见反馈" => snapshot.Feedbacks.Count(x => x.StudentId == snapshot.CurrentStudentId && StudentUnreadRules.HasUnreadFeedbackReply(x)),
                        _ => 0
                    };
                }
            });
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"更新导航未读数失败：{ex}");
        }
    }

    private void BuildNavigation()
    {
        NavigationItems.Clear();
        if (_role == UserRole.Student)
        {
            NavigationItems.Add(new("学生首页", () => new StudentHomePage(_studentData, NavigateTo, ReturnToLogin)));
            NavigationItems.Add(new("本宿舍信息", () => new DormInfoPage(_studentData, NavigateTo, ReturnToLogin)));
            NavigationItems.Add(new("公共事务", () => new CommonTasksPage(_studentData, NavigateTo, ReturnToLogin)));
            NavigationItems.Add(new("共同账本", () => new SharedLedgerPage(_studentData, NavigateTo, ReturnToLogin)));
            NavigationItems.Add(new("宿舍时刻", () => new DormMomentsPage(_studentData, NavigateTo, ReturnToLogin)));
            NavigationItems.Add(new("轮值日程", () => new DutySchedulePage(_studentData, NavigateTo, ReturnToLogin)));
            NavigationItems.Add(new("消息通知", () => new NotificationsPage(_studentData, NavigateTo, ReturnToLogin)));
            NavigationItems.Add(new("卫生整改", () => new HygienePage(_api, false, _settings.IsApi, () => _ = RefreshUnreadCountsAsync())));
            NavigationItems.Add(new("共享资源", () => new SharedResourcesPage(_studentData, NavigateTo, ReturnToLogin)));
            NavigationItems.Add(new("故障报修", () => new StudentRepairsPage(_studentData, NavigateTo, ReturnToLogin)));
            NavigationItems.Add(new("查看公告", () => new StudentAnnouncementsPage(_studentData, NavigateTo, ReturnToLogin)));
            NavigationItems.Add(new("意见反馈", () => new StudentFeedbackPage(_studentData, NavigateTo, ReturnToLogin)));
            NavigationItems.Add(new("系统设置", () => new SettingsPage(_studentData, NavigateTo, ReturnToLogin)));
        }
        else
        {
            NavigationItems.Add(new("宿管首页", () => new AdminPage(AdminPageKind.Home, _adminData, NavigateTo, NavigateToDorm)));
            NavigationItems.Add(new("卫生整改", () => new HygienePage(_api, true, _settings.IsApi, () => { })));
            NavigationItems.Add(new("宿舍信息管理", () => new AdminPage(AdminPageKind.Dorms, _adminData, NavigateTo, NavigateToDorm)));
            NavigationItems.Add(new("总学生名单", () => new AdminPage(AdminPageKind.Roster, _adminData, NavigateTo, NavigateToDorm)));
            NavigationItems.Add(new("发布公告", () => new AdminPage(AdminPageKind.Announcements, _adminData, NavigateTo, NavigateToDorm)));
            NavigationItems.Add(new("处理报修", () => new AdminPage(AdminPageKind.Repairs, _adminData, NavigateTo, NavigateToDorm)));
            NavigationItems.Add(new("违规记录", () => new AdminPage(AdminPageKind.Violations, _adminData, NavigateTo, NavigateToDorm)));
            NavigationItems.Add(new("学生反馈", () => new AdminPage(AdminPageKind.Feedback, _adminData, NavigateTo, NavigateToDorm)));
        }
    }

    private void SetScreen(Screen screen)
    {
        _screen = screen;
        OnPropertyChanged(nameof(IsLogin));
        OnPropertyChanged(nameof(IsShell));
    }

    private enum Screen { Login, Shell }
}
