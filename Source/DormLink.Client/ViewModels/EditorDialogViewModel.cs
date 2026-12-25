using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using DormLink.Contracts;

namespace DormLink.Client.ViewModels;

public enum EditorFieldKind { Text, Choice, MultiChoice, Date, Image, Boolean, Password }

public sealed class EditorOption(string key, string label) : ObservableObject
{
    private bool _isSelected;
    public int SelectionOrder { get; set; }
    public string Key { get; } = key;
    public string Label { get; } = label;
    public bool IsSelected { get => _isSelected; set => SetProperty(ref _isSelected, value); }
}

public sealed class EditorField(string key, string label, EditorFieldKind kind, bool required = false) : ObservableObject
{
    private string _value = "";
    private string _selectedOptionKey = "";
    private DateTime? _dateValue = DateTime.Today;
    private bool _isChecked;
    public string Key { get; } = key;
    public string Label { get; } = label;
    public EditorFieldKind Kind { get; } = kind;
    public bool Required { get; } = required;
    public ObservableCollection<EditorOption> Options { get; } = [];
    public bool IsText => Kind == EditorFieldKind.Text;
    public bool IsChoice => Kind == EditorFieldKind.Choice;
    public bool IsMultiChoice => Kind == EditorFieldKind.MultiChoice;
    public bool IsDate => Kind == EditorFieldKind.Date;
    public bool IsImage => Kind == EditorFieldKind.Image;
    public bool IsBoolean => Kind == EditorFieldKind.Boolean;
    public bool IsPassword => Kind == EditorFieldKind.Password;
    public double TextBoxHeight { get; set; } = 40;
    public string Value { get => _value; set => SetProperty(ref _value, value); }
    public string SelectedOptionKey { get => _selectedOptionKey; set => SetProperty(ref _selectedOptionKey, value); }
    public DateTime? DateValue { get => _dateValue; set => SetProperty(ref _dateValue, value); }
    public bool IsChecked { get => _isChecked; set => SetProperty(ref _isChecked, value); }
}

public sealed class EditorDialogViewModel : ObservableObject
{
    private readonly Func<EditorDialogViewModel, Task> _submit;
    private int _selectionSequence;
    private string _error = "";
    private string _preview = "";
    public ObservableCollection<EditorField> Fields { get; } = [];
    public string Title { get; }
    public string Error { get => _error; private set => SetProperty(ref _error, value); }
    public string Preview { get => _preview; private set => SetProperty(ref _preview, value); }

    public EditorDialogViewModel(string title, Action<EditorDialogViewModel> configure,
        Func<EditorDialogViewModel, Task> submit)
    {
        Title = title;
        _submit = submit;
        configure(this);
        WireFields();
    }

    public EditorDialogViewModel(StudentPageKind kind, StudentSnapshot snapshot,
        Func<EditorDialogViewModel, Task> submit, bool completion = false, RotationScheduleDto? rotation = null)
    {
        _submit = submit;
        Title = completion ? "完成公共事务" : rotation is not null ? "重新发布轮值日程" :
            kind == StudentPageKind.Rotation ? "发布轮值日程" : $"新增{kind switch
        {
            StudentPageKind.Affairs => "公共事务", StudentPageKind.Ledger => "公共支出",
            StudentPageKind.Moments => "宿舍时刻", StudentPageKind.Rotation => "轮值计划",
            StudentPageKind.Resources => "共享资源", StudentPageKind.Repairs => "故障报修", _ => "意见反馈"
        }}";
        EditorField add(string key, string label, EditorFieldKind type, bool required = false)
        {
            var field = new EditorField(key, label, type, required);
            Fields.Add(field);
            return field;
        }
        void members(EditorField field) { foreach (var x in snapshot.Dorm.Members) field.Options.Add(new(x.Id.ToString(), x.Name)); }
        if (completion)
        {
            add("hasExpense", "产生公共费用", EditorFieldKind.Boolean);
            add("amount", "费用金额（勾选费用时必填）", EditorFieldKind.Text);
            members(add("payer", "付款成员（产生费用时选择）", EditorFieldKind.Choice));
            members(add("participants", "参与分摊成员（产生费用时勾选）", EditorFieldKind.MultiChoice));
        }
        else switch (kind)
        {
            case StudentPageKind.Affairs:
                add("title", "事务标题", EditorFieldKind.Text, true);
                add("description", "事务说明", EditorFieldKind.Text, true); break;
            case StudentPageKind.Ledger:
                add("name", "支出名称", EditorFieldKind.Text, true);
                add("amount", "金额（元，最多两位小数）", EditorFieldKind.Text, true);
                members(add("payer", "付款成员", EditorFieldKind.Choice, true));
                members(add("participants", "参与分摊成员", EditorFieldKind.MultiChoice, true));
                var related = add("related", "关联事务（可选）", EditorFieldKind.Choice);
                related.Options.Add(new("", "不关联"));
                foreach (var x in snapshot.Affairs) related.Options.Add(new(x.Id.ToString(), x.Title));
                related.SelectedOptionKey = "";
                break;
            case StudentPageKind.Moments:
                add("content", "文字内容", EditorFieldKind.Text);
                add("image", "本地图片（可选）", EditorFieldKind.Image); break;
            case StudentPageKind.Rotation:
                add("task", "轮值事项", EditorFieldKind.Text, true);
                members(add("members", "参与成员（勾选顺序即轮值顺序）", EditorFieldKind.MultiChoice, true));
                add("start", "开始日期", EditorFieldKind.Date, true); break;
            case StudentPageKind.Resources:
                add("name", "资源名称", EditorFieldKind.Text, true);
                add("description", "资源说明", EditorFieldKind.Text, true);
                add("link", "链接或本地附件路径（可选）", EditorFieldKind.Text); break;
            case StudentPageKind.Repairs:
                add("location", "故障位置", EditorFieldKind.Text, true);
                add("description", "问题描述", EditorFieldKind.Text, true).TextBoxHeight = 150;
                var urgency = add("urgency", "紧急程度", EditorFieldKind.Choice, true);
                urgency.Options.Add(new("Low", "低")); urgency.Options.Add(new("Normal", "普通")); urgency.Options.Add(new("High", "高"));
                urgency.SelectedOptionKey = "Normal";
                add("image", "本地图片（可选）", EditorFieldKind.Image); break;
            case StudentPageKind.Feedback:
                add("title", "反馈标题", EditorFieldKind.Text, true);
                var type = add("type", "反馈类型", EditorFieldKind.Choice, true);
                type.Options.Add(new("建议", "建议")); type.Options.Add(new("设施", "设施")); type.Options.Add(new("其他", "其他"));
                add("content", "详细内容", EditorFieldKind.Text, true).TextBoxHeight = 150;
                add("image", "图片（可选，PNG/JPEG，最大 2 MB）", EditorFieldKind.Image); break;
        }
        if (rotation is not null)
        {
            Fields.First(x => x.Key == "task").Value = rotation.TaskName;
            Fields.First(x => x.Key == "start").DateValue = rotation.StartDate.Date;
            var options = Fields.First(x => x.Key == "members").Options;
            foreach (var memberId in rotation.MemberIds)
            {
                var option = options.First(x => x.Key == memberId.ToString());
                option.IsSelected = true;
                option.SelectionOrder = ++_selectionSequence;
            }
        }
        WireFields();
    }

    private void WireFields()
    {
        foreach (var field in Fields)
        {
            field.PropertyChanged += (_, _) => RecomputePreview();
            foreach (var option in field.Options) option.PropertyChanged += (_, args) =>
            {
                if (args.PropertyName == nameof(EditorOption.IsSelected))
                    option.SelectionOrder = option.IsSelected ? ++_selectionSequence : 0;
                RecomputePreview();
            };
        }
        RecomputePreview();
    }

    public string Text(string key)
    {
        var field = Fields.First(x => x.Key == key);
        return field.Kind == EditorFieldKind.Choice ? field.SelectedOptionKey :
            field.Kind == EditorFieldKind.Password ? field.Value : field.Value.Trim();
    }
    public IReadOnlyList<Guid> SelectedIds(string key) => Fields.First(x => x.Key == key).Options
        .Where(x => x.IsSelected).OrderBy(x => x.SelectionOrder).Select(x => Guid.Parse(x.Key)).ToArray();
    public DateTimeOffset Date(string key) => new(Fields.First(x => x.Key == key).DateValue ??
        throw new ArgumentException("请选择开始日期。"));
    public bool Checked(string key) => Fields.First(x => x.Key == key).IsChecked;

    public async Task<bool> SubmitAsync()
    {
        Error = "";
        foreach (var field in Fields.Where(x => x.Required))
        {
            var missing = field.Kind switch
            {
                EditorFieldKind.Text or EditorFieldKind.Password => string.IsNullOrWhiteSpace(field.Value),
                EditorFieldKind.Choice => string.IsNullOrWhiteSpace(field.SelectedOptionKey),
                EditorFieldKind.MultiChoice => !field.Options.Any(x => x.IsSelected),
                EditorFieldKind.Date => field.DateValue is null,
                _ => false
            };
            if (missing) { Error = $"请填写或选择：{field.Label}"; return false; }
        }
        try { await _submit(this); return true; }
        catch (Exception ex) { Error = ex.Message; return false; }
    }

    private void RecomputePreview()
    {
        if (!Fields.Any(x => x.Key == "participants")) return;
        if (!decimal.TryParse(Text("amount"), out var amount)) { Preview = "填写金额并勾选成员后显示分摊预览。"; return; }
        var field = Fields.First(x => x.Key == "participants");
        var options = field.Options.Where(x => x.IsSelected).OrderBy(x => x.SelectionOrder).ToArray();
        try
        {
            var shares = ExpenseSplitter.Split(amount, options.Select(x => Guid.Parse(x.Key)).ToArray());
            Preview = "分摊预览：" + string.Join("；", shares.Select((share, index) => $"{options[index].Label} ¥{share.Amount:F2}"));
        }
        catch (Exception ex) { Preview = ex.Message; }
    }
}
