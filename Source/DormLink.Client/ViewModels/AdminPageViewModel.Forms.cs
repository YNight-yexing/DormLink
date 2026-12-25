using DormLink.Contracts;

namespace DormLink.Client.ViewModels;

public sealed partial class AdminPageViewModel
{
    private static EditorField Field(EditorDialogViewModel editor, string key, string label,
        EditorFieldKind kind, bool required = false, string value = "")
    {
        var field = new EditorField(key, label, kind, required) { Value = value };
        editor.Fields.Add(field);
        return field;
    }

    private static void Options(EditorField field, IEnumerable<(string Key, string Label)> options)
    {
        foreach (var (key, label) in options) field.Options.Add(new EditorOption(key, label));
    }

    public EditorDialogViewModel? CreateEditor()
    {
        var s = _snapshot ?? throw new InvalidOperationException("请等待页面加载。");
        if (IsDormDetail)
        {
            var dormId = _selectedDormId!.Value;
            return new("添加宿舍成员", e =>
            {
                Field(e, "name", "姓名", EditorFieldKind.Text, true);
                Field(e, "number", "学号", EditorFieldKind.Text, true);
                Field(e, "phone", "手机号（可选，11位）", EditorFieldKind.Text);
                Field(e, "remark", "备注（可选）", EditorFieldKind.Text);
                Field(e, "movein", "入住日期", EditorFieldKind.Date, true);
            }, async e =>
            {
                await _service.AddMemberAsync(new(dormId, e.Text("name"), e.Text("number"), e.Date("movein"),
                    e.Text("phone"), e.Text("remark")));
                Feedback = "已添加成员。";
                await LoadAsync();
            });
        }
        if (Kind == AdminPageKind.Dorms)
            return new("添加宿舍（最多4名学生）", e =>
            {
                Field(e, "room", "宿舍号", EditorFieldKind.Text, true);
                Field(e, "floor", "楼层", EditorFieldKind.Text, true);
                Field(e, "description", "宿舍简介", EditorFieldKind.Text);
                for (var i = 1; i <= 4; i++)
                {
                    Field(e, $"name{i}", $"第{i}名学生姓名（可留空）", EditorFieldKind.Text);
                    Field(e, $"number{i}", $"第{i}名学生学号（可留空）", EditorFieldKind.Text);
                    Field(e, $"phone{i}", $"第{i}名学生手机号（可留空）", EditorFieldKind.Text);
                    Field(e, $"remark{i}", $"第{i}名学生备注（可留空）", EditorFieldKind.Text);
                }
            }, async e =>
            {
                if (!int.TryParse(e.Text("floor"), out var floor))
                    throw new ArgumentException("楼层请输入整数。");
                var students = new List<CreateDormStudentRequest>();
                for (var i = 1; i <= 4; i++)
                {
                    var name = e.Text($"name{i}");
                    var number = e.Text($"number{i}");
                    if (name.Length == 0 && number.Length == 0) continue;
                    if (name.Length == 0 || number.Length == 0)
                        throw new ArgumentException($"第{i}名学生的姓名和学号必须同时填写。");
                    students.Add(new(name, number, e.Text($"phone{i}"), e.Text($"remark{i}")));
                }
                await _service.CreateDormAsync(new(e.Text("room"), floor, e.Text("description"), students));
                Feedback = $"宿舍与{students.Count}名学生账号已创建；空位可在宿舍详情继续添加成员。";
                await LoadAsync();
            });
        if (Kind == AdminPageKind.Announcements)
            return new("发布公告", e =>
            {
                Field(e, "title", "公告标题", EditorFieldKind.Text, true);
                Field(e, "body", "公告正文", EditorFieldKind.Text, true);
                Field(e, "all", "发布给全部宿舍", EditorFieldKind.Boolean).IsChecked = true;
                Options(Field(e, "dorms", "指定宿舍（取消“全部宿舍”后勾选）", EditorFieldKind.MultiChoice),
                    s.Dorms.Select(d => (d.Id.ToString(), $"{d.RoomNumber}宿舍")));
            }, async e =>
            {
                var targets = e.Checked("all") ? s.Dorms.Select(x => x.Id).ToArray() : e.SelectedIds("dorms");
                await _service.PublishAnnouncementAsync(new(e.Text("title"), e.Text("body"), targets));
                Feedback = "公告已发布。";
                await LoadAsync();
            });
        if (Kind == AdminPageKind.Violations)
            return new("新增违规记录", e =>
            {
                Options(Field(e, "dorm", "宿舍", EditorFieldKind.Choice, true),
                    s.Dorms.Select(d => (d.Id.ToString(), $"{d.RoomNumber}宿舍")));
                Field(e, "type", "违规类型", EditorFieldKind.Text, true);
                Field(e, "occurred", "发生日期", EditorFieldKind.Date, true);
                Field(e, "description", "情况说明", EditorFieldKind.Text, true);
            }, async e =>
            {
                await _service.AddViolationAsync(new(Guid.Parse(e.Text("dorm")), e.Text("type"),
                    e.Date("occurred"), e.Text("description")));
                Feedback = "已新增违规记录。";
                await LoadAsync();
            });
        return null;
    }

    public EditorDialogViewModel? CreateActionEditor(AdminRow row)
    {
        var s = _snapshot ?? throw new InvalidOperationException("请等待页面加载。");
        if (IsDormDetail)
        {
            var member = s.Dorms.SelectMany(x => x.Members).First(x => x.Id == row.Id);
            return new("修改成员", e =>
            {
                Field(e, "name", "姓名", EditorFieldKind.Text, true, member.Name);
                Field(e, "number", "学号", EditorFieldKind.Text, true, member.StudentNumber);
                Field(e, "phone", "手机号", EditorFieldKind.Text, false, member.PhoneNumber ?? "");
                Field(e, "remark", "备注", EditorFieldKind.Text, false, member.Remark ?? "");
                Field(e, "movein", "入住日期", EditorFieldKind.Date, true).DateValue = member.MoveInAt.Date;
                var status = Field(e, "status", "住宿状态", EditorFieldKind.Choice, true);
                Options(status, new[] { ("在住", "在住"), ("暂离", "暂离") });
                status.SelectedOptionKey = member.AccommodationStatus;
            }, async e =>
            {
                await _service.UpdateMemberAsync(new(row.Id, e.Text("name"), e.Text("number"),
                    e.Date("movein"), e.Text("status"), e.Text("phone"), e.Text("remark")));
                Feedback = "成员信息已更新。";
                await LoadAsync();
            });
        }
        if (Kind == AdminPageKind.Repairs)
        {
            var repair = s.Repairs.First(x => x.Id == row.Id);
            if (repair.Status == RepairStatus.Completed) return null;
            return new(repair.Status == RepairStatus.Pending ? "受理报修" : "更新报修进度", e =>
            {
                var status = Field(e, "status", "更新状态", EditorFieldKind.Choice, true);
                Options(status, repair.Status == RepairStatus.Pending
                    ? new[] { ("InProgress", "处理中") }
                    : new[] { ("InProgress", "处理中"), ("Completed", "已完成") });
                status.SelectedOptionKey = "InProgress";
                Field(e, "note", "处理说明", EditorFieldKind.Text, true);
            }, async e =>
            {
                await _service.AddRepairProgressAsync(new(row.Id, Enum.Parse<RepairStatus>(e.Text("status")), e.Text("note")));
                Feedback = "报修进度已更新。";
                await LoadAsync();
            });
        }
        if (Kind == AdminPageKind.Violations)
        {
            var violation = s.Violations.First(x => x.Id == row.Id);
            return new("修改违规记录", e =>
            {
                Field(e, "description", "情况说明", EditorFieldKind.Text, true, violation.Description);
                var status = Field(e, "status", "处理状态", EditorFieldKind.Choice, true);
                Options(status, new[] { ("Pending", "待处理"), ("Resolved", "已处理") });
                status.SelectedOptionKey = violation.Status.ToString();
            }, async e =>
            {
                await _service.UpdateViolationAsync(new(row.Id, e.Text("description"),
                    Enum.Parse<ViolationStatus>(e.Text("status"))));
                Feedback = "违规记录已更新。";
                await LoadAsync();
            });
        }
        if (Kind == AdminPageKind.Feedback)
        {
            if (s.Feedbacks.First(x => x.Id == row.Id).Status == FeedbackStatus.Replied) return null;
            return new("回复学生反馈", e => Field(e, "reply", "回复内容", EditorFieldKind.Text, true),
                async e =>
                {
                    await _service.ReplyFeedbackAsync(row.Id, e.Text("reply"));
                    Feedback = "反馈已回复。";
                    await LoadAsync();
                });
        }
        return null;
    }

    public EditorDialogViewModel CreateDormEditor()
    {
        var dorm = _snapshot?.Dorms.FirstOrDefault(x => x.Id == _selectedDormId)
            ?? throw new InvalidOperationException("请先打开宿舍详情。");
        return new("修改宿舍信息", e =>
        {
            Field(e, "description", "宿舍简介", EditorFieldKind.Text, false, dorm.Description);
            var status = Field(e, "status", "宿舍状态", EditorFieldKind.Choice, true);
            Options(status, new[] { ("正常", "正常"), ("维护中", "维护中") });
            status.SelectedOptionKey = dorm.Status;
        }, async e =>
        {
            await _service.UpdateDormAsync(new(dorm.Id, e.Text("description"), 4, e.Text("status")));
            Feedback = "宿舍信息已更新。";
            await LoadAsync();
        });
    }
}
