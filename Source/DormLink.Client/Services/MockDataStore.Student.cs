using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DormLink.Contracts;

namespace DormLink.Client.Services;

public sealed partial class MockDataStore
{
    private static readonly object PlaceholderImageGate = new();
    private readonly object _gate = new();
    private readonly TimeProvider _clock;
    private readonly Dictionary<string, Guid> _accountBindings = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Guid, string> _studentPasswords = [];
    private readonly HashSet<(Guid StudentId, Guid ItemId)> _readAffairs = [];
    private readonly HashSet<(Guid StudentId, Guid ItemId)> _readExpenses = [];
    private readonly HashSet<(Guid StudentId, Guid ItemId)> _readAnnouncements = [];
    private readonly Dictionary<(Guid StudentId, Guid AnnouncementId), DateTimeOffset> _announcementReadTimes = [];
    private readonly HashSet<(Guid StudentId, Guid ItemId)> _readNotifications = [];
    private readonly HashSet<(Guid ScheduleId, DateOnly Date, Guid MemberId)> _reminderDates = [];
    private DormInfoDto _dorm = null!;
    private List<DormInfoDto> _dorms = [];
    private BuildingDto _building = null!;
    private List<AnnouncementRecipientDto> _announcementRecipients = [];
    private List<RepairProgressDto> _repairProgress = [];
    private List<ViolationRecordDto> _violations = [];
    private Guid _currentStudentId;
    private string _currentAccount = "";
    private List<AffairDto> _affairs = [];
    private List<ExpenseDto> _expenses = [];
    private List<DormMomentDto> _moments = [];
    private List<RotationScheduleDto> _rotations = [];
    private List<NotificationDto> _notifications = [];
    private List<SharedResourceDto> _resources = [];
    private List<RepairOrderDto> _repairs = [];
    private List<AnnouncementDto> _announcements = [];
    private List<FeedbackDto> _feedbacks = [];
    private List<RotationCompletionDto> _rotationCompletions = [];
    private DormInfoDto CurrentDorm => _dorms.First(x => x.Members.Any(m => m.Id == _currentStudentId));
    private bool InCurrentDorm(Guid memberId) => CurrentDorm.Members.Any(x => x.Id == memberId);
    private bool OwnRotation(RotationScheduleDto schedule) =>
        schedule.DormId == CurrentDorm.Id || schedule.DormId == Guid.Empty && InCurrentDorm(schedule.CreatorId);
    private void RequireCurrentDormMember(Guid memberId)
    {
        if (!InCurrentDorm(memberId)) throw new InvalidOperationException("只能访问本宿舍内部数据。");
    }

    public MockDataStore(TimeProvider? clock = null)
    {
        _clock = clock ?? TimeProvider.System;
        Seed();
    }
    public event EventHandler? Changed;

    public Task<IReadOnlyList<MemberDto>> GetDemoMembersAsync()
    {
        lock (_gate) return Task.FromResult<IReadOnlyList<MemberDto>>(_dorms.SelectMany(x => x.Members).ToArray());
    }

    public Task SelectStudentAsync(string account, Guid memberId) => Change(() =>
    {
        var name = account.Trim();
        if (name.Length == 0) throw new ArgumentException("请选择演示学生并填写账号。");
        if (!_dorms.Any(x => x.Members.Any(m => m.Id == memberId))) throw new ArgumentException("所选学生不属于管理范围内的宿舍。");
        if (_accountBindings.TryGetValue(name, out var existing) && existing != memberId)
            throw new InvalidOperationException("该账号已绑定另一名演示学生，请选择原成员。关闭客户端后演示绑定会重置。");
        _accountBindings[name] = memberId;
        _currentAccount = name;
        _currentStudentId = memberId;
        EnsureTodayReminder();
    });

    public Task<MemberDto> LoginStudentAsync(string studentNumber, string password)
    {
        MemberDto member;
        lock (_gate)
        {
            member = _dorms.SelectMany(x => x.Members)
                .FirstOrDefault(x => x.StudentNumber == studentNumber.Trim())
                ?? throw new InvalidOperationException("学号或密码错误。");
            if (!_studentPasswords.TryGetValue(member.Id, out var stored) || stored != password)
                throw new InvalidOperationException("学号或密码错误。");
            _currentStudentId = member.Id;
            _currentAccount = member.StudentNumber;
            EnsureTodayReminder();
        }
        Changed?.Invoke(this, EventArgs.Empty);
        return Task.FromResult(member);
    }

    public Task ChangeMyPasswordAsync(string oldPassword, string newPassword) => Change(() =>
    {
        if (!_studentPasswords.TryGetValue(_currentStudentId, out var stored) || stored != oldPassword)
            throw new ArgumentException("原密码不正确。");
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length < 6)
            throw new ArgumentException("新密码至少需要6个字符。");
        if (newPassword == oldPassword) throw new ArgumentException("新密码不能与原密码相同。");
        _studentPasswords[_currentStudentId] = newPassword;
    });

    private static string InitialStudentPassword(string studentNumber) =>
        "DL@" + (studentNumber.Length <= 6 ? studentNumber : studentNumber[^6..]);

    public Task<StudentSnapshot> GetSnapshotAsync()
    {
        StudentSnapshot snapshot;
        bool reminderAdded;
        lock (_gate)
        {
            reminderAdded = EnsureTodayReminder();
            var memberId = _currentStudentId;
            var dorm = CurrentDorm;
            var members = dorm.Members.Select(x => x.Id).ToHashSet();
            var rotations = _rotations.Where(x => x.DormId == dorm.Id ||
                x.DormId == Guid.Empty && members.Contains(x.CreatorId)).ToArray();
            snapshot = new StudentSnapshot(memberId, dorm,
                _affairs.Where(x => members.Contains(x.PublisherId)).Select(x => x with { IsRead = IsRead(_readAffairs, x.Id) }).ToArray(),
                _expenses.Where(x => members.Contains(x.CreatorId)).Select(x => x with { IsRead = IsRead(_readExpenses, x.Id) }).ToArray(),
                _moments.Where(x => members.Contains(x.PublisherId)).ToArray(),
                rotations,
                _notifications.Where(IsVisibleNotification)
                    .Select(x => x with { IsRead = IsRead(_readNotifications, x.Id) }).ToArray(),
                _resources.Where(x => members.Contains(x.PublisherId)).ToArray(), _repairs.Where(x => x.StudentId == memberId).ToArray(),
                _announcements.Where(x => _announcementRecipients.Any(r => r.AnnouncementId == x.Id && r.DormId == dorm.Id))
                    .Select(x => x with { IsRead = IsRead(_readAnnouncements, x.Id) }).ToArray(),
                _feedbacks.Where(x => x.StudentId == memberId).ToArray(),
                _rotationCompletions.Where(x => rotations.Any(r => r.Id == x.ScheduleId)).ToArray(), _currentAccount, Today);
        }
        if (reminderAdded) Changed?.Invoke(this, EventArgs.Empty);
        return Task.FromResult(snapshot);
    }

    public Task AddAffairAsync(CreateAffairRequest request) => Change(() =>
    {
        Require(request.Title, "事务标题");
        var affair = new AffairDto(Guid.NewGuid(), request.Title.Trim(), request.Description.Trim(), _currentStudentId,
            _clock.GetLocalNow(), AffairStatus.Unhandled, null, null, null, false, null, true);
        _affairs.Insert(0, affair);
        _readAffairs.Add((_currentStudentId, affair.Id));
        Notify("新公共事务", affair.Title, NotificationType.Affair, "公共事务", affair.Id);
    });

    public Task MarkAffairReadAsync(Guid id) => Change(() =>
    {
        var index = _affairs.FindIndex(x => x.Id == id);
        if (index < 0) throw new InvalidOperationException("事务不存在。");
        RequireCurrentDormMember(_affairs[index].PublisherId);
        _readAffairs.Add((_currentStudentId, id));
        MarkRelatedNotificationsRead(id, NotificationType.Affair);
    });

    public Task AdvanceAffairAsync(Guid id, CompleteAffairRequest? completion = null) => Change(() =>
    {
        var index = _affairs.FindIndex(x => x.Id == id);
        if (index < 0) throw new InvalidOperationException("事务不存在。");
        var old = _affairs[index];
        RequireCurrentDormMember(old.PublisherId);
        var next = old.Status == AffairStatus.Unhandled ? AffairStatus.InProgress : AffairStatus.Completed;
        if (!AffairRules.CanTransition(old.Status, next)) throw new InvalidOperationException("事务状态不能继续变化。");
        if (old.Status == AffairStatus.InProgress && old.HandlerId != _currentStudentId)
            throw new InvalidOperationException("只能由正在处理该事务的成员标记完成。");
        if (next == AffairStatus.Completed && completion?.HasExpense == true &&
            (completion.ExpenseAmount is null or <= 0 || completion.ExpenseAmount != decimal.Round(completion.ExpenseAmount.Value, 2)))
            throw new ArgumentException("费用金额必须大于零，且最多两位小数。");
        _affairs[index] = old with
        {
            Status = next,
            HandlerId = old.HandlerId ?? _currentStudentId,
            CompletedById = next == AffairStatus.Completed ? _currentStudentId : null,
            CompletedAt = next == AffairStatus.Completed ? _clock.GetLocalNow() : null,
            HasExpense = next == AffairStatus.Completed && completion?.HasExpense == true,
            ExpenseAmount = next == AffairStatus.Completed ? completion?.ExpenseAmount : null,
            IsRead = true
        };
        _readAffairs.Add((_currentStudentId, id));
        MarkRelatedNotificationsRead(id, NotificationType.Affair);
        Notify("公共事务更新", old.Title, NotificationType.Affair, "公共事务", id);
    });

    public Task DeleteAffairAsync(Guid id) => Change(() =>
    {
        var item = _affairs.Single(x => x.Id == id);
        RequireCurrentDormMember(item.PublisherId);
        if (item.PublisherId != _currentStudentId || item.Status == AffairStatus.Completed)
            throw new InvalidOperationException("只能删除自己发布且未完成的事务。");
        _affairs.Remove(item);
        _notifications.RemoveAll(x => x.Type == NotificationType.Affair && x.TargetId == id);
    });

    public Task AddExpenseAsync(CreateExpenseRequest request) => Change(() =>
    {
        Require(request.Name, "支出名称");
        if (!CurrentDorm.Members.Any(x => x.Id == request.PayerId) || request.ParticipantIds.Any(id => !CurrentDorm.Members.Any(x => x.Id == id)))
            throw new ArgumentException("请选择本宿舍成员。");
        var shares = ExpenseSplitter.Split(request.Amount, request.ParticipantIds);
        if (request.RelatedAffairId is Guid affairId &&
            !_affairs.Any(x => x.Id == affairId && InCurrentDorm(x.PublisherId)))
            throw new ArgumentException("关联事务不属于本宿舍。");
        var expense = new ExpenseDto(Guid.NewGuid(), request.Name.Trim(), request.Amount, request.PayerId,
            request.ParticipantIds.ToArray(), shares.Select(x => x with { Id = Guid.NewGuid(), IsSettled = x.MemberId == request.PayerId }).ToArray(),
            _clock.GetLocalNow(), request.RelatedAffairId, _currentStudentId, true);
        _expenses.Insert(0, expense);
        _readExpenses.Add((_currentStudentId, expense.Id));
        Notify("新增费用分摊", expense.Name, NotificationType.Expense, "共同账本", expense.Id, expense.ParticipantIds);
    });

    public Task MarkExpenseReadAsync(Guid id) => Change(() =>
    {
        var index = _expenses.FindIndex(x => x.Id == id);
        if (index < 0) throw new InvalidOperationException("账目不存在。");
        RequireCurrentDormMember(_expenses[index].CreatorId);
        _readExpenses.Add((_currentStudentId, id));
        MarkRelatedNotificationsRead(id, NotificationType.Expense);
    });

    public Task SettleExpenseShareAsync(Guid expenseId, Guid shareId) => Change(() =>
    {
        var index = _expenses.FindIndex(x => x.Id == expenseId);
        if (index < 0) throw new InvalidOperationException("账目不存在。");
        var expense = _expenses[index];
        RequireCurrentDormMember(expense.CreatorId);
        var share = expense.Shares.FirstOrDefault(x => x.Id == shareId);
        if (share is null || (share.MemberId != _currentStudentId && expense.PayerId != _currentStudentId))
            throw new InvalidOperationException("无权结清该分摊。");
        if (share.IsSettled) throw new InvalidOperationException("该分摊已结清。");
        _expenses[index] = expense with { Shares = expense.Shares.Select(x => x.Id == shareId ? x with { IsSettled = true } : x).ToArray() };
    });

    public Task DeleteExpenseAsync(Guid id) => Change(() =>
    {
        var item = _expenses.Single(x => x.Id == id);
        RequireCurrentDormMember(item.CreatorId);
        if (item.CreatorId != _currentStudentId) throw new InvalidOperationException("只能删除自己创建的账目。");
        _expenses.Remove(item);
        _notifications.RemoveAll(x => x.Type == NotificationType.Expense && x.TargetId == id);
    });

    public Task AddMomentAsync(CreateMomentRequest request) => Change(() =>
    {
        if (string.IsNullOrWhiteSpace(request.Content) && string.IsNullOrWhiteSpace(request.ImagePath))
            throw new ArgumentException("请填写文字或选择图片。");
        _moments.Insert(0, new(Guid.NewGuid(), _currentStudentId, request.Content.Trim(), _clock.GetLocalNow(), request.ImagePath));
    });

    public Task DeleteMomentAsync(Guid id) => Change(() =>
    {
        var item = _moments.Single(x => x.Id == id);
        RequireCurrentDormMember(item.PublisherId);
        if (item.PublisherId != _currentStudentId) throw new InvalidOperationException("只能删除自己发布的宿舍时刻。");
        _moments.Remove(item);
    });

    public Task PublishRotationAsync(CreateRotationRequest request) => Change(() =>
    {
        ValidateRotation(request);
        var oldIds = _rotations.Where(OwnRotation).Select(x => x.Id).ToHashSet();
        _rotations.RemoveAll(x => oldIds.Contains(x.Id));
        _rotationCompletions.RemoveAll(x => oldIds.Contains(x.ScheduleId));
        _notifications.RemoveAll(x => x.Type == NotificationType.Rotation && x.TargetId is Guid id && oldIds.Contains(id));
        _reminderDates.RemoveWhere(x => oldIds.Contains(x.ScheduleId));
        var rotation = new RotationScheduleDto(Guid.NewGuid(), request.TaskName.Trim(), request.MemberIds.ToArray(),
            request.StartDate.Date, _currentStudentId, true, CurrentDorm.Id);
        _rotations.Add(rotation);
        EnsureTodayReminder();
    });

    public Task MarkRotationReadAsync(Guid id) => Change(() =>
    {
        var index = _rotations.FindIndex(x => x.Id == id);
        if (index < 0 || !OwnRotation(_rotations[index])) throw new InvalidOperationException("轮值计划不存在。");
        MarkRelatedNotificationsRead(id, NotificationType.Rotation);
    });

    public Task CompleteTodayRotationAsync(Guid id) => Change(() =>
    {
        var schedule = _rotations.FirstOrDefault(x => x.Id == id)
            ?? throw new InvalidOperationException("轮值计划不存在。");
        if (!OwnRotation(schedule)) throw new InvalidOperationException("轮值计划不属于本宿舍。");
        var today = Today;
        var entry = RotationGenerator.ForDate(schedule, today);
        if (entry?.MemberId != _currentStudentId)
            throw new InvalidOperationException("只有今天轮到的本人可以标记完成。");
        if (_rotationCompletions.Any(x => x.ScheduleId == id && x.Date == today))
            throw new InvalidOperationException("今天的轮值已经完成，不能重复提交。");
        _rotationCompletions.Add(new(id, today, _currentStudentId, _clock.GetLocalNow()));
        MarkRelatedNotificationsRead(id, NotificationType.Rotation);
    });

    public Task ClearRotationsAsync() => Change(() =>
    {
        var ids = _rotations.Where(OwnRotation).Select(x => x.Id).ToHashSet();
        _rotations.RemoveAll(x => ids.Contains(x.Id));
        _rotationCompletions.RemoveAll(x => ids.Contains(x.ScheduleId));
        _notifications.RemoveAll(x => x.Type == NotificationType.Rotation && x.TargetId is Guid id && ids.Contains(id));
        _reminderDates.RemoveWhere(x => ids.Contains(x.ScheduleId));
    });
    public Task MarkNotificationReadAsync(Guid id) => Change(() =>
    {
        if (_notifications.Any(x => x.Id == id && IsVisibleNotification(x)))
            _readNotifications.Add((_currentStudentId, id));
    });
    public Task MarkAllNotificationsReadAsync() => Change(() =>
    {
        foreach (var item in _notifications.Where(IsVisibleNotification))
            _readNotifications.Add((_currentStudentId, item.Id));
    });

    public Task AddResourceAsync(CreateResourceRequest request) => Change(() =>
    {
        Require(request.Name, "资源名称");
        _resources.Insert(0, new(Guid.NewGuid(), request.Name.Trim(), request.Description.Trim(),
            request.LinkOrFilePath, _currentStudentId, _clock.GetLocalNow()));
    });

    public Task DeleteResourceAsync(Guid id) => Change(() =>
    {
        var item = _resources.Single(x => x.Id == id);
        RequireCurrentDormMember(item.PublisherId);
        if (item.PublisherId != _currentStudentId) throw new InvalidOperationException("只能删除自己发布的资源。");
        _resources.Remove(item);
    });

    public Task AddRepairAsync(CreateRepairRequest request) => Change(() =>
    {
        Require(request.Location, "故障位置");
        Require(request.FaultType, "故障类型");
        Require(request.Description, "问题描述");
        _repairs.Insert(0, new(Guid.NewGuid(), _currentStudentId, request.Location.Trim(), request.FaultType.Trim(),
            request.Description.Trim(), request.Urgency, request.ImagePath, _clock.GetLocalNow(),
            RepairStatus.Pending, null, _clock.GetLocalNow(), true, CurrentDorm.Id));
    });

    public Task MarkRepairReadAsync(Guid id) => Change(() =>
    {
        var index = _repairs.FindIndex(x => x.Id == id && x.StudentId == _currentStudentId);
        if (index < 0) throw new InvalidOperationException("报修记录不存在。");
        if (_repairs[index].Status != RepairStatus.Completed) return;
        _repairs[index] = _repairs[index] with { IsRead = true };
        MarkRelatedNotificationsRead(id, NotificationType.Repair);
    });

    public Task DeleteRepairAsync(Guid id) => Change(() =>
    {
        var item = _repairs.Single(x => x.Id == id);
        if (item.StudentId != _currentStudentId || item.Status != RepairStatus.Pending)
            throw new InvalidOperationException("只能删除自己尚未受理的报修。");
        _repairs.Remove(item);
    });

    public Task MarkAnnouncementReadAsync(Guid id) => Change(() =>
    {
        var index = _announcements.FindIndex(x => x.Id == id);
        if (index < 0 || !_announcementRecipients.Any(x => x.AnnouncementId == id && x.DormId == CurrentDorm.Id))
            throw new InvalidOperationException("公告不在本宿舍的接收范围内。");
        _readAnnouncements.Add((_currentStudentId, id));
        _announcementReadTimes[(_currentStudentId, id)] = _clock.GetLocalNow();
        MarkRelatedNotificationsRead(id, NotificationType.Announcement);
    });

    public Task AddFeedbackAsync(CreateFeedbackRequest request) => Change(() =>
    {
        Require(request.Title, "反馈标题");
        Require(request.Type, "反馈类型");
        Require(request.Content, "详细内容");
        _feedbacks.Insert(0, new(Guid.NewGuid(), _currentStudentId, request.Title.Trim(), request.Type.Trim(),
            request.Content.Trim(), _clock.GetLocalNow(), FeedbackStatus.Pending, null, null, true, CurrentDorm.Id, request.ImageDataUrl));
    });

    public Task MarkFeedbackReadAsync(Guid id) => Change(() =>
    {
        var index = _feedbacks.FindIndex(x => x.Id == id && x.StudentId == _currentStudentId);
        if (index < 0) throw new InvalidOperationException("反馈记录不存在。");
        if (_feedbacks[index].Status != FeedbackStatus.Replied) return;
        _feedbacks[index] = _feedbacks[index] with { IsRead = true };
        MarkRelatedNotificationsRead(id, NotificationType.Feedback);
    });

    public Task DeleteFeedbackAsync(Guid id) => Change(() =>
    {
        var item = _feedbacks.Single(x => x.Id == id);
        if (item.StudentId != _currentStudentId || item.Status != FeedbackStatus.Pending)
            throw new InvalidOperationException("只能删除自己尚未回复的反馈。");
        _feedbacks.Remove(item);
    });

    public Task ResetAsync() => Change(() =>
    {
        var studentId = _currentStudentId;
        var account = _currentAccount;
        Seed();
        if (_dorms.Any(x => x.Members.Any(m => m.Id == studentId)))
        {
            _currentStudentId = studentId;
            _currentAccount = account;
        }
        EnsureTodayReminder();
    });

    private Task Change(Action action)
    {
        lock (_gate) action();
        Changed?.Invoke(this, EventArgs.Empty);
        return Task.CompletedTask;
    }

    private void Notify(string title, string summary, NotificationType type, string target, Guid targetId,
        IEnumerable<Guid>? recipients = null)
    {
        foreach (var memberId in (recipients ?? CurrentDorm.Members.Select(x => x.Id)).Distinct().Where(x => x != _currentStudentId))
            _notifications.Insert(0, new(Guid.NewGuid(), title, summary, type, _clock.GetLocalNow(),
                false, target, targetId, memberId));
    }

    private void MarkRelatedNotificationsRead(Guid targetId, NotificationType type)
    {
        foreach (var notification in _notifications.Where(x => x.Type == type && x.TargetId == targetId &&
                     (x.RecipientId is null || x.RecipientId == _currentStudentId)))
            _readNotifications.Add((_currentStudentId, notification.Id));
    }

    private bool IsVisibleNotification(NotificationDto item)
    {
        if (item.RecipientId is Guid recipient && recipient != _currentStudentId) return false;
        var dorm = CurrentDorm;
        return item.Type switch
        {
            NotificationType.Announcement => item.TargetId is Guid announcementId &&
                _announcementRecipients.Any(x => x.AnnouncementId == announcementId && x.DormId == dorm.Id),
            NotificationType.Affair => item.TargetId is Guid affairId &&
                _affairs.Any(x => x.Id == affairId && InCurrentDorm(x.PublisherId)),
            NotificationType.Expense => item.TargetId is Guid expenseId &&
                _expenses.Any(x => x.Id == expenseId && InCurrentDorm(x.CreatorId)),
            NotificationType.Rotation => item.TargetId is Guid rotationId &&
                _rotations.Any(x => x.Id == rotationId && OwnRotation(x)),
            _ => true
        };
    }

    private bool IsRead(HashSet<(Guid StudentId, Guid ItemId)> readSet, Guid itemId) =>
        readSet.Contains((_currentStudentId, itemId));

    private DateOnly Today => DateOnly.FromDateTime(_clock.GetLocalNow().DateTime);

    private bool EnsureTodayReminder()
    {
        var today = Today;
        var added = false;
        foreach (var schedule in _rotations.Where(OwnRotation))
        {
            var entry = RotationGenerator.ForDate(schedule, today);
            if (entry?.MemberId != _currentStudentId ||
                _rotationCompletions.Any(x => x.ScheduleId == schedule.Id && x.Date == today) ||
                !_reminderDates.Add((schedule.Id, today, _currentStudentId))) continue;
            _notifications.Insert(0, new(Guid.NewGuid(), "今日轮值提醒", $"今天轮到你：{schedule.TaskName}。",
                NotificationType.Rotation, _clock.GetLocalNow(), false, "轮值日程", schedule.Id, _currentStudentId));
            added = true;
        }
        return added;
    }

    private static void Require(string value, string label)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException($"{label}不能为空。");
    }

    private void ValidateRotation(CreateRotationRequest request)
    {
        Require(request.TaskName, "轮值事项");
        if (request.MemberIds.Count == 0 || request.MemberIds.Distinct().Count() != request.MemberIds.Count ||
            request.MemberIds.Any(id => !CurrentDorm.Members.Any(x => x.Id == id)))
            throw new ArgumentException("请选择不重复的宿舍成员。");
    }

    private void Seed()
    {
        var now = _clock.GetLocalNow();
        var ids = new[]
        {
            Guid.Parse("11111111-1111-1111-1111-111111111111"),
            Guid.Parse("22222222-2222-2222-2222-222222222222"),
            Guid.Parse("33333333-3333-3333-3333-333333333333"),
            Guid.Parse("44444444-4444-4444-4444-444444444444")
        };
        _currentStudentId = ids[0];
        _currentAccount = "本地演示：2024010401";
        _readAffairs.Clear();
        _readExpenses.Clear();
        _readAnnouncements.Clear();
        _announcementReadTimes.Clear();
        _readNotifications.Clear();
        _reminderDates.Clear();
        _rotationCompletions = [];
        var buildingId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var dorm412 = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        var dorm413 = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
        _building = new(buildingId, "5栋", "张老师");
        _dorm = new("5栋", "412", "一起生活、一起分担。宿舍信息由宿管维护。", new[]
        {
            new MemberDto(ids[0], "林晨", "2024010401", "#5465D9", now.AddYears(-2), dorm412),
            new MemberDto(ids[1], "周雨", "2024010402", "#21A591", now.AddYears(-2), dorm412),
            new MemberDto(ids[2], "陈宇", "2024010403", "#E59B45", now.AddYears(-2), dorm412),
            new MemberDto(ids[3], "王可", "2024010404", "#B279C8", now.AddYears(-2), dorm412)
        }, dorm412, 4, 4);
        _dorms =
        [
            _dorm,
            new DormInfoDto("5栋", "413", "安静学习、共同生活。", new[]
            {
                new MemberDto(Guid.Parse("55555555-5555-5555-5555-555555555555"), "许宁", "2024010405", "#3D88B8", now.AddYears(-1), dorm413),
                new MemberDto(Guid.Parse("66666666-6666-6666-6666-666666666666"), "赵一诺", "2024010406", "#AF7B53", now.AddYears(-1), dorm413)
            }, dorm413, 4, 4)
        ];
        _studentPasswords.Clear();
        foreach (var member in _dorms.SelectMany(x => x.Members))
            _studentPasswords[member.Id] = InitialStudentPassword(member.StudentNumber);
        _affairs =
        [
            new(Guid.NewGuid(), "整理公共书架", "把借阅书籍分类归位。", ids[0], now.AddHours(-3), AffairStatus.Unhandled, null, null, null, false, null, true),
            new(Guid.NewGuid(), "更换饮水机滤芯", "先确认型号，再购买滤芯。", ids[1], now.AddDays(-1), AffairStatus.InProgress, ids[2], null, null, false, null, false),
            new(Guid.NewGuid(), "打扫公共区域", "完成周末大扫除。", ids[2], now.AddDays(-4), AffairStatus.Completed, ids[3], ids[3], now.AddDays(-2), false, null, true)
        ];
        _expenses =
        [
            Expense("公共清洁用品", 42.50m, ids[0], ids, now.AddDays(-2), ids[0], true),
            Expense("饮用水", 36m, ids[1], ids, now.AddDays(-5), ids[1], false),
            Expense("电费充值", 81.25m, ids[2], ids, now.AddDays(-8), ids[2], true),
            Expense("桌面收纳盒", 29.90m, ids[3], ids[..3], now.AddDays(-12), ids[0], true)
        ];
        _moments =
        [
            new(Guid.NewGuid(), ids[0], "开学后的第一张宿舍合照。", now.AddDays(-2), CreatePlaceholderImage()),
            new(Guid.NewGuid(), ids[1], "今晚一起把书架整理好了。", now.AddDays(-7), null),
            new(Guid.NewGuid(), ids[2], "期中周结束，大家辛苦啦。", now.AddDays(-15), null)
        ];
        _rotations = [new(Guid.NewGuid(), "清理公共区域", ids, now.Date.AddDays(-2), ids[0], true, dorm412)];
        _resources =
        [
            new(Guid.NewGuid(), "校园网使用指南", "宿舍网络连接说明。", "https://example.com", ids[0], now.AddDays(-1)),
            new(Guid.NewGuid(), "课程资料索引", "常用课程资料目录。", "https://example.org", ids[1], now.AddDays(-4)),
            new(Guid.NewGuid(), "工具箱位置", "螺丝刀、卷尺放在入门柜。", null, ids[2], now.AddDays(-9))
        ];
        _repairs =
        [
            new(Guid.NewGuid(), ids[0], "412阳台", "水龙头", "关紧后仍有滴水。", RepairUrgency.Normal, null, now.AddDays(-1), RepairStatus.Pending, null, now.AddDays(-1), true),
            new(Guid.NewGuid(), ids[0], "412门口", "照明", "走廊灯忽明忽暗。", RepairUrgency.High, null, now.AddDays(-4), RepairStatus.InProgress, "已联系维修师傅，预计明日查看。", now.AddDays(-2), true),
            new(Guid.NewGuid(), ids[0], "412书桌", "插座", "插座接触不良。", RepairUrgency.Low, null, now.AddDays(-10), RepairStatus.Completed, "已更换插座。", now.AddDays(-7), false)
        ];
        _repairs = _repairs.Select(x => x with { DormId = dorm412 }).ToList();
        _announcements =
        [
            new(Guid.NewGuid(), "本周消防检查通知", "周五下午检查宿舍消防安全，请保持通道畅通。", "张老师", now.AddHours(-2), false),
            new(Guid.NewGuid(), "国庆期间宿舍安排", "假期留校同学请登记，并注意用电安全。", "张老师", now.AddDays(-5), false),
            new(Guid.NewGuid(), "公共区域卫生提醒", "请共同维护楼层公共区域卫生。", "李老师", now.AddDays(-12), true)
        ];
        _announcementRecipients = _announcements.SelectMany(a => _dorms.Select(d => new AnnouncementRecipientDto(a.Id, d.Id))).ToList();
        _feedbacks =
        [
            new(Guid.NewGuid(), ids[0], "希望延长自习室开放时间", "建议", "期中周晚间自习需求较多。", now.AddDays(-2), FeedbackStatus.Pending, null, null, true),
            new(Guid.NewGuid(), ids[0], "公共区域照明问题", "设施", "走廊灯光偏暗。", now.AddDays(-8), FeedbackStatus.Replied, "已安排检查照明。", now.AddDays(-5), false)
        ];
        _feedbacks = _feedbacks.Select(x => x with { DormId = dorm412 }).ToList();
        _repairProgress =
        [
            new(Guid.NewGuid(), _repairs[1].Id, RepairStatus.InProgress, _repairs[1].ManagerNote!, now.AddDays(-2), _building.ManagerName),
            new(Guid.NewGuid(), _repairs[2].Id, RepairStatus.Completed, _repairs[2].ManagerNote!, now.AddDays(-7), _building.ManagerName)
        ];
        _violations =
        [
            new(Guid.NewGuid(), dorm413, "晚归", now.AddDays(-3), "已提醒按时归寝。", ViolationStatus.Pending)
        ];
        _notifications =
        [
            new(Guid.NewGuid(), "宿管公告", "本周五进行消防检查。", NotificationType.Announcement, now.AddHours(-2), false, "查看公告", _announcements[0].Id),
            new(Guid.NewGuid(), "公共事务更新", "更换饮水机滤芯正在处理。", NotificationType.Affair, now.AddHours(-6), false, "公共事务", _affairs[1].Id),
            new(Guid.NewGuid(), "报修结果", "书桌插座报修已完成。", NotificationType.Repair, now.AddDays(-7), false, "故障报修", _repairs[2].Id, ids[0]),
            new(Guid.NewGuid(), "反馈回复", "宿管已回复关于公共区域照明的反馈。", NotificationType.Feedback, now.AddDays(-1), false, "意见反馈", _feedbacks[1].Id, ids[0]),
            new(Guid.NewGuid(), "费用分摊", "饮用水费用已记录到共同账本。", NotificationType.Expense, now.AddDays(-3), false, "共同账本", _expenses[1].Id)
        ];
        foreach (var member in _dorm.Members)
        {
            foreach (var affair in _affairs.Where(x => x.IsRead || x.PublisherId == member.Id || x.HandlerId == member.Id))
                _readAffairs.Add((member.Id, affair.Id));
            foreach (var expense in _expenses.Where(x => x.IsRead || x.CreatorId == member.Id || !x.ParticipantIds.Contains(member.Id)))
                _readExpenses.Add((member.Id, expense.Id));
            foreach (var announcement in _announcements.Where(x => x.IsRead))
            {
                _readAnnouncements.Add((member.Id, announcement.Id));
                _announcementReadTimes[(member.Id, announcement.Id)] = now;
            }
            foreach (var notification in _notifications.Where(x => x.IsRead)) _readNotifications.Add((member.Id, notification.Id));
        }
    }

    private static ExpenseDto Expense(string name, decimal amount, Guid payer, IReadOnlyList<Guid> participants,
        DateTimeOffset date, Guid creator, bool isRead) => new(Guid.NewGuid(), name, amount, payer, participants.ToArray(),
        ExpenseSplitter.Split(amount, participants).Select(x => x with { Id = Guid.NewGuid(), IsSettled = x.MemberId == payer }).ToArray(),
        date, null, creator, isRead);

    private static string CreatePlaceholderImage()
    {
        var folder = Path.Combine(AppContext.BaseDirectory, "DemoAssets");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, "moment-placeholder.png");
        lock (PlaceholderImageGate)
        {
            if (File.Exists(path)) return path;
            var pixels = new byte[480 * 240 * 4];
            for (var i = 0; i < pixels.Length; i += 4)
            {
                pixels[i] = 215; pixels[i + 1] = 185; pixels[i + 2] = 112; pixels[i + 3] = 255;
            }
            var bitmap = BitmapSource.Create(480, 240, 96, 96, PixelFormats.Bgra32, null, pixels, 480 * 4);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(path);
            encoder.Save(file);
        }
        return path;
    }
}
