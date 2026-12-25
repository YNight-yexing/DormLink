using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using DormLink.Client.Services;
using DormLink.Contracts;

namespace DormLink.Client.ViewModels;

public enum StudentPageKind { Home, Dorm, Affairs, Ledger, Moments, Rotation, Notifications, Resources, Repairs, Announcements, Feedback, Settings }

public sealed record StudentStat(string Label, string Value);
public sealed record StudentRow(Guid Id, string Title, string Subtitle, string Status, string Time,
    string Details, string? ActionLabel = null, bool CanDelete = false, string? Route = null, string? ImagePath = null,
    string? AvatarColor = null, bool IsUnread = false, string ViewLabel = "查看详情",
    bool ActionInDetail = false)
{
    public bool HasAction => ActionLabel is not null;
    public bool HasListAction => HasAction && !ActionInDetail;
    public bool HasImage => !string.IsNullOrWhiteSpace(ImagePath);
    public bool HasAvatar => !string.IsNullOrWhiteSpace(AvatarColor);
    public string StatusBackground => Status switch
    {
        "今日待完成" => "#FCE8EC",
        "未处理" or "待受理" or "待回复" or "未读" => "#FFF1D8",
        "进行中" or "处理中" => "#E5EDFF",
        "已完成" or "已回复" or "已读" => "#E2F5EB",
        _ => "#EFF1F7"
    };
}

public sealed record RotationCalendarCell(string Day, string MemberName, string Background, string Border);

public sealed class StudentPageViewModel : ObservableObject
{
    private readonly IStudentDataService _service;
    private readonly Action<string> _navigate;
    private readonly Action _backToRoles;
    private StudentSnapshot? _snapshot;
    private string _searchText = "";
    private string _selectedFilter = "全部";
    private DateTime? _selectedDate;
    private string _error = "";
    private bool _isLoading;
    private string _feedback = "";
    private DateOnly _calendarMonth;

    public StudentPageViewModel(StudentPageKind kind, IStudentDataService service, Action<string> navigate, Action backToRoles)
    {
        Kind = kind;
        _service = service;
        _navigate = navigate;
        _backToRoles = backToRoles;
        (Title, Description) = kind switch
        {
            StudentPageKind.Home => ("学生首页", "宿舍重要事项与近期动态"),
            StudentPageKind.Dorm => ("本宿舍信息", "宿舍信息由宿管维护，学生仅可查看。"),
            StudentPageKind.Affairs => ("公共事务", "自愿处理宿舍里的公共事务。"),
            StudentPageKind.Ledger => ("共同账本", "记录公共支出，按参与成员平均分摊。"),
            StudentPageKind.Moments => ("宿舍时刻", "记录值得留存的宿舍生活。"),
            StudentPageKind.Rotation => ("轮值日程", "按成员顺序每天轮换。"),
            StudentPageKind.Notifications => ("消息通知", "查看公告、报修、反馈及宿舍内部提醒。"),
            StudentPageKind.Resources => ("共享资源", "分享链接、附件路径和实用信息。"),
            StudentPageKind.Repairs => ("故障报修", "提交故障并查看处理进度。"),
            StudentPageKind.Announcements => ("查看公告", "只读的宿管公告。"),
            StudentPageKind.Feedback => ("意见反馈", "提交建议并查看宿管回复。"),
            _ => ("系统设置", "查看账号信息与应用设置。")
        };
        Filters = kind switch
        {
            StudentPageKind.Affairs => ["全部", "未处理", "进行中", "已完成"],
            StudentPageKind.Notifications => ["全部", "宿管公告", "报修进度", "反馈回复", "轮值提醒", "公共事务", "费用分摊", "卫生整改"],
            StudentPageKind.Repairs => ["全部", "待受理", "处理中", "已完成"],
            StudentPageKind.Announcements => ["全部", "未读", "已读"],
            StudentPageKind.Feedback => ["全部", "待回复", "已回复"],
            _ => ["全部"]
        };
    }

    public StudentPageKind Kind { get; }
    public string Title { get; }
    public string Description { get; }
    public IReadOnlyList<string> Filters { get; }
    public ObservableCollection<StudentRow> Rows { get; } = [];
    public ObservableCollection<StudentStat> Stats { get; } = [];
    public ObservableCollection<RotationCalendarCell> CalendarDays { get; } = [];
    public bool ShowCalendar => Kind == StudentPageKind.Rotation;
    public string CalendarMonthLabel => _calendarMonth == default ? "" : _calendarMonth.ToString("yyyy年M月");
    public bool CanCreate => Kind is StudentPageKind.Affairs or StudentPageKind.Ledger or StudentPageKind.Moments
        or StudentPageKind.Rotation or StudentPageKind.Resources or StudentPageKind.Repairs or StudentPageKind.Feedback;
    public string CreateLabel => Kind == StudentPageKind.Rotation
        ? _snapshot?.Rotations.Count > 0 ? "重新发布" : "发布轮值"
        : "新增";
    public bool CanClearRotations => Kind == StudentPageKind.Rotation && _snapshot?.Rotations.Count > 0;
    public bool IsRotationEmpty => Kind == StudentPageKind.Rotation && !IsLoading && string.IsNullOrEmpty(Error)
        && _snapshot?.Rotations.Count == 0;
    public bool ShowSearch => Kind is StudentPageKind.Affairs or StudentPageKind.Ledger or StudentPageKind.Resources
        or StudentPageKind.Announcements;
    public bool ShowFilter => Filters.Count > 1;
    public bool ShowDate => Kind == StudentPageKind.Ledger;
    public bool ShowFilterPanel => ShowSearch || ShowFilter || ShowDate;
    public bool ShowMarkAll => Kind == StudentPageKind.Notifications;
    public bool ShowSettings => Kind == StudentPageKind.Settings;
    public bool ShowChangePassword => Kind == StudentPageKind.Settings;
    public EditorDialogViewModel CreateChangePasswordEditor()
    {
        if (Kind != StudentPageKind.Settings) throw new InvalidOperationException("只能在系统设置修改密码。");
        return new("修改我的密码", e =>
        {
            e.Fields.Add(new EditorField("old", "原密码", EditorFieldKind.Password, true));
            e.Fields.Add(new EditorField("new", "新密码（8至64位）", EditorFieldKind.Password, true));
            e.Fields.Add(new EditorField("confirm", "确认新密码", EditorFieldKind.Password, true));
        }, async e =>
        {
            if (e.Text("new") != e.Text("confirm")) throw new ArgumentException("两次输入的新密码不一致。");
            await _service.ChangeMyPasswordAsync(e.Text("old"), e.Text("new"));
            Feedback = "密码已修改。下次请使用新密码登录；账号仍为学号。";
        });
    }
    public bool HasStats => Stats.Count > 0;
    public bool IsEmpty => !IsLoading && string.IsNullOrEmpty(Error) && Rows.Count == 0
        && Kind is not StudentPageKind.Settings and not StudentPageKind.Rotation;
    public bool HasError => !string.IsNullOrEmpty(Error);
    public bool IsLoading { get => _isLoading; private set { SetProperty(ref _isLoading, value); OnPropertyChanged(nameof(IsEmpty)); OnPropertyChanged(nameof(IsRotationEmpty)); } }
    public string Error { get => _error; private set { SetProperty(ref _error, value); OnPropertyChanged(nameof(HasError)); OnPropertyChanged(nameof(IsEmpty)); OnPropertyChanged(nameof(IsRotationEmpty)); } }
    public string Feedback { get => _feedback; private set => SetProperty(ref _feedback, value); }
    public string SearchText { get => _searchText; set { if (SetProperty(ref _searchText, value)) Rebuild(); } }
    public string SelectedFilter { get => _selectedFilter; set { if (SetProperty(ref _selectedFilter, value)) Rebuild(); } }
    public DateTime? SelectedDate { get => _selectedDate; set { if (SetProperty(ref _selectedDate, value)) Rebuild(); } }

    public async Task LoadAsync()
    {
        IsLoading = true;
        Error = "";
        try
        {
            _snapshot = await _service.GetSnapshotAsync(Enum.Parse<StudentDataScope>(Kind.ToString()));
            if (_calendarMonth == default)
                _calendarMonth = new DateOnly(_snapshot.Today.Year, _snapshot.Today.Month, 1);
            Rebuild();
        }
        catch (Exception ex)
        {
            _snapshot = null;
            Rows.Clear();
            Stats.Clear();
            OnPropertyChanged(nameof(HasStats));
            Error = $"加载失败：{ex.Message}";
        }
        finally { IsLoading = false; }
    }

    public async Task<string> ViewAsync(StudentRow row)
    {
        if (Kind == StudentPageKind.Home && row.Route is not null)
        {
            _navigate(row.Route);
            return "";
        }
        if (Kind == StudentPageKind.Notifications) await _service.MarkNotificationReadAsync(row.Id);
        if (Kind == StudentPageKind.Announcements) await _service.MarkAnnouncementReadAsync(row.Id);
        if (Kind == StudentPageKind.Affairs) await _service.MarkAffairReadAsync(row.Id);
        if (Kind == StudentPageKind.Ledger) await _service.MarkExpenseReadAsync(row.Id);
        if (Kind == StudentPageKind.Rotation) await _service.MarkRotationReadAsync(row.Id);
        if (Kind == StudentPageKind.Repairs) await _service.MarkRepairReadAsync(row.Id);
        if (Kind == StudentPageKind.Feedback) await _service.MarkFeedbackReadAsync(row.Id);
        if (Kind is StudentPageKind.Notifications or StudentPageKind.Announcements or StudentPageKind.Affairs
            or StudentPageKind.Ledger or StudentPageKind.Rotation or StudentPageKind.Repairs or StudentPageKind.Feedback)
            await LoadAsync();
        return row.Details;
    }

    public async Task<string?> GetFeedbackImageAsync(Guid id) =>
        Kind == StudentPageKind.Feedback ? (await _service.GetFeedbackAsync(id)).ImageDataUrl : null;

    public async Task<string> CompleteRotationFromDetailAsync(Guid id)
    {
        if (Kind != StudentPageKind.Rotation) throw new InvalidOperationException("当前不是轮值页面。");
        await _service.CompleteTodayRotationAsync(id);
        Feedback = "今日轮值已完成。";
        await LoadAsync();
        return Rows.First(x => x.Id == id).Details;
    }

    public void ChangeCalendarMonth(int months)
    {
        if (Kind != StudentPageKind.Rotation || _calendarMonth == default) return;
        _calendarMonth = _calendarMonth.AddMonths(months);
        OnPropertyChanged(nameof(CalendarMonthLabel));
        if (_snapshot is not null) BuildCalendar(_snapshot);
    }

    public async Task ActionAsync(StudentRow row, CompleteAffairRequest? completion = null)
    {
        try
        {
            if (Kind == StudentPageKind.Affairs) await _service.AdvanceAffairAsync(row.Id, completion);
            else if (Kind == StudentPageKind.Ledger && row.ActionLabel == "标记我的分摊已结清")
            {
                var share = _snapshot?.Expenses.First(x => x.Id == row.Id).Shares.First(x => x.MemberId == _snapshot.CurrentStudentId);
                if (share is null) throw new InvalidOperationException("没有你的分摊记录。");
                await _service.SettleExpenseShareAsync(row.Id, share.Id);
            }
            else if (Kind == StudentPageKind.Rotation && row.ActionLabel == "已完成")
                await _service.CompleteTodayRotationAsync(row.Id);
            else if (Kind == StudentPageKind.Notifications && row.Route is not null)
            {
                await _service.MarkNotificationReadAsync(row.Id);
                _navigate(row.Route);
            }
            Feedback = Kind == StudentPageKind.Rotation ? "今日轮值已完成。" : "操作已完成。";
            await LoadAsync();
        }
        catch (Exception ex) { Feedback = ex.Message; }
    }

    public string? GetResourceLink(StudentRow row) => Kind == StudentPageKind.Resources
        ? _snapshot?.Resources.FirstOrDefault(x => x.Id == row.Id)?.LinkOrFilePath : null;

    public async Task DeleteAsync(StudentRow row)
    {
        try
        {
            switch (Kind)
            {
                case StudentPageKind.Affairs: await _service.DeleteAffairAsync(row.Id); break;
                case StudentPageKind.Ledger: await _service.DeleteExpenseAsync(row.Id); break;
                case StudentPageKind.Moments: await _service.DeleteMomentAsync(row.Id); break;
                case StudentPageKind.Resources: await _service.DeleteResourceAsync(row.Id); break;
                case StudentPageKind.Repairs: await _service.DeleteRepairAsync(row.Id); break;
                case StudentPageKind.Feedback: await _service.DeleteFeedbackAsync(row.Id); break;
            }
            Feedback = "已删除。";
            await LoadAsync();
        }
        catch (Exception ex) { Feedback = ex.Message; }
    }

    public async Task ClearRotationsAsync()
    {
        if (Kind != StudentPageKind.Rotation) throw new InvalidOperationException("当前不是轮值页面。");
        try
        {
            await _service.ClearRotationsAsync();
            Feedback = "轮值安排已删除。";
            await LoadAsync();
        }
        catch (Exception ex) { Feedback = ex.Message; }
    }

    public async Task MarkAllReadAsync()
    {
        await _service.MarkAllNotificationsReadAsync();
        Feedback = "已全部标记为已读。";
        await LoadAsync();
    }

    public async Task ResetAsync()
    {
        await _service.ResetAsync();
        Feedback = "跨端模拟数据已重置。";
        await LoadAsync();
    }

    public void BackToRoleSelection() => _backToRoles();

    public EditorDialogViewModel CreateEditor()
    {
        if (_snapshot is null) throw new InvalidOperationException("请等待数据加载。");
        return new(Kind, _snapshot, SubmitAsync,
            rotation: Kind == StudentPageKind.Rotation ? _snapshot.Rotations.SingleOrDefault() : null);
    }

    public EditorDialogViewModel CreateCompletionEditor(StudentRow row) => new(StudentPageKind.Affairs,
        _snapshot ?? throw new InvalidOperationException("请等待数据加载。"), async editor =>
        {
            var hasExpense = editor.Checked("hasExpense");
            decimal? amount = null;
            if (hasExpense)
            {
                if (!decimal.TryParse(editor.Text("amount"), out var parsed))
                    throw new ArgumentException("请输入有效费用金额。");
                amount = parsed;
            }
            Guid? payer = null;
            IReadOnlyList<Guid>? participants = null;
            if (hasExpense)
            {
                if (!Guid.TryParse(editor.Text("payer"), out var payerId)) throw new ArgumentException("请选择付款成员。");
                payer = payerId;
                participants = editor.SelectedIds("participants");
                if (participants.Count == 0) throw new ArgumentException("请至少选择一名分摊成员。");
            }
            await _service.AdvanceAffairAsync(row.Id, new CompleteAffairRequest(hasExpense, amount, payer, participants));
            Feedback = "事务已完成。";
            await LoadAsync();
        }, completion: true);

    private async Task SubmitAsync(EditorDialogViewModel editor)
    {
        var text = editor.Text;
        var selected = editor.SelectedIds;
        switch (Kind)
        {
            case StudentPageKind.Affairs:
                await _service.AddAffairAsync(new(text("title"), text("description"))); break;
            case StudentPageKind.Ledger:
                if (!decimal.TryParse(text("amount"), out var amount)) throw new ArgumentException("请输入有效金额。");
                if (!Guid.TryParse(text("payer"), out var payer)) throw new ArgumentException("请选择付款成员。");
                var related = Guid.TryParse(text("related"), out var affairId) ? affairId : (Guid?)null;
                await _service.AddExpenseAsync(new(text("name"), amount, payer, selected("participants"), related)); break;
            case StudentPageKind.Moments:
                await _service.AddMomentAsync(new(text("content"), text("image"))); break;
            case StudentPageKind.Rotation:
                await _service.PublishRotationAsync(new(text("task"), selected("members"), editor.Date("start"))); break;
            case StudentPageKind.Resources:
                await _service.AddResourceAsync(new(text("name"), text("description"), text("link"))); break;
            case StudentPageKind.Repairs:
                await _service.AddRepairAsync(new(text("location"), "一般故障", text("description"),
                    Enum.Parse<RepairUrgency>(text("urgency")), text("image"))); break;
            case StudentPageKind.Feedback:
                string? imageDataUrl = null;
                var imagePath = text("image");
                if (!string.IsNullOrWhiteSpace(imagePath))
                {
                    var extension = Path.GetExtension(imagePath).ToLowerInvariant();
                    if (extension is not (".png" or ".jpg" or ".jpeg")) throw new InvalidOperationException("图片仅支持 PNG 或 JPEG。");
                    var imageInfo = new FileInfo(imagePath);
                    if (!imageInfo.Exists || imageInfo.Length > 2_097_152) throw new InvalidOperationException("图片不存在或超过 2 MB。");
                    var bytes = await File.ReadAllBytesAsync(imagePath);
                    imageDataUrl = $"data:image/{(extension == ".png" ? "png" : "jpeg")};base64,{Convert.ToBase64String(bytes)}";
                }
                await _service.AddFeedbackAsync(new(text("title"), text("type"), text("content"), imageDataUrl)); break;
        }
        Feedback = Kind == StudentPageKind.Rotation ? "已重新发布，原有轮值安排已覆盖。" : "已新增。";
        await LoadAsync();
    }

    private void Rebuild()
    {
        if (_snapshot is null) return;
        var s = _snapshot;
        string member(Guid id) => s.Dorm.Members.FirstOrDefault(x => x.Id == id)?.Name ?? "未知成员";
        string date(DateTimeOffset value) => value.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        string status(AffairStatus value) => value switch { AffairStatus.Unhandled => "未处理", AffairStatus.InProgress => "进行中", _ => "已完成" };
        string repair(RepairStatus value) => value switch { RepairStatus.Pending => "待受理", RepairStatus.InProgress => "处理中", _ => "已完成" };
        string urgency(RepairUrgency value) => value switch { RepairUrgency.Low => "低", RepairUrgency.Normal => "普通", _ => "高" };
        string notification(NotificationType value) => value switch
        {
            NotificationType.Announcement => "宿管公告", NotificationType.Repair => "报修进度",
            NotificationType.Feedback => "反馈回复", NotificationType.Rotation => "轮值提醒",
            NotificationType.Hygiene => "卫生整改", NotificationType.Affair => "公共事务", _ => "费用分摊"
        };
        var rows = new List<StudentRow>();
        Stats.Clear();
        switch (Kind)
        {
            case StudentPageKind.Home:
                var homeSelf = s.Dorm.Members.First(x => x.Id == s.CurrentStudentId);
                var myActiveAffairs = s.Affairs.Where(x => x.HandlerId == s.CurrentStudentId && x.Status == AffairStatus.InProgress).ToArray();
                var myTodayRotations = s.Rotations.Select(x => (Schedule: x, Entry: RotationGenerator.ForDate(x, s.Today)))
                    .Where(x => x.Entry?.MemberId == s.CurrentStudentId).ToArray();
                Stats.Add(new("当前学生", homeSelf.Name));
                Stats.Add(new("我的学号", homeSelf.StudentNumber));
                Stats.Add(new("当前账号", s.CurrentAccount));
                Stats.Add(new("我的宿舍", $"{s.Dorm.BuildingName}{s.Dorm.RoomNumber}宿舍"));
                Stats.Add(new("我处理中的事务", myActiveAffairs.Length.ToString()));
                Stats.Add(new("未读消息", s.Notifications.Count(x => !x.IsRead).ToString()));
                Stats.Add(new("处理中报修", s.Repairs.Count(x => x.Status == RepairStatus.InProgress).ToString()));
                Stats.Add(new("今日我的轮值", myTodayRotations.Length == 0 ? "无" :
                    myTodayRotations.All(x => s.RotationCompletions.Any(c => c.ScheduleId == x.Schedule.Id && c.Date == s.Today)) ? "已完成" : "待完成"));
                Stats.Add(new("我的待偿还", $"¥{PersonalLedgerCalculator.Total(s.Expenses, s.CurrentStudentId).ToRepay:F2}"));
                rows.AddRange(myActiveAffairs.Select(x => new StudentRow(x.Id, $"我的待办 · {x.Title}",
                    "这项事务由你自愿开始处理，可进入公共事务继续完成。", "进行中", date(x.PublishedAt), x.Description,
                    Route: "公共事务", ViewLabel: "前往处理")));
                rows.AddRange(myTodayRotations.Where(x => !s.RotationCompletions.Any(c => c.ScheduleId == x.Schedule.Id && c.Date == s.Today))
                    .Select(x => new StudentRow(x.Schedule.Id, $"今日轮值 · {x.Schedule.TaskName}",
                        "今天轮到你，进入轮值日程后可标记完成。", "待完成", s.Today.ToString("yyyy-MM-dd"),
                        x.Schedule.TaskName, Route: "轮值日程", ViewLabel: "前往完成")));
                rows.AddRange(s.Affairs.Where(x => !myActiveAffairs.Contains(x)).OrderByDescending(x => x.PublishedAt).Take(3).Select(x =>
                    new StudentRow(x.Id, $"事务 · {x.Title}", x.Description, status(x.Status), date(x.PublishedAt), x.Description, Route: "公共事务")));
                rows.AddRange(s.Announcements.OrderByDescending(x => x.PublishedAt).Take(1).Select(x =>
                    new StudentRow(x.Id, $"公告 · {x.Title}", x.Body, x.IsRead ? "已读" : "未读", date(x.PublishedAt), x.Body, Route: "查看公告")));
                rows.AddRange(s.Notifications.OrderByDescending(x => x.CreatedAt).Take(3).Select(x =>
                    new StudentRow(x.Id, $"消息 · {x.Title}", x.Summary, x.IsRead ? "已读" : "未读", date(x.CreatedAt), x.Summary, Route: "消息通知")));
                break;
            case StudentPageKind.Dorm:
                Stats.Add(new("宿舍楼", s.Dorm.BuildingName)); Stats.Add(new("房间号", s.Dorm.RoomNumber));
                Stats.Add(new("楼层", $"{s.Dorm.Floor}层"));
                Stats.Add(new("入住人数", $"{s.Dorm.Members.Count}/{s.Dorm.Capacity}"));
                Stats.Add(new("宿舍状态", s.Dorm.Status)); Stats.Add(new("宿舍简介", s.Dorm.Description));
                rows.AddRange(s.Dorm.Members.Select(x => new StudentRow(x.Id, x.Name,
                    $"学号 {x.StudentNumber} · 头像色 {x.AvatarColor}", x.AccommodationStatus, date(x.MoveInAt),
                    $"姓名：{x.Name}\n学号：{x.StudentNumber}\n入住时间：{date(x.MoveInAt)}\n住宿状态：{x.AccommodationStatus}\n头像颜色：{x.AvatarColor}", AvatarColor: x.AvatarColor)));
                break;
            case StudentPageKind.Affairs:
                rows.AddRange(s.Affairs.OrderByDescending(x => x.PublishedAt).Select(x => new StudentRow(x.Id, x.Title,
                    $"发布：{member(x.PublisherId)} · {x.Description}", status(x.Status), date(x.PublishedAt),
                    $"说明：{x.Description}\n发布成员：{member(x.PublisherId)}\n发布时间：{date(x.PublishedAt)}\n状态：{status(x.Status)}\n处理成员：{(x.HandlerId is Guid h ? member(h) : "暂无")}\n完成成员：{(x.CompletedById is Guid by ? member(by) : "暂无")}\n完成时间：{(x.CompletedAt is DateTimeOffset c ? date(c) : "暂无")}\n产生费用：{(x.HasExpense ? $"是，¥{x.ExpenseAmount:F2}" : "否")}",
                    x.Status switch { AffairStatus.Unhandled => "开始处理", AffairStatus.InProgress when x.HandlerId == s.CurrentStudentId => "标记完成", _ => null },
                    x.PublisherId == s.CurrentStudentId && x.Status != AffairStatus.Completed,
                    IsUnread: StudentUnreadRules.HasUnreadAffair(x))));
                break;
            case StudentPageKind.Ledger:
                var myLedger = PersonalLedgerCalculator.Total(s.Expenses, s.CurrentStudentId);
                Stats.Add(new("账目数量", s.Expenses.Count.ToString()));
                Stats.Add(new("我应承担", $"¥{myLedger.Share:F2}"));
                Stats.Add(new("我已垫付", $"¥{myLedger.Advanced:F2}"));
                Stats.Add(new("待偿还给他人", $"¥{myLedger.ToRepay:F2}"));
                Stats.Add(new("待从他人收回", $"¥{myLedger.ToReceive:F2}"));
                rows.AddRange(s.Expenses.OrderByDescending(x => x.SpentAt).Select(x => new StudentRow(x.Id, x.Name,
                    $"总额 ¥{x.Amount:F2} · 付款：{member(x.PayerId)} · 我应承担 ¥{PersonalLedgerCalculator.ForExpense(x, s.CurrentStudentId).Share:F2}",
                    "已记账", date(x.SpentAt),
                    $"支出：{x.Name}\n金额：¥{x.Amount:F2}\n付款：{member(x.PayerId)}\n参与：{string.Join("、", x.ParticipantIds.Select(member))}\n分摊：{string.Join("；", x.Shares.Select(y => $"{member(y.MemberId)} ¥{y.Amount:F2}"))}\n我的应承担：¥{PersonalLedgerCalculator.ForExpense(x, s.CurrentStudentId).Share:F2}\n我的垫付：¥{PersonalLedgerCalculator.ForExpense(x, s.CurrentStudentId).Advanced:F2}\n待偿还给他人：¥{PersonalLedgerCalculator.ForExpense(x, s.CurrentStudentId).ToRepay:F2}\n待从他人收回：¥{PersonalLedgerCalculator.ForExpense(x, s.CurrentStudentId).ToReceive:F2}\n关联事务：{s.Affairs.FirstOrDefault(y => y.Id == x.RelatedAffairId)?.Title ?? "无"}",
                    ActionLabel: x.PayerId != s.CurrentStudentId && x.Shares.Any(y => y.MemberId == s.CurrentStudentId && !y.IsSettled)
                        ? "标记我的分摊已结清" : null,
                    CanDelete: x.CreatorId == s.CurrentStudentId, IsUnread: StudentUnreadRules.HasUnreadExpense(x))));
                break;
            case StudentPageKind.Moments:
                rows.AddRange(s.Moments.OrderByDescending(x => x.PublishedAt).Select(x => new StudentRow(x.Id,
                    $"{member(x.PublisherId)}的宿舍时刻", x.Content, "已发布", date(x.PublishedAt),
                    $"发布成员：{member(x.PublisherId)}\n内容：{x.Content}",
                    CanDelete: x.PublisherId == s.CurrentStudentId, ImagePath: x.ImagePath)));
                break;
            case StudentPageKind.Rotation:
                BuildCalendar(s);
                foreach (var x in s.Rotations)
                {
                    var todayEntry = RotationGenerator.ForDate(x, s.Today);
                    var isMine = todayEntry?.MemberId == s.CurrentStudentId;
                    var completed = s.RotationCompletions.Any(c => c.ScheduleId == x.Id && c.Date == s.Today);
                    var current = todayEntry is null ? "尚未开始" : member(todayEntry.MemberId);
                    var upcoming = Enumerable.Range(0, 7).Select(i => s.Today.AddDays(i))
                        .Select(day => (Day: day, Entry: RotationGenerator.ForDate(x, day)))
                        .Where(y => y.Entry is not null)
                        .Select(y => $"{y.Day:yyyy-MM-dd}  {member(y.Entry!.MemberId)}");
                    rows.Add(new(x.Id, x.TaskName, $"今日轮值：{current}" + (isMine ? " · 今天轮到我" : ""),
                        completed ? "今日已完成" : isMine ? "今日待完成" : "按天轮换", date(x.StartDate),
                        $"事项：{x.TaskName}\n参与成员：{string.Join("、", x.MemberIds.Select(member))}\n轮值顺序：{string.Join(" → ", x.MemberIds.Select(member))}\n开始日期：{x.StartDate:yyyy-MM-dd}\n今日成员：{current}\n今日状态：{(completed ? "已完成" : "未完成")}\n后续计划：\n{string.Join("\n", upcoming)}",
                        ActionLabel: isMine && !completed ? "已完成" : null,
                        ActionInDetail: true));
                }
                break;
            case StudentPageKind.Notifications:
                rows.AddRange(s.Notifications.OrderByDescending(x => x.CreatedAt).Select(x => new StudentRow(x.Id,
                    x.Title, $"{notification(x.Type)} · {x.Summary}", x.IsRead ? "已读" : "未读", date(x.CreatedAt),
                    $"类型：{notification(x.Type)}\n摘要：{x.Summary}\n时间：{date(x.CreatedAt)}", "前往", Route: x.TargetPage)));
                break;
            case StudentPageKind.Resources:
                rows.AddRange(s.Resources.OrderByDescending(x => x.PublishedAt).Select(x => new StudentRow(x.Id, x.Name,
                    $"{x.Description} · 发布：{member(x.PublisherId)}", "已共享", date(x.PublishedAt),
                    $"资源：{x.Name}\n说明：{x.Description}\n发布成员：{member(x.PublisherId)}\n链接或附件：{x.LinkOrFilePath ?? "无"}",
                    Uri.TryCreate(x.LinkOrFilePath, UriKind.Absolute, out var url) && (url.Scheme == "http" || url.Scheme == "https") ? "打开链接" : null,
                    x.PublisherId == s.CurrentStudentId)));
                break;
            case StudentPageKind.Repairs:
                rows.AddRange(s.Repairs.Where(x => x.StudentId == s.CurrentStudentId).OrderByDescending(x => x.SubmittedAt).Select(x => new StudentRow(x.Id,
                    $"{x.Location} · {x.FaultType}", x.Description, repair(x.Status), date(x.SubmittedAt),
                    $"位置：{x.Location}\n类型：{x.FaultType}\n问题：{x.Description}\n紧急程度：{urgency(x.Urgency)}\n图片：{x.ImagePath ?? "无"}\n提交：{date(x.SubmittedAt)}\n状态：{repair(x.Status)}\n宿管说明：{x.ManagerNote ?? "暂无"}\n最近更新：{date(x.UpdatedAt)}",
                    CanDelete: x.Status == RepairStatus.Pending, IsUnread: StudentUnreadRules.HasUnreadRepairResult(x))));
                break;
            case StudentPageKind.Announcements:
                rows.AddRange(s.Announcements.OrderByDescending(x => x.PublishedAt).Select(x => new StudentRow(x.Id, x.Title,
                    $"发布人：{x.PublisherName} · {x.Body}", x.IsRead ? "已读" : "未读", date(x.PublishedAt),
                    $"标题：{x.Title}\n正文：{x.Body}\n发布人：{x.PublisherName}\n发布时间：{date(x.PublishedAt)}")));
                break;
            case StudentPageKind.Feedback:
                rows.AddRange(s.Feedbacks.Where(x => x.StudentId == s.CurrentStudentId).OrderByDescending(x => x.SubmittedAt).Select(x => new StudentRow(x.Id,
                    x.Title, $"{x.Type} · {x.Content}", x.Status == FeedbackStatus.Pending ? "待回复" : "已回复", date(x.SubmittedAt),
                    $"标题：{x.Title}\n类型：{x.Type}\n内容：{x.Content}\n提交：{date(x.SubmittedAt)}\n状态：{(x.Status == FeedbackStatus.Pending ? "待回复" : "已回复")}\n宿管回复：{x.ManagerReply ?? "暂无"}\n回复时间：{(x.RepliedAt is DateTimeOffset r ? date(r) : "暂无")}",
                    CanDelete: x.Status == FeedbackStatus.Pending, IsUnread: StudentUnreadRules.HasUnreadFeedbackReply(x), ImagePath: x.ImageDataUrl)));
                break;
            case StudentPageKind.Settings:
                var self = s.Dorm.Members.First(x => x.Id == s.CurrentStudentId);
                Stats.Add(new("演示学生", self.Name)); Stats.Add(new("学号", self.StudentNumber));
                Stats.Add(new("当前账号", s.CurrentAccount));
                Stats.Add(new("宿舍", $"{s.Dorm.BuildingName}{s.Dorm.RoomNumber}宿舍"));
                Stats.Add(new("当前角色", "学生")); Stats.Add(new("数据来源", _service is ApiStudentDataService ? "服务端 SQLite" : "本地模拟数据"));
                break;
        }
        IEnumerable<StudentRow> filtered = rows;
        if (!string.IsNullOrWhiteSpace(SearchText)) filtered = filtered.Where(x =>
            (x.Title + x.Subtitle + x.Details).Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase));
        if (SelectedFilter != "全部") filtered = filtered.Where(x => x.Status == SelectedFilter ||
            (Kind == StudentPageKind.Notifications && x.Subtitle.StartsWith(SelectedFilter, StringComparison.Ordinal)));
        if (SelectedDate is DateTime chosen && Kind == StudentPageKind.Ledger)
            filtered = filtered.Where(x => x.Time.StartsWith(chosen.ToString("yyyy-MM-dd"), StringComparison.Ordinal));
        Rows.Clear();
        foreach (var row in filtered) Rows.Add(row);
        OnPropertyChanged(nameof(HasStats));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(IsRotationEmpty));
        OnPropertyChanged(nameof(CanClearRotations));
        OnPropertyChanged(nameof(CreateLabel));
    }

    private void BuildCalendar(StudentSnapshot snapshot)
    {
        CalendarDays.Clear();
        var first = _calendarMonth;
        var blanks = ((int)first.DayOfWeek + 6) % 7;
        for (var i = 0; i < blanks; i++) CalendarDays.Add(new("", "", "#FFFFFF", "#FFFFFF"));
        var count = DateTime.DaysInMonth(first.Year, first.Month);
        var schedule = snapshot.Rotations.SingleOrDefault();
        for (var day = 1; day <= count; day++)
        {
            var date = first.AddDays(day - 1);
            var summary = RotationCalendarRules.ForDate(snapshot.Rotations, snapshot.RotationCompletions, date);
            var background = summary.Status switch
            {
                RotationDayStatus.Completed => "#E2F5EB",
                RotationDayStatus.Pending => "#FCE8EC",
                _ => "#FFFFFF"
            };
            var memberId = schedule is null ? null : RotationGenerator.ForDate(schedule, date)?.MemberId;
            var memberName = memberId is Guid id
                ? snapshot.Dorm.Members.FirstOrDefault(x => x.Id == id)?.Name ?? ""
                : "";
            CalendarDays.Add(new(day.ToString(), memberName, background,
                date == snapshot.Today ? "#5465D9" : "#E2E6F0"));
        }
        while (CalendarDays.Count % 7 != 0) CalendarDays.Add(new("", "", "#FFFFFF", "#FFFFFF"));
        OnPropertyChanged(nameof(CalendarMonthLabel));
    }
}
