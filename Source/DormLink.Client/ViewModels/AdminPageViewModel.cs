using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using DormLink.Client.Services;
using DormLink.Contracts;

namespace DormLink.Client.ViewModels;

public enum AdminPageKind { Home, Dorms, Roster, Announcements, Repairs, Violations, Feedback }
public sealed record AdminStat(string Label, string Value, string Route);
public sealed record AdminRow(Guid Id, string Title, string Subtitle, string Status, string Time,
    string Details, string? ActionLabel = null, bool CanDelete = false, string? Route = null,
    Guid? DormId = null, string? ImagePath = null)
{
    public bool HasAction => ActionLabel is not null;
    public bool IsSelected { get; set; }
    public string StatusBackground => Status switch
    {
        "待受理" or "待回复" or "待处理" => "#FFF1D8",
        "处理中" => "#E5EDFF",
        "已完成" or "已回复" or "已处理" => "#E2F5EB",
        _ => "#EFF1F7"
    };
}

public sealed partial class AdminPageViewModel : ObservableObject
{
    private readonly IAdminDataService _service;
    private readonly Action<string> _navigate;
    private readonly Action<Guid> _openDorm;
    private AdminSnapshot? _snapshot;
    private Guid? _selectedDormId;
    private string _searchText = "";
    private string _selectedFilter = "全部";
    private string _selectedSort = "提交时间";
    private string _feedback = "";
    private string _error = "";
    private bool _isLoading;

    public AdminPageViewModel(AdminPageKind kind, IAdminDataService service, Action<string> navigate,
        Action<Guid> openDorm, Guid? selectedDormId = null)
    {
        Kind = kind;
        _service = service;
        _navigate = navigate;
        _openDorm = openDorm;
        _selectedDormId = selectedDormId;
        (Title, Description) = kind switch
        {
            AdminPageKind.Home => ("宿管首页", "5栋管理概况与最近事项"),
            AdminPageKind.Dorms => ("宿舍信息管理", "查看宿舍并维护基础信息与成员。"),
            AdminPageKind.Roster => ("总学生名单", "当前宿舍楼的住宿学生。"),
            AdminPageKind.Announcements => ("发布公告", "向全部或指定宿舍发布通知。"),
            AdminPageKind.Repairs => ("处理报修", "受理工单、记录处理进展。"),
            AdminPageKind.Violations => ("违规记录", "仅供宿管内部查看和维护。"),
            _ => ("学生反馈", "查看学生意见并回复。")
        };
        if (kind == AdminPageKind.Repairs)
            foreach (var x in new[] { "全部", "待受理", "处理中", "已完成" }) Filters.Add(x);
        else if (kind == AdminPageKind.Feedback)
            foreach (var x in new[] { "全部", "待回复", "已回复" }) Filters.Add(x);
        else if (kind == AdminPageKind.Violations)
            foreach (var x in new[] { "全部", "待处理", "已处理" }) Filters.Add(x);
        else if (kind is AdminPageKind.Dorms or AdminPageKind.Roster)
            Filters.Add("全部");
    }

    public AdminPageKind Kind { get; }
    public string Title { get; }
    public string Description { get; }
    public ObservableCollection<AdminStat> Stats { get; } = [];
    public ObservableCollection<AdminRow> Rows { get; } = [];
    public void RefreshSelection()
    {
        var rows = Rows.ToArray();
        Rows.Clear();
        foreach (var row in rows) Rows.Add(row);
    }
    public ObservableCollection<DormImportBatchDto> ImportHistory { get; } = [];
    public bool ShowImportHistory => Kind == AdminPageKind.Dorms && !IsDormDetail;
    public bool ShowDormSelection => Kind == AdminPageKind.Dorms && !IsDormDetail;
    public ObservableCollection<string> Filters { get; } = [];
    public IReadOnlyList<string> SortOptions { get; } = ["提交时间", "紧急程度"];
    public bool HasStats => Stats.Count > 0;
    public bool HasFilter => Filters.Count > 1 && !IsDormDetail;
    public bool HasSearch => Kind is not AdminPageKind.Home && !IsDormDetail;
    public bool HasSort => Kind == AdminPageKind.Repairs;
    public bool ShowQueryPanel => HasSearch || HasFilter || HasSort;
    public bool IsDormDetail => Kind == AdminPageKind.Dorms && _selectedDormId is not null;
    public bool CanCreate => Kind is AdminPageKind.Dorms or AdminPageKind.Announcements or AdminPageKind.Violations;
    public string CreateLabel => IsDormDetail ? "添加成员" : Kind switch
    {
        AdminPageKind.Dorms => "添加宿舍",
        AdminPageKind.Announcements => "发布公告",
        _ => "新增违规"
    };
    public bool CanExportAccounts => Kind == AdminPageKind.Roster;
    public bool CanBulkCreate => Kind == AdminPageKind.Dorms && !IsDormDetail;
    public bool CanEditDorm => IsDormDetail;
    public bool CanBack => IsDormDetail;
    public bool CanReset => Kind == AdminPageKind.Home && _service is MockAdminDataService;
    public bool HasError => !string.IsNullOrEmpty(Error);
    public bool IsEmpty => !IsLoading && !HasError && Rows.Count == 0;
    public bool IsLoading
    {
        get => _isLoading;
        private set { SetProperty(ref _isLoading, value); OnPropertyChanged(nameof(IsEmpty)); }
    }
    public string Error
    {
        get => _error;
        private set { SetProperty(ref _error, value); OnPropertyChanged(nameof(HasError)); OnPropertyChanged(nameof(IsEmpty)); }
    }
    public string Feedback { get => _feedback; private set => SetProperty(ref _feedback, value); }
    public string SearchText { get => _searchText; set { if (SetProperty(ref _searchText, value)) Rebuild(); } }
    public string SelectedFilter { get => _selectedFilter; set { if (SetProperty(ref _selectedFilter, value)) Rebuild(); } }
    public string SelectedSort { get => _selectedSort; set { if (SetProperty(ref _selectedSort, value)) Rebuild(); } }

    public async Task LoadAsync()
    {
        IsLoading = true;
        Error = "";
        try
        {
            _snapshot = await _service.GetSnapshotAsync(Enum.Parse<AdminDataScope>(Kind.ToString()));
            if (Kind == AdminPageKind.Dorms)
            {
                var history = await _service.GetDormImportsAsync();
                ImportHistory.Clear();
                foreach (var item in history) ImportHistory.Add(item);
            }
            if (_selectedDormId is Guid id && !_snapshot.Dorms.Any(x => x.Id == id)) _selectedDormId = null;
            RefreshFilters();
            Rebuild();
        }
        catch (Exception ex)
        {
            _snapshot = null;
            Rows.Clear();
            Stats.Clear();
            ImportHistory.Clear();
            OnPropertyChanged(nameof(HasStats));
            Error = $"加载失败：{ex.Message}";
        }
        finally { IsLoading = false; }
    }

    private void RefreshFilters()
    {
        if (_snapshot is null || Kind is not (AdminPageKind.Dorms or AdminPageKind.Roster or AdminPageKind.Violations)) return;
        Filters.Clear();
        Filters.Add("全部");
        var options = Kind switch
        {
            AdminPageKind.Dorms => _snapshot.Dorms.Select(x => $"{x.Floor}层"),
            AdminPageKind.Roster => _snapshot.Dorms.Select(x => x.RoomNumber),
            _ => new[] { "待处理", "已处理" }.Concat(_snapshot.Violations.Select(x => x.Type))
        };
        foreach (var option in options.Distinct().OrderBy(x => x)) Filters.Add(option);
        if (!Filters.Contains(SelectedFilter)) SelectedFilter = "全部";
        OnPropertyChanged(nameof(HasFilter));
    }

    public async Task<string?> ViewRowAsync(AdminRow row)
    {
        if (Kind == AdminPageKind.Dorms && !IsDormDetail)
        {
            _selectedDormId = row.Id;
            Rebuild();
            OnPropertyChanged(nameof(ShowImportHistory));
            OnPropertyChanged(nameof(ShowDormSelection));
            return null;
        }
        if (Kind == AdminPageKind.Home && row.Route is not null)
        {
            _navigate(row.Route);
            return null;
        }
        return await Task.FromResult(row.Details);
    }

    public async Task<string?> GetFeedbackImageAsync(Guid id) =>
        Kind == AdminPageKind.Feedback ? (await _service.GetFeedbackAsync(id)).ImageDataUrl : null;

    public void OpenDorm(AdminRow row)
    {
        if (row.DormId is Guid dormId) _openDorm(dormId);
    }

    public void BackToDormList()
    {
        _selectedDormId = null;
        Rebuild();
        OnPropertyChanged(nameof(ShowImportHistory));
        OnPropertyChanged(nameof(ShowDormSelection));
    }

    public async Task RevokeImportAsync(Guid id)
    {
        try
        {
            await _service.RevokeDormImportAsync(id);
            Feedback = "本次导入已撤回，宿舍、学生及账号已删除。";
            await LoadAsync();
        }
        catch (Exception ex) { Feedback = $"撤回失败：{ex.Message}"; }
    }

    public void NavigateStat(AdminStat stat) => _navigate(stat.Route);

    public async Task DeleteAsync(AdminRow row)
    {
        try
        {
            if (Kind == AdminPageKind.Announcements) await _service.DeleteAnnouncementAsync(row.Id);
            else if (Kind == AdminPageKind.Violations) await _service.DeleteViolationAsync(row.Id);
            else if (IsDormDetail) await _service.RemoveMemberAsync(row.Id);
            else if (Kind == AdminPageKind.Dorms) await _service.DeleteDormAsync(row.Id);
            else return;
            Feedback = "已删除。";
            await LoadAsync();
        }
        catch (Exception ex) { Feedback = ex.Message; }
    }

    public async Task DeleteSelectedDormsAsync()
    {
        var ids = Rows.Where(x => x.IsSelected).Select(x => x.Id).ToArray();
        if (ids.Length == 0) return;
        try
        {
            await _service.DeleteDormsAsync(ids);
            Feedback = $"已删除 {ids.Length} 间宿舍及其关联数据。";
            await LoadAsync();
        }
        catch (Exception ex) { Feedback = $"删除失败：{ex.Message}"; }
    }

    public async Task ResetAsync()
    {
        await _service.ResetAsync();
        Feedback = "跨端模拟数据已重置。";
        await LoadAsync();
    }

    public Task<IReadOnlyList<StudentAccountDto>> GetStudentAccountsAsync() => _service.GetStudentAccountsAsync();

    public async Task ImportDormsAsync(BatchCreateDormRequest request)
    {
        try
        {
            await _service.BatchCreateDormsAsync(request);
            Feedback = $"成功导入{request.Dorms.Count}间宿舍。";
            await LoadAsync();
        }
        catch (Exception ex) { Feedback = $"导入失败：{ex.Message}"; }
    }

    private void Rebuild()
    {
        var s = _snapshot;
        if (s is null) return;
        string member(Guid id) => s.Dorms.SelectMany(x => x.Members).FirstOrDefault(x => x.Id == id)?.Name ?? "已移出学生";
        string room(Guid id) => s.Dorms.FirstOrDefault(x => x.Id == id)?.RoomNumber ?? "未知宿舍";
        string studentRoom(Guid id) => s.Dorms.FirstOrDefault(x => x.Members.Any(m => m.Id == id))?.RoomNumber ?? "未知宿舍";
        string time(DateTimeOffset value) => value.ToLocalTime().ToString("yyyy-MM-dd HH:mm");
        string repairStatus(RepairStatus status) => status switch
        {
            RepairStatus.Pending => "待受理", RepairStatus.InProgress => "处理中", _ => "已完成"
        };
        Stats.Clear();
        var rows = new List<AdminRow>();
        switch (Kind)
        {
            case AdminPageKind.Home:
                Stats.Add(new("宿舍总数", s.Dorms.Count.ToString(), "宿舍信息管理"));
                Stats.Add(new("入住学生", s.Dorms.Sum(x => x.Members.Count).ToString(), "总学生名单"));
                Stats.Add(new("待受理报修", s.Repairs.Count(x => x.Status == RepairStatus.Pending).ToString(), "处理报修"));
                Stats.Add(new("处理中报修", s.Repairs.Count(x => x.Status == RepairStatus.InProgress).ToString(), "处理报修"));
                Stats.Add(new("待回复反馈", s.Feedbacks.Count(x => x.Status == FeedbackStatus.Pending).ToString(), "学生反馈"));
                rows.AddRange(s.Announcements.OrderByDescending(x => x.PublishedAt).Take(3).Select(x =>
                    new AdminRow(x.Id, $"近期公告 · {x.Title}", x.Body, "公告", time(x.PublishedAt),
                        x.Body, Route: "发布公告")));
                rows.AddRange(s.Repairs.Where(x => x.Urgency == RepairUrgency.High && x.Status != RepairStatus.Completed)
                    .OrderByDescending(x => x.SubmittedAt).Take(3).Select(x =>
                        new AdminRow(x.Id, $"紧急报修 · {x.FaultType}", $"{studentRoom(x.StudentId)}宿舍 · {member(x.StudentId)}",
                            repairStatus(x.Status), time(x.SubmittedAt), x.Description, Route: "处理报修")));
                rows.AddRange(s.Feedbacks.OrderByDescending(x => x.SubmittedAt).Take(3).Select(x =>
                    new AdminRow(x.Id, $"最近反馈 · {x.Title}", member(x.StudentId),
                        x.Status == FeedbackStatus.Pending ? "待回复" : "已回复", time(x.SubmittedAt),
                        x.Content, Route: "学生反馈")));
                break;
            case AdminPageKind.Dorms:
                if (_selectedDormId is not Guid dormId)
                {
                    rows.AddRange(s.Dorms.OrderBy(x => x.RoomNumber).Select(x => new AdminRow(x.Id,
                        $"{x.RoomNumber}宿舍", $"{x.Floor}层 · 已住{x.Members.Count}/{x.Capacity}人", x.Status, "",
                        $"楼栋：{x.BuildingName}\n房间：{x.RoomNumber}\n楼层：{x.Floor}层\n简介：{x.Description}\n人数：{x.Members.Count}/{x.Capacity}",
                        CanDelete: true)));
                }
                else
                {
                    var dorm = s.Dorms.First(x => x.Id == dormId);
                    Stats.Add(new("宿舍", $"{dorm.BuildingName}{dorm.RoomNumber}", "宿舍信息管理"));
                    Stats.Add(new("楼层", $"{dorm.Floor}层", "宿舍信息管理"));
                    Stats.Add(new("入住", $"{dorm.Members.Count}/{dorm.Capacity}", "总学生名单"));
                    Stats.Add(new("状态", dorm.Status, "宿舍信息管理"));
                    Stats.Add(new("简介", dorm.Description, "宿舍信息管理"));
                    rows.AddRange(dorm.Members.Select(x => new AdminRow(x.Id, x.Name,
                        $"学号：{x.StudentNumber} · {x.AccommodationStatus}", x.AccommodationStatus,
                        time(x.MoveInAt), $"姓名：{x.Name}\n学号：{x.StudentNumber}\n手机号：{x.PhoneNumber ?? "未填写"}\n备注：{x.Remark ?? "无"}\n宿舍：{dorm.RoomNumber}\n入住：{time(x.MoveInAt)}\n状态：{x.AccommodationStatus}",
                        "修改成员", true)));
                }
                break;
            case AdminPageKind.Roster:
                rows.AddRange(s.Dorms.SelectMany(d => d.Members.Select(x => new AdminRow(x.Id, x.Name,
                    $"学号：{x.StudentNumber} · {d.RoomNumber}宿舍", x.AccommodationStatus, time(x.MoveInAt),
                    $"姓名：{x.Name}\n学号：{x.StudentNumber}\n手机号：{x.PhoneNumber ?? "未填写"}\n备注：{x.Remark ?? "无"}\n宿舍：{d.BuildingName}{d.RoomNumber}\n入住：{time(x.MoveInAt)}\n状态：{x.AccommodationStatus}",
                    "进入宿舍", DormId: d.Id))));
                break;
            case AdminPageKind.Announcements:
                rows.AddRange(s.Announcements.OrderByDescending(x => x.PublishedAt).Select(x =>
                {
                    var targets = s.AnnouncementRecipients.Where(r => r.AnnouncementId == x.Id).Select(r => r.DormId).ToHashSet();
                    var students = s.Dorms.Where(d => targets.Contains(d.Id)).SelectMany(d => d.Members).Select(m => m.Id).ToHashSet();
                    var reads = s.AnnouncementReads.Count(r => r.AnnouncementId == x.Id && students.Contains(r.StudentId));
                    var targetText = string.Join("、", s.Dorms.Where(d => targets.Contains(d.Id)).Select(d => d.RoomNumber));
                    return new AdminRow(x.Id, x.Title, $"接收：{targetText} · 已读{reads}/{students.Count}", "公告",
                        time(x.PublishedAt), $"标题：{x.Title}\n正文：{x.Body}\n发布：{x.PublisherName}\n时间：{time(x.PublishedAt)}\n接收宿舍：{targetText}\n已读人数：{reads}/{students.Count}",
                        CanDelete: true);
                }));
                break;
            case AdminPageKind.Repairs:
                var repairs = SelectedSort == "紧急程度"
                    ? s.Repairs.OrderByDescending(x => x.Urgency).ThenByDescending(x => x.SubmittedAt)
                    : s.Repairs.OrderByDescending(x => x.SubmittedAt);
                rows.AddRange(repairs.Select(x =>
                {
                    var history = s.RepairProgress.Where(p => p.RepairId == x.Id).OrderBy(p => p.CreatedAt)
                        .Select(p => $"{time(p.CreatedAt)}  {repairStatus(p.Status)}  {p.Note}");
                    return new AdminRow(x.Id, x.FaultType,
                        $"{studentRoom(x.StudentId)}宿舍 · {member(x.StudentId)} · 紧急程度：{x.Urgency switch { RepairUrgency.High => "高", RepairUrgency.Low => "低", _ => "普通" }}",
                        repairStatus(x.Status), time(x.SubmittedAt),
                        $"位置：{x.Location}\n故障类型：{x.FaultType}\n描述：{x.Description}\n学生：{member(x.StudentId)}\n宿舍：{studentRoom(x.StudentId)}\n紧急程度：{x.Urgency}\n提交：{time(x.SubmittedAt)}\n状态：{repairStatus(x.Status)}\n处理记录：\n{string.Join("\n", history)}",
                        x.Status == RepairStatus.Pending ? "受理" : x.Status == RepairStatus.InProgress ? "处理" : null,
                        ImagePath: x.ImagePath);
                }));
                break;
            case AdminPageKind.Violations:
                rows.AddRange(s.Violations.OrderByDescending(x => x.OccurredAt).Select(x => new AdminRow(x.Id,
                    x.Type, $"{room(x.DormId)}宿舍 · {x.Description}",
                    x.Status == ViolationStatus.Pending ? "待处理" : "已处理", time(x.OccurredAt),
                    $"宿舍：{room(x.DormId)}\n类型：{x.Type}\n发生：{time(x.OccurredAt)}\n说明：{x.Description}\n状态：{(x.Status == ViolationStatus.Pending ? "待处理" : "已处理")}",
                    "修改", true)));
                break;
            case AdminPageKind.Feedback:
                rows.AddRange(s.Feedbacks.OrderByDescending(x => x.SubmittedAt).Select(x => new AdminRow(x.Id,
                    x.Title, $"{x.Type} · {member(x.StudentId)} · {studentRoom(x.StudentId)}宿舍",
                    x.Status == FeedbackStatus.Pending ? "待回复" : "已回复", time(x.SubmittedAt),
                    $"标题：{x.Title}\n类型：{x.Type}\n学生：{member(x.StudentId)}\n宿舍：{studentRoom(x.StudentId)}\n提交：{time(x.SubmittedAt)}\n内容：{x.Content}\n状态：{(x.Status == FeedbackStatus.Pending ? "待回复" : "已回复")}\n回复：{x.ManagerReply ?? "暂无"}\n回复时间：{(x.RepliedAt is DateTimeOffset replied ? time(replied) : "暂无")}",
                    x.Status == FeedbackStatus.Pending ? "回复" : null, ImagePath: x.ImageDataUrl)));
                break;
        }
        IEnumerable<AdminRow> filtered = rows;
        if (!string.IsNullOrWhiteSpace(SearchText))
            filtered = filtered.Where(x => (x.Title + x.Subtitle + x.Details).Contains(SearchText.Trim(), StringComparison.OrdinalIgnoreCase));
        if (SelectedFilter != "全部" && !IsDormDetail)
            filtered = filtered.Where(x => Kind switch
            {
                AdminPageKind.Dorms => x.Subtitle.Contains(SelectedFilter, StringComparison.Ordinal),
                AdminPageKind.Roster => x.Subtitle.Contains($"{SelectedFilter}宿舍", StringComparison.Ordinal),
                AdminPageKind.Violations => x.Status == SelectedFilter || x.Title == SelectedFilter,
                _ => x.Status == SelectedFilter
            });
        Rows.Clear();
        foreach (var row in filtered) Rows.Add(row);
        OnPropertyChanged(nameof(HasStats));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(IsDormDetail));
        OnPropertyChanged(nameof(CanCreate));
        OnPropertyChanged(nameof(CreateLabel));
        OnPropertyChanged(nameof(CanEditDorm));
        OnPropertyChanged(nameof(CanBack));
        OnPropertyChanged(nameof(CanBulkCreate));
        OnPropertyChanged(nameof(HasSearch));
        OnPropertyChanged(nameof(HasFilter));
        OnPropertyChanged(nameof(ShowQueryPanel));
    }
}
