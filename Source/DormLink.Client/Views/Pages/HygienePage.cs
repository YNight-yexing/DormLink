using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using DormLink.Client.Services;
using DormLink.Contracts;
using Microsoft.Win32;
using static DormLink.Client.Views.Pages.HygieneAppearance;

namespace DormLink.Client.Views.Pages;

public sealed class HygienePage : UserControl
{
    private readonly ApiTransport _api;
    private readonly bool _admin;
    private readonly Action _refreshBadges;
    private readonly StackPanel _items = new();
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap };
    private readonly Button _refresh = HygieneAppearance.Button("刷新");
    private readonly Button _publish = HygieneAppearance.Button("发布整改", primary: true);
    private string Route => _admin ? "api/admin/hygiene" : "api/student/hygiene";

    public HygienePage(ApiTransport api, bool admin, bool online, Action refreshBadges)
    {
        _api = api;
        _admin = admin;
        _refreshBadges = refreshBadges;
        Background = WorkspaceBackground;
        Foreground = Ink;
        FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI");
        FontSize = 14;
        _publish.Margin = new Thickness(8, 0, 0, 0);
        _status.Foreground = Muted;
        var body = new StackPanel { Margin = new Thickness(28, 24, 28, 24), MaxWidth = 1120 };
        var header = new DockPanel { Margin = new Thickness(0, 0, 0, 20) };
        var controls = new StackPanel { Orientation = Orientation.Horizontal };
        controls.Children.Add(_refresh);
        if (admin) controls.Children.Add(_publish);
        DockPanel.SetDock(controls, Dock.Right);
        header.Children.Add(controls);
        header.Children.Add(new TextBlock { Text = "卫生整改", FontSize = 30, FontWeight = FontWeights.Bold });
        body.Children.Add(header);
        body.Children.Add(_status);
        body.Children.Add(_items);
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        if (!online)
        {
            _status.Text = "请使用 API 模式查看卫生整改。";
            _refresh.IsEnabled = _publish.IsEnabled = false;
            return;
        }
        Loaded += async (_, _) => await LoadAsync();
        _refresh.Click += async (_, _) => await LoadAsync();
        _publish.Click += async (_, _) =>
        {
            _publish.IsEnabled = false;
            try
            {
                var dorms = await _api.GetAsync<DormInfoDto[]>("api/admin/dorms");
                if (!IsLoaded) return;
                if (dorms.Length == 0) { _status.Text = "暂无可选宿舍。"; return; }
                if (Editor(dorms).ShowDialog() == true) await LoadAsync();
            }
            catch (Exception e) { _status.Text = e.Message; }
            finally { _publish.IsEnabled = true; }
        };
    }

    private async Task LoadAsync()
    {
        if (!_refresh.IsEnabled) return;
        _refresh.IsEnabled = false;
        _status.Text = "正在加载…";
        try
        {
            var records = await _api.GetAsync<HygieneItem[]>(Route);
            if (!IsLoaded) return;
            _items.Children.Clear();
            _status.Text = records.Length == 0 ? "空空如也" : "";
            foreach (var record in records)
            {
                var card = new StackPanel { Margin = new Thickness(20, 16, 20, 16) };
                card.Children.Add(new TextBlock { Text = record.Title, FontSize = 20, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
                card.Children.Add(new TextBlock { Text = $"宿舍 {record.Room}   /   {record.At.ToLocalTime():yyyy-MM-dd HH:mm}",
                    Foreground = Muted, FontFamily = new FontFamily("Consolas, Microsoft YaHei UI"), Margin = new Thickness(0, 5, 0, 10) });
                card.Children.Add(new TextBlock { Text = record.Due is { } due ? $"整改截止  {due:yyyy-MM-dd}" : "整改截止  未设置", Foreground = Muted });
                var actions = new WrapPanel { Margin = new Thickness(0, 12, 0, 0) };
                actions.Children.Add(Badge(record.CompletedAt.HasValue ? "已完成" : "未完成", record.CompletedAt.HasValue));
                if (_admin && record.Overdue)
                    actions.Children.Add(Badge("超时未整改", false));
                var detailPanel = new StackPanel { Visibility = Visibility.Collapsed, Margin = new Thickness(0, 14, 0, 0) };
                var view = HygieneAppearance.Button("详情");
                view.Margin = new Thickness(0, 0, 8, 0);
                view.Click += (_, _) =>
                {
                    if (detailPanel.IsVisible) { detailPanel.Visibility = Visibility.Collapsed; view.Content = "详情"; }
                    else { Reveal(detailPanel); view.Content = "收起"; }
                };
                actions.Children.Add(view);
                if (_admin || !record.CompletedAt.HasValue)
                {
                    var action = HygieneAppearance.Button(_admin ? "删除" : "已完成", primary: !_admin, danger: _admin);
                    action.Click += async (_, _) =>
                    {
                        action.IsEnabled = false;
                        try
                        {
                            if (_admin)
                            {
                                if (MessageBox.Show(Window.GetWindow(this), $"确定删除「{record.Title}」吗？", "删除整改事项",
                                    MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                                await _api.DeleteAsync($"{Route}/{record.Id}");
                            }
                            else if (Editor([], record).ShowDialog() != true) return;
                            await LoadAsync();
                        }
                        catch (Exception e) { _status.Text = e.Message; }
                        finally { action.IsEnabled = true; }
                    };
                    actions.Children.Add(action);
                }
                card.Children.Add(actions);
                card.Children.Add(detailPanel);
                detailPanel.Children.Add(new TextBlock { Text = record.Content, TextWrapping = TextWrapping.Wrap });
                var images = new WrapPanel();
                AddPictures(record.Images, images);
                detailPanel.Children.Add(images);
                if (record.CompletedAt is { } completed)
                {
                    detailPanel.Children.Add(new TextBlock { Text = $"完成时间：{completed.ToLocalTime():yyyy-MM-dd HH:mm}\n备注：{record.Note ?? "无"}\n整改后图片",
                        TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 0) });
                    var after = new WrapPanel();
                    AddPictures(record.AfterImages, after);
                    detailPanel.Children.Add(after);
                }
                _items.Children.Add(new Border { Background = Surface, BorderBrush = record.Overdue && _admin ? Red : Line,
                    BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 0, 12), CornerRadius = new CornerRadius(12), Child = card });

                void AddPictures(IEnumerable<string> pictures, WrapPanel target)
                {
                  foreach (var data in pictures)
                  {
                    try
                    {
                        using var stream = new MemoryStream(Convert.FromBase64String(data[(data.IndexOf(',') + 1)..]));
                        var bitmap = new BitmapImage();
                        bitmap.BeginInit();
                        bitmap.CacheOption = BitmapCacheOption.OnLoad;
                        bitmap.StreamSource = stream;
                        bitmap.EndInit();
                        var thumb = HygieneAppearance.Button(new Image { Source = bitmap, Width = 140, Height = 96, Stretch = Stretch.Uniform });
                        thumb.ToolTip = "查看大图";
                        thumb.Margin = new Thickness(0, 8, 8, 0);
                        thumb.Click += (_, _) => new Window { Owner = Window.GetWindow(this), Title = "整改图片",
                            Width = 760, Height = 580, Background = WorkspaceBackground, WindowStartupLocation = WindowStartupLocation.CenterOwner,
                            Content = new Image { Source = bitmap, Stretch = Stretch.Uniform } }.ShowDialog();
                        target.Children.Add(thumb);
                    }
                    catch (Exception e) when (e is FormatException or NotSupportedException or IOException or ArgumentException)
                    {
                        target.Children.Add(new TextBlock { Text = "图片无法显示" });
                    }
                  }
                }
            }
            if (!_admin)
            {
                try
                {
                    if (records.Length > 0)
                        await _api.PostAsync(Route + "/read", records.Select(x => x.Id).ToArray());
                }
                finally { _refreshBadges(); }
            }
        }
        catch (Exception e) { _status.Text = $"卫生整改加载失败：{e.Message}"; }
        finally { _refresh.IsEnabled = true; }
    }

    private Window Editor(DormInfoDto[] dorms, HygieneItem? completing = null)
    {
        var panel = new StackPanel { Margin = new Thickness(24) };
        var dialog = new Window { Title = completing is null ? "发布卫生整改" : "提交整改结果", Owner = Window.GetWindow(this), Width = 520,
            SizeToContent = SizeToContent.Height, MaxHeight = SystemParameters.WorkArea.Height, ResizeMode = ResizeMode.NoResize,
            Background = WorkspaceBackground, Foreground = Ink, FontFamily = FontFamily, FontSize = 14,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto } };
        panel.Children.Add(new TextBlock { Text = dialog.Title, FontSize = 24, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 12) });
        var room = new ComboBox { ItemsSource = dorms, DisplayMemberPath = nameof(DormInfoDto.RoomNumber) };
        var title = new TextBox { MaxLength = 100 };
        var content = new TextBox { Height = 140, MaxLength = 3000, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var due = new DatePicker { SelectedDate = DateTime.Today.AddDays(1), DisplayDateStart = DateTime.Today };
        if (completing is null)
        {
            AddField("目标宿舍", room);
            AddField("整改事项", title);
            AddField("整改内容", content);
            AddField("整改截止日期（含当天）", due);
        }
        else
        {
            panel.Children.Add(new TextBlock { Text = completing.Title, TextWrapping = TextWrapping.Wrap });
            content.MaxLength = 1000;
            AddField("备注（可选）", content);
        }
        var paths = Array.Empty<string>();
        var choose = HygieneAppearance.Button(completing is null ? "选择图片（可选，最多5张）" : "上传整改后图片（必选，最多5张）");
        var selected = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Muted, Margin = new Thickness(0, 6, 0, 0) };
        var clear = HygieneAppearance.Button("清除");
        clear.Margin = new Thickness(8, 0, 0, 0);
        clear.IsEnabled = false;
        clear.Click += (_, _) => { paths = []; selected.Text = ""; clear.IsEnabled = false; };
        var error = new TextBlock { Foreground = Red, TextWrapping = TextWrapping.Wrap };
        choose.Click += (_, _) =>
        {
            var picker = new OpenFileDialog { Multiselect = true, Filter = "图片 (*.png;*.jpg;*.jpeg)|*.png;*.jpg;*.jpeg" };
            if (picker.ShowDialog(dialog) != true) return;
            if (picker.FileNames.Length > 5) { error.Text = "最多选择5张图片。"; return; }
            paths = picker.FileNames;
            clear.IsEnabled = true;
            selected.Text = string.Join("、", paths.Select(Path.GetFileName));
            error.Text = "";
        };
        var pickerActions = new WrapPanel { Margin = new Thickness(0, 14, 0, 0) };
        pickerActions.Children.Add(choose);
        pickerActions.Children.Add(clear);
        panel.Children.Add(pickerActions);
        panel.Children.Add(selected);
        panel.Children.Add(error);
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
        var cancel = HygieneAppearance.Button("取消");
        cancel.IsCancel = true;
        var submit = HygieneAppearance.Button(completing is null ? "发布" : "提交完成", primary: true);
        submit.Margin = new Thickness(8, 0, 0, 0);
        footer.Children.Add(cancel);
        footer.Children.Add(submit);
        panel.Children.Add(footer);
        var sending = false;
        dialog.Closing += (_, args) => args.Cancel = sending;
        submit.Click += async (_, _) =>
        {
            var dorm = room.SelectedItem as DormInfoDto;
            if (completing is null && (dorm is null || due.SelectedDate is null || string.IsNullOrWhiteSpace(title.Text) || string.IsNullOrWhiteSpace(content.Text)))
            { error.Text = "请选择宿舍和截止日期，并填写整改事项与内容。"; return; }
            if (completing is not null && paths.Length == 0)
            { error.Text = "请上传至少一张整改后图片。"; return; }
            sending = true;
            panel.IsEnabled = false;
            error.Text = "";
            try
            {
                var images = new List<string>();
                foreach (var path in paths)
                {
                    var file = new FileInfo(path);
                    var data = await File.ReadAllBytesAsync(path);
                    var mime = file.Extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ? "png" : "jpeg";
                    images.Add($"data:image/{mime};base64,{Convert.ToBase64String(data)}");
                }
                if (completing is null)
                    await _api.PostAsync(Route, new PublishHygiene(dorm!.Id, title.Text, content.Text, images.ToArray(),
                        DateOnly.FromDateTime(due.SelectedDate!.Value)));
                else
                    await _api.PostAsync($"{Route}/{completing.Id}/complete", new CompleteHygiene(content.Text, images.ToArray()));
                sending = false;
                dialog.DialogResult = true;
            }
            catch (Exception e) { error.Text = e.Message; }
            finally { sending = false; panel.IsEnabled = true; }
        };
        return dialog;

        void AddField(string label, Control control)
        {
            panel.Children.Add(new TextBlock { Text = label, Foreground = Muted, Margin = new Thickness(0, 10, 0, 5) });
            control.MinHeight = 34;
            control.Padding = new Thickness(8, 5, 8, 5);
            if (control is TextBox box)
            {
                box.Background = Surface;
                box.Foreground = Ink;
                box.CaretBrush = Accent;
                box.BorderBrush = Line;
            }
            panel.Children.Add(control);
        }
    }
}
