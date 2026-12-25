using DormLink.Contracts;

namespace DormLink.Client.Services;

public sealed partial class MockDataStore
{
    private DormInfoDto ManagedDorm(Guid id) =>
        _dorms.FirstOrDefault(x => x.Id == id && x.BuildingName == _building.Name)
        ?? throw new InvalidOperationException("宿舍不在当前宿管的管理范围内。");

    private DormInfoDto DormOf(Guid memberId) =>
        _dorms.FirstOrDefault(x => x.BuildingName == _building.Name && x.Members.Any(m => m.Id == memberId))
        ?? throw new InvalidOperationException("学生不在当前宿管的管理范围内。");

    private static void RequireText(string? value, string label)
    {
        if (string.IsNullOrWhiteSpace(value)) throw new ArgumentException($"{label}不能为空。");
    }

    public Task<AdminSnapshot> GetAdminSnapshotAsync()
    {
        lock (_gate)
        {
            var dorms = _dorms.Where(x => x.BuildingName == _building.Name).ToArray();
            var dormIds = dorms.Select(x => x.Id).ToHashSet();
            var members = dorms.SelectMany(x => x.Members).Select(x => x.Id).ToHashSet();
            return Task.FromResult(new AdminSnapshot(_building, dorms,
                _announcements.Where(x => _announcementRecipients.Any(r => r.AnnouncementId == x.Id && dormIds.Contains(r.DormId))).ToArray(),
                _announcementRecipients.Where(x => dormIds.Contains(x.DormId)).ToArray(),
                _announcementReadTimes.Where(x => members.Contains(x.Key.StudentId))
                    .Select(x => new AnnouncementReadDto(x.Key.AnnouncementId, x.Key.StudentId, x.Value)).ToArray(),
                _repairs.Where(x => members.Contains(x.StudentId) || dormIds.Contains(x.DormId)).ToArray(),
                _repairProgress.Where(x => _repairs.Any(r => r.Id == x.RepairId &&
                    (members.Contains(r.StudentId) || dormIds.Contains(r.DormId)))).ToArray(),
                _feedbacks.Where(x => members.Contains(x.StudentId) || dormIds.Contains(x.DormId)).ToArray(),
                _violations.Where(x => dormIds.Contains(x.DormId)).ToArray()));
        }
    }

    public async Task<AdminOverviewDto> GetAdminOverviewAsync()
    {
        var s = await GetAdminSnapshotAsync();
        return new(s.Dorms.Count, s.Dorms.Sum(x => x.Members.Count),
            s.Repairs.Count(x => x.Status == RepairStatus.Pending),
            s.Repairs.Count(x => x.Status == RepairStatus.InProgress),
            s.Feedbacks.Count(x => x.Status == FeedbackStatus.Pending));
    }

    public Task<BuildingDto> GetBuildingAsync()
    {
        lock (_gate) return Task.FromResult(_building);
    }
    public Task<IReadOnlyList<DormInfoDto>> GetDormsAsync()
    {
        lock (_gate) return Task.FromResult<IReadOnlyList<DormInfoDto>>(_dorms.Where(x => x.BuildingName == _building.Name).ToArray());
    }
    public async Task BatchCreateDormsAsync(BatchCreateDormRequest request)
    {
        if (request.Dorms is not { Count: > 0 and <= 200 }) throw new ArgumentException("每次只能导入1至200间宿舍。");
        lock (_gate)
        {
            var rooms = request.Dorms.Select(x => x.RoomNumber?.Trim()).ToArray();
            var numbers = request.Dorms.SelectMany(x => x.Students ?? []).Select(x => x.StudentNumber?.Trim()).ToArray();
            if (rooms.Distinct(StringComparer.OrdinalIgnoreCase).Count() != rooms.Length ||
                rooms.Any(x => string.IsNullOrWhiteSpace(x) || _dorms.Any(d => d.RoomNumber == x)))
                throw new ArgumentException("宿舍号重复或已存在。");
            if (numbers.Distinct(StringComparer.OrdinalIgnoreCase).Count() != numbers.Length ||
                numbers.Any(x => string.IsNullOrWhiteSpace(x) || _dorms.SelectMany(d => d.Members).Any(m => m.StudentNumber == x)))
                throw new ArgumentException("学号重复或已存在。");
            foreach (var dorm in request.Dorms)
            {
                if (dorm.Floor is < 1 or > 100 || dorm.Students is null || dorm.Students.Count > 4)
                    throw new ArgumentException("楼层或宿舍人数超出允许范围。");
                foreach (var student in dorm.Students)
                {
                    RequireText(student.Name, "学生姓名");
                    if (!string.IsNullOrWhiteSpace(student.PhoneNumber) &&
                        (student.PhoneNumber.Length != 11 || !student.PhoneNumber.All(char.IsDigit)))
                        throw new ArgumentException("手机号应为11位数字。");
                }
            }
        }
        foreach (var dorm in request.Dorms) await CreateDormAsync(dorm);
    }
    public Task CreateDormAsync(CreateDormRequest request) => Change(() =>
    {
        RequireText(request.RoomNumber, "宿舍号");
        var room = request.RoomNumber.Trim();
        if (_dorms.Any(x => x.BuildingName == _building.Name &&
            x.RoomNumber.Equals(room, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("当前宿舍楼已有相同宿舍号。");
        if (request.Floor < 1 || request.Floor > 100) throw new ArgumentException("楼层须在1至100之间。");
        if (request.Students is null || request.Students.Count > 4)
            throw new ArgumentException("每间宿舍最多4名学生。");
        foreach (var student in request.Students)
        {
            RequireText(student.Name, "学生姓名");
            RequireText(student.StudentNumber, "学生学号");
        }
        var numbers = request.Students.Select(x => x.StudentNumber.Trim()).ToArray();
        if (numbers.Distinct(StringComparer.OrdinalIgnoreCase).Count() != numbers.Length ||
            _dorms.SelectMany(x => x.Members).Any(x => numbers.Contains(x.StudentNumber, StringComparer.OrdinalIgnoreCase)))
            throw new ArgumentException("学生学号不能重复，也不能与已有账号相同。");
        var dormId = Guid.NewGuid();
        var students = request.Students.Select(x => new MemberDto(Guid.NewGuid(), x.Name.Trim(),
            x.StudentNumber.Trim(), "#5465D9", _clock.GetLocalNow(), dormId,
            PhoneNumber: x.PhoneNumber?.Trim(), Remark: x.Remark?.Trim())).ToArray();
        _dorms.Add(new DormInfoDto(_building.Name, room, request.Description.Trim(),
            students, dormId, request.Floor, 4, "正常"));
        foreach (var student in students)
            _studentPasswords[student.Id] = InitialStudentPassword(student.StudentNumber);
    });

    public Task DeleteDormAsync(Guid id) => Change(() =>
    {
        var dorm = ManagedDorm(id);
        var memberIds = dorm.Members.Select(x => x.Id).ToHashSet();
        var affairIds = _affairs.Where(x => memberIds.Contains(x.PublisherId)).Select(x => x.Id).ToHashSet();
        var expenseIds = _expenses.Where(x => memberIds.Contains(x.CreatorId)).Select(x => x.Id).ToHashSet();
        var rotationIds = _rotations.Where(x => x.DormId == id || memberIds.Contains(x.CreatorId)).Select(x => x.Id).ToHashSet();
        var repairIds = _repairs.Where(x => x.DormId == id || memberIds.Contains(x.StudentId)).Select(x => x.Id).ToHashSet();
        var feedbackIds = _feedbacks.Where(x => x.DormId == id || memberIds.Contains(x.StudentId)).Select(x => x.Id).ToHashSet();
        _dorms.Remove(dorm);
        _affairs.RemoveAll(x => affairIds.Contains(x.Id));
        _expenses.RemoveAll(x => expenseIds.Contains(x.Id));
        _moments.RemoveAll(x => memberIds.Contains(x.PublisherId));
        _resources.RemoveAll(x => memberIds.Contains(x.PublisherId));
        _rotations.RemoveAll(x => rotationIds.Contains(x.Id));
        _rotationCompletions.RemoveAll(x => rotationIds.Contains(x.ScheduleId));
        _reminderDates.RemoveWhere(x => rotationIds.Contains(x.ScheduleId));
        _repairs.RemoveAll(x => repairIds.Contains(x.Id));
        _repairProgress.RemoveAll(x => repairIds.Contains(x.RepairId));
        _feedbacks.RemoveAll(x => feedbackIds.Contains(x.Id));
        _violations.RemoveAll(x => x.DormId == id);
        _announcementRecipients.RemoveAll(x => x.DormId == id);
        var announcementIds = _announcements.Where(x => !_announcementRecipients.Any(r => r.AnnouncementId == x.Id))
            .Select(x => x.Id).ToHashSet();
        _announcements.RemoveAll(x => announcementIds.Contains(x.Id));
        _notifications.RemoveAll(x => x.RecipientId is Guid recipient && memberIds.Contains(recipient) ||
            x.TargetId is Guid target && (affairIds.Contains(target) || expenseIds.Contains(target) ||
                rotationIds.Contains(target) || repairIds.Contains(target) || feedbackIds.Contains(target) ||
                announcementIds.Contains(target)));
        _readAffairs.RemoveWhere(x => memberIds.Contains(x.StudentId) || affairIds.Contains(x.ItemId));
        _readExpenses.RemoveWhere(x => memberIds.Contains(x.StudentId) || expenseIds.Contains(x.ItemId));
        _readAnnouncements.RemoveWhere(x => memberIds.Contains(x.StudentId) || announcementIds.Contains(x.ItemId));
        foreach (var key in _announcementReadTimes.Keys.Where(x => memberIds.Contains(x.StudentId) ||
            announcementIds.Contains(x.AnnouncementId)).ToArray()) _announcementReadTimes.Remove(key);
        _readNotifications.RemoveWhere(x => memberIds.Contains(x.StudentId) ||
            !_notifications.Any(n => n.Id == x.ItemId));
        foreach (var memberId in memberIds) _studentPasswords.Remove(memberId);
        foreach (var account in _accountBindings.Where(x => memberIds.Contains(x.Value)).Select(x => x.Key).ToArray())
            _accountBindings.Remove(account);
        if (memberIds.Contains(_currentStudentId))
        {
            _currentStudentId = _dorms.SelectMany(x => x.Members).FirstOrDefault()?.Id ?? Guid.Empty;
            _currentAccount = _dorms.SelectMany(x => x.Members).FirstOrDefault()?.StudentNumber ?? "";
        }
        if (_dorm.Id == id && _dorms.Count > 0) _dorm = _dorms[0];
    });

    public Task<IReadOnlyList<StudentAccountDto>> GetStudentAccountsAsync()
    {
        lock (_gate)
            return Task.FromResult<IReadOnlyList<StudentAccountDto>>(_dorms
                .Where(x => x.BuildingName == _building.Name)
                .OrderBy(x => x.RoomNumber)
                .SelectMany(d => d.Members.OrderBy(m => m.StudentNumber)
                    .Select(m => new StudentAccountDto(m.Name, m.StudentNumber, _studentPasswords[m.Id], d.RoomNumber)))
                .ToArray());
    }
    public Task<DormInfoDto> GetDormAsync(Guid id)
    {
        lock (_gate) return Task.FromResult(ManagedDorm(id));
    }
    public Task<IReadOnlyList<MemberDto>> GetMembersAsync(Guid dormId)
    {
        lock (_gate) return Task.FromResult<IReadOnlyList<MemberDto>>(ManagedDorm(dormId).Members.ToArray());
    }
    public Task<IReadOnlyList<MemberDto>> GetStudentsAsync(string? keyword = null, string? room = null)
    {
        lock (_gate)
        {
            var result = _dorms.Where(x => x.BuildingName == _building.Name &&
                (string.IsNullOrWhiteSpace(room) || x.RoomNumber.Contains(room.Trim(), StringComparison.OrdinalIgnoreCase)))
                .SelectMany(x => x.Members)
                .Where(x => string.IsNullOrWhiteSpace(keyword) || x.Name.Contains(keyword.Trim(), StringComparison.OrdinalIgnoreCase) ||
                    x.StudentNumber.Contains(keyword.Trim(), StringComparison.OrdinalIgnoreCase))
                .ToArray();
            return Task.FromResult<IReadOnlyList<MemberDto>>(result);
        }
    }

    public Task UpdateDormAsync(UpdateDormRequest request) => Change(() =>
    {
        var old = ManagedDorm(request.DormId);
        RequireText(request.Status, "宿舍状态");
        if (request.Capacity != 4) throw new ArgumentException("宿舍容量固定为4人。");
        var updated = old with { Description = request.Description.Trim(), Capacity = 4, Status = request.Status.Trim() };
        _dorms[_dorms.IndexOf(old)] = updated;
        if (_dorm.Id == old.Id) _dorm = updated;
    });

    public Task AddMemberAsync(CreateMemberRequest request) => Change(() =>
    {
        var dorm = ManagedDorm(request.DormId);
        RequireText(request.Name, "姓名");
        RequireText(request.StudentNumber, "学号");
        if (_dorms.SelectMany(x => x.Members).Any(x => x.StudentNumber == request.StudentNumber.Trim()))
            throw new ArgumentException("学号已存在。");
        if (dorm.Members.Count >= dorm.Capacity) throw new InvalidOperationException("宿舍已满。");
        var member = new MemberDto(Guid.NewGuid(), request.Name.Trim(), request.StudentNumber.Trim(),
            "#5465D9", request.MoveInAt, dorm.Id, PhoneNumber: request.PhoneNumber?.Trim(), Remark: request.Remark?.Trim());
        ReplaceMembers(dorm, [.. dorm.Members, member]);
        _studentPasswords[member.Id] = InitialStudentPassword(member.StudentNumber);
    });

    public Task UpdateMemberAsync(UpdateMemberRequest request) => Change(() =>
    {
        var dorm = DormOf(request.MemberId);
        RequireText(request.Name, "姓名");
        RequireText(request.StudentNumber, "学号");
        RequireText(request.AccommodationStatus, "住宿状态");
        if (_dorms.SelectMany(x => x.Members).Any(x => x.Id != request.MemberId && x.StudentNumber == request.StudentNumber.Trim()))
            throw new ArgumentException("学号已存在。");
        var members = dorm.Members.Select(x => x.Id == request.MemberId
            ? x with { Name = request.Name.Trim(), StudentNumber = request.StudentNumber.Trim(),
                MoveInAt = request.MoveInAt, AccommodationStatus = request.AccommodationStatus.Trim(),
                PhoneNumber = request.PhoneNumber?.Trim(), Remark = request.Remark?.Trim() } : x).ToArray();
        ReplaceMembers(dorm, members);
        if (_currentStudentId == request.MemberId) _currentAccount = request.StudentNumber.Trim();
    });

    public Task RemoveMemberAsync(Guid id) => Change(() =>
    {
        var dorm = DormOf(id);
        ReplaceMembers(dorm, dorm.Members.Where(x => x.Id != id).ToArray());
        _studentPasswords.Remove(id);
        if (_currentStudentId == id)
        {
            var next = _dorms.SelectMany(x => x.Members).FirstOrDefault();
            _currentStudentId = next?.Id ?? Guid.Empty;
            _currentAccount = next?.StudentNumber ?? "";
        }
        foreach (var account in _accountBindings.Where(x => x.Value == id).Select(x => x.Key).ToArray())
            _accountBindings.Remove(account);
    });

    private void ReplaceMembers(DormInfoDto old, IReadOnlyList<MemberDto> members)
    {
        var updated = old with { Members = members };
        _dorms[_dorms.IndexOf(old)] = updated;
        if (_dorm.Id == old.Id) _dorm = updated;
    }

    public Task<IReadOnlyList<AnnouncementDto>> GetAnnouncementsAsync()
    {
        lock (_gate) return Task.FromResult<IReadOnlyList<AnnouncementDto>>(_announcements.Where(x =>
            _announcementRecipients.Any(r => r.AnnouncementId == x.Id &&
                _dorms.Any(d => d.Id == r.DormId && d.BuildingName == _building.Name))).ToArray());
    }
    public Task<AnnouncementDto> GetAnnouncementAsync(Guid id)
    {
        lock (_gate)
        {
            var item = _announcements.FirstOrDefault(x => x.Id == id &&
                _announcementRecipients.Any(r => r.AnnouncementId == id &&
                    _dorms.Any(d => d.Id == r.DormId && d.BuildingName == _building.Name)))
                ?? throw new InvalidOperationException("公告不在管理范围内。");
            return Task.FromResult(item);
        }
    }
    public Task<IReadOnlyList<AnnouncementRecipientDto>> GetAnnouncementRecipientsAsync(Guid id)
    {
        lock (_gate)
        {
            if (!_announcements.Any(x => x.Id == id) || !_announcementRecipients.Any(x =>
                x.AnnouncementId == id && _dorms.Any(d => d.Id == x.DormId && d.BuildingName == _building.Name)))
                throw new InvalidOperationException("公告不在管理范围内。");
            return Task.FromResult<IReadOnlyList<AnnouncementRecipientDto>>(_announcementRecipients.Where(x => x.AnnouncementId == id).ToArray());
        }
    }
    public Task<IReadOnlyList<AnnouncementReadDto>> GetAnnouncementReadsAsync(Guid id)
    {
        lock (_gate)
        {
            if (!_announcements.Any(x => x.Id == id) || !_announcementRecipients.Any(x =>
                x.AnnouncementId == id && _dorms.Any(d => d.Id == x.DormId && d.BuildingName == _building.Name)))
                throw new InvalidOperationException("公告不在管理范围内。");
            return Task.FromResult<IReadOnlyList<AnnouncementReadDto>>(_announcementReadTimes.Where(x => x.Key.AnnouncementId == id)
                .Select(x => new AnnouncementReadDto(id, x.Key.StudentId, x.Value)).ToArray());
        }
    }
    public Task PublishAnnouncementAsync(PublishAnnouncementRequest request) => Change(() =>
    {
        RequireText(request.Title, "公告标题");
        RequireText(request.Body, "公告正文");
        if (request.DormIds.Count == 0 || request.DormIds.Any(id => !_dorms.Any(x => x.Id == id && x.BuildingName == _building.Name)))
            throw new ArgumentException("请至少选择一间管理范围内的宿舍。");
        var ids = request.DormIds.Distinct().ToArray();
        var announcement = new AnnouncementDto(Guid.NewGuid(), request.Title.Trim(), request.Body.Trim(),
            _building.ManagerName, _clock.GetLocalNow(), false);
        _announcements.Insert(0, announcement);
        _announcementRecipients.AddRange(ids.Select(id => new AnnouncementRecipientDto(announcement.Id, id)));
        foreach (var student in _dorms.Where(x => ids.Contains(x.Id)).SelectMany(x => x.Members))
            _notifications.Insert(0, new(Guid.NewGuid(), "宿管公告", announcement.Title, NotificationType.Announcement,
                _clock.GetLocalNow(), false, "查看公告", announcement.Id, student.Id));
    });
    public Task DeleteAnnouncementAsync(Guid id) => Change(() =>
    {
        var item = _announcements.FirstOrDefault(x => x.Id == id &&
            _announcementRecipients.Any(r => r.AnnouncementId == id &&
                _dorms.Any(d => d.Id == r.DormId && d.BuildingName == _building.Name)))
            ?? throw new InvalidOperationException("公告不在管理范围内。");
        _announcements.Remove(item);
        _announcementRecipients.RemoveAll(x => x.AnnouncementId == id);
        _readAnnouncements.RemoveWhere(x => x.ItemId == id);
        foreach (var key in _announcementReadTimes.Keys.Where(x => x.AnnouncementId == id).ToArray())
            _announcementReadTimes.Remove(key);
        _notifications.RemoveAll(x => x.Type == NotificationType.Announcement && x.TargetId == id);
    });

    public Task<IReadOnlyList<RepairOrderDto>> GetRepairsAsync()
    {
        lock (_gate) return Task.FromResult<IReadOnlyList<RepairOrderDto>>(_repairs.Where(x =>
            _dorms.Any(d => d.BuildingName == _building.Name &&
                (d.Id == x.DormId || d.Members.Any(m => m.Id == x.StudentId)))).ToArray());
    }
    public Task<RepairOrderDto> GetRepairAsync(Guid id)
    {
        lock (_gate)
        {
            var order = _repairs.FirstOrDefault(x => x.Id == id) ?? throw new InvalidOperationException("报修不存在。");
            if (!_dorms.Any(d => d.BuildingName == _building.Name &&
                (d.Id == order.DormId || d.Members.Any(m => m.Id == order.StudentId))))
                throw new InvalidOperationException("报修不在管理范围内。");
            return Task.FromResult(order);
        }
    }
    public Task<IReadOnlyList<RepairProgressDto>> GetRepairProgressAsync(Guid id)
    {
        lock (_gate)
        {
            var order = _repairs.FirstOrDefault(x => x.Id == id) ?? throw new InvalidOperationException("报修不存在。");
            if (!_dorms.Any(d => d.BuildingName == _building.Name &&
                (d.Id == order.DormId || d.Members.Any(m => m.Id == order.StudentId))))
                throw new InvalidOperationException("报修不在管理范围内。");
            return Task.FromResult<IReadOnlyList<RepairProgressDto>>(_repairProgress.Where(x => x.RepairId == id).ToArray());
        }
    }
    public Task AddRepairProgressAsync(AddRepairProgressRequest request) => Change(() =>
    {
        var index = _repairs.FindIndex(x => x.Id == request.RepairId);
        if (index < 0) throw new InvalidOperationException("报修不存在。");
        var old = _repairs[index];
        if (!_dorms.Any(d => d.BuildingName == _building.Name &&
            (d.Id == old.DormId || d.Members.Any(m => m.Id == old.StudentId))))
            throw new InvalidOperationException("报修不在管理范围内。");
        RequireText(request.Note, "处理说明");
        if (old.Status == RepairStatus.Completed || request.Status == RepairStatus.Pending ||
            old.Status == RepairStatus.Pending && request.Status != RepairStatus.InProgress ||
            old.Status == RepairStatus.InProgress && request.Status is not (RepairStatus.InProgress or RepairStatus.Completed))
            throw new InvalidOperationException("报修状态只能按待受理→处理中→已完成变化。");
        var now = _clock.GetLocalNow();
        _repairs[index] = old with { Status = request.Status, ManagerNote = request.Note.Trim(), UpdatedAt = now, IsRead = false };
        _repairProgress.Add(new(Guid.NewGuid(), old.Id, request.Status, request.Note.Trim(), now, _building.ManagerName));
        _notifications.Insert(0, new(Guid.NewGuid(), "报修进度", request.Note.Trim(), NotificationType.Repair,
            now, false, "故障报修", old.Id, old.StudentId));
    });

    public Task<IReadOnlyList<ViolationRecordDto>> GetViolationsAsync()
    {
        lock (_gate) return Task.FromResult<IReadOnlyList<ViolationRecordDto>>(_violations.Where(x =>
            _dorms.Any(d => d.Id == x.DormId && d.BuildingName == _building.Name)).ToArray());
    }
    public Task AddViolationAsync(CreateViolationRequest request) => Change(() =>
    {
        ManagedDorm(request.DormId);
        RequireText(request.Type, "违规类型");
        RequireText(request.Description, "情况说明");
        _violations.Insert(0, new(Guid.NewGuid(), request.DormId, request.Type.Trim(), request.OccurredAt,
            request.Description.Trim(), ViolationStatus.Pending));
    });
    public Task UpdateViolationAsync(UpdateViolationRequest request) => Change(() =>
    {
        var index = _violations.FindIndex(x => x.Id == request.Id);
        if (index < 0) throw new InvalidOperationException("违规记录不存在。");
        ManagedDorm(_violations[index].DormId);
        RequireText(request.Description, "情况说明");
        _violations[index] = _violations[index] with { Description = request.Description.Trim(), Status = request.Status };
    });
    public Task DeleteViolationAsync(Guid id) => Change(() =>
    {
        var item = _violations.FirstOrDefault(x => x.Id == id) ?? throw new InvalidOperationException("违规记录不存在。");
        ManagedDorm(item.DormId);
        _violations.Remove(item);
    });
    public Task<IReadOnlyList<FeedbackDto>> GetFeedbacksAsync()
    {
        lock (_gate) return Task.FromResult<IReadOnlyList<FeedbackDto>>(_feedbacks.Where(x =>
            _dorms.Any(d => d.BuildingName == _building.Name &&
                (d.Id == x.DormId || d.Members.Any(m => m.Id == x.StudentId)))).ToArray());
    }
    public Task<FeedbackDto> GetFeedbackAsync(Guid id)
    {
        lock (_gate)
        {
            var item = _feedbacks.FirstOrDefault(x => x.Id == id) ?? throw new InvalidOperationException("反馈不存在。");
            if (!_dorms.Any(d => d.BuildingName == _building.Name &&
                (d.Id == item.DormId || d.Members.Any(m => m.Id == item.StudentId))))
                throw new InvalidOperationException("反馈不在管理范围内。");
            return Task.FromResult(item);
        }
    }
    public Task ReplyFeedbackAsync(Guid id, string reply) => Change(() =>
    {
        var index = _feedbacks.FindIndex(x => x.Id == id);
        if (index < 0) throw new InvalidOperationException("反馈不存在。");
        var old = _feedbacks[index];
        if (!_dorms.Any(d => d.BuildingName == _building.Name &&
            (d.Id == old.DormId || d.Members.Any(m => m.Id == old.StudentId))))
            throw new InvalidOperationException("反馈不在管理范围内。");
        if (old.Status == FeedbackStatus.Replied) throw new InvalidOperationException("该反馈已经回复。");
        RequireText(reply, "回复内容");
        var now = _clock.GetLocalNow();
        _feedbacks[index] = old with { Status = FeedbackStatus.Replied, ManagerReply = reply.Trim(), RepliedAt = now, IsRead = false };
        _notifications.Insert(0, new(Guid.NewGuid(), "反馈回复", reply.Trim(), NotificationType.Feedback,
            now, false, "意见反馈", old.Id, old.StudentId));
    });
}
