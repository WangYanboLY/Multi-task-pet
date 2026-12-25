using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;

namespace AgentPet;

/// <summary>Everything the pet and its windows show.</summary>
sealed class Store
{
    public readonly TaskStore Tasks = new();
    public readonly Handled Handled = new();
    public readonly ReadAnswers Read = new();
    public readonly Thoughts Thoughts = new();
    public readonly Library Library = new();
    public readonly Look Look = new();
    public readonly AnswerReaction Reaction;
    public event Action<string>? PlayAnswer;
    public event Action? StopAnswer;

    public Store(Func<TimeSpan>? clock = null)
    {
        Reaction = new AnswerReaction(clock);
        var previous = Look.Theme.Id;
        Look.Changed += () =>
        {
            if (previous == Look.Theme.Id) return;
            Reaction.Cancel();
            if (previous == "otto") StopAnswer?.Invoke();
            previous = Look.Theme.Id;
        };
    }

    public bool Unread(AgentTask task) => !Handled.Contains(task.Id) && !Read.Contains(task);

    // One cue per incoming batch. Previewing a theme never enters this path.
    public void ObserveAnswers(IEnumerable<AgentTask> waiting, DateTimeOffset launched, bool ready)
    {
        var arrived = Reaction.Observe(waiting, launched, ready, Look.Pet is StatusPet, Unread);
        if (arrived && Look.Pet is StatusPet { IsOtto: true, AnswerSound: { } path }) PlayAnswer?.Invoke(path);
    }

    public void UpdateReaction()
    {
        if (Look.Pet is not StatusPet || Overview.Count(Lane.Answers) == 0) Reaction.Cancel();
    }

    public Overview Overview => new(Tasks.Tasks, Handled, Read);

    /// <summary>Ticking or opening an answer marks it read; ticking anything else files it under 已处理.</summary>
    public void Finish(IReadOnlyList<AgentTask> tasks)
    {
        if (tasks.All(task => task.Lane == Lanes.Key(Lane.Answers))) Read.Add(tasks);
        else foreach (var task in tasks) Handled.Add(task);
    }
}

/// <summary>The panel that opens beside the pet.</summary>
sealed class Dashboard : UserControl
{
    public static readonly Size PanelSize = new(418, 566);

    readonly Store store;
    /// <summary>
    /// The parts that change with the data. The two text fields live outside them, because
    /// taking a field off the screen would interrupt whoever is typing in it.
    /// </summary>
    readonly Border title = new(), lanes = new(), tabs = new(), page = new(), found = new(), message = new();
    TextBox search = new(), note = new();
    readonly ScrollViewer scroller = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Focusable = false };
    readonly Dictionary<string, bool> open = [];
    readonly Confetti confetti = new();
    UIElement everyConversation = new Border();
    /// <summary>Null shows every conversation instead of one lane.</summary>
    Lane? lane = Lane.Running;
    Category category = Category.Claude;
    string feedback = "", shown = "";
    Kit kit = null!;

    public Dashboard(Store store)
    {
        this.store = store;
        (Width, Height) = (PanelSize.Width, PanelSize.Height);
        UseLayoutRounding = true;
        SnapsToDevicePixels = true;
        Dress();
    }

    public Action? Closed { get; init; }
    public Action? LookWanted { get; init; }
    public Action? QuitWanted { get; init; }
    /// <summary>Something here changed what the pet should show.</summary>
    public Action? Changed { get; init; }
    /// <summary>Reads everything again now, the way the app does every few seconds.</summary>
    public Action? ReloadWanted { get; init; }
    public Func<string, bool> Launch { get; init; } = _ => false;

    Palette Colors => kit.Colors;

    /// <summary>The panel is about to appear again, so what it last reported is over.</summary>
    public void Reopen()
    {
        feedback = "";
        Fill();
    }

    /// <summary>Opens a lane on the source that has something to show.</summary>
    public void Show(Lane wanted)
    {
        var overview = store.Overview;
        if (lane != wanted) scroller.ScrollToTop();
        lane = wanted;
        if (overview.Count(wanted, category) == 0)
            category = Sources.All.Cast<Category?>().FirstOrDefault(other => overview.Count(wanted, other!.Value) > 0) ?? category;
        Fill();
    }

    public void ShowAll()
    {
        lane = null;
        scroller.ScrollToTop();
        Fill();
    }

    /// <summary>Redraws only when the data looks different, so nothing moves under the pointer.</summary>
    public void Refresh()
    {
        if (Mouse.LeftButton == MouseButtonState.Pressed && IsMouseOver) return;
        if (Signature() != shown) Fill();
    }

    string Signature() => string.Join("\n",
        [.. store.Tasks.Tasks.Select(task => $"{task.Id}|{task.Lane}|{task.DisplayTitle}|{task.Reason}|{task.Project}|{task.UpdatedAt}|{task.Progress}|{task.Status}"),
         store.Tasks.Message, store.Tasks.IsStale.ToString(), store.Library.Version.ToString()]);

    /// <summary>Puts the whole panel in the current theme.</summary>
    public void Dress()
    {
        kit = new Kit(store.Look.PanelTheme);
        foreach (var part in new FrameworkElement[] { title, lanes, tabs, page, found, message, confetti }) (part.Parent as Panel)?.Children.Remove(part);
        search = new TextBox { Text = search.Text };
        search.TextChanged += (_, _) => Fill();
        note = new TextBox { Text = note.Text };
        note.PreviewKeyDown += (_, e) =>
        {
            // Return saves; Shift+Return starts a new line. While an input method is composing, the key belongs to it.
            if (e.Key != Key.Return || Keyboard.Modifiers.HasFlag(ModifierKeys.Shift)) return;
            e.Handled = true;
            SaveNote();
        };
        everyConversation = EveryConversation();
        page.Background = Paint.Brush(Colors.Paper);

        var layout = new Grid();
        foreach (var height in new[] { new GridLength(46), new GridLength(48), new GridLength(52), new GridLength(1, GridUnitType.Star), GridLength.Auto })
            layout.RowDefinitions.Add(new RowDefinition { Height = height });
        void Put(UIElement part, int row, int layer = 0)
        {
            Grid.SetRow(part, row);
            Panel.SetZIndex(part, layer);
            layout.Children.Add(part);
        }
        Put(title, 0);
        Put(lanes, 1);
        Put(tabs, 2, 2);
        Put(page, 3);
        Put(Edge(kit.Rule(), VerticalAlignment.Top), 3, 1);
        Put(Edge(kit.Rule(), VerticalAlignment.Bottom), 3, 1);
        Put(Composer(), 4);
        title.Child = TitleBar();
        Content = new Grid { Children = { new WindowFrame(kit.Theme, layout), confetti } };
        Fill();
    }

    /// <summary>Fills the panel with the latest data.</summary>
    void Fill()
    {
        shown = Signature();
        var overview = store.Overview;
        lanes.Child = LaneBar(overview);
        tabs.Child = SourceTabs(overview);
        if (lane is { } one) page.Child = LaneList(one, overview);
        else
        {
            found.Child = Found();
            page.Child = everyConversation;
        }
        message.Child = feedback.Length > 0 ? kit.Text(feedback, Colors.Ink) : null;
        message.Margin = new Thickness(0, feedback.Length > 0 ? 6 : 0, 0, 0);
    }

    static FrameworkElement Edge(FrameworkElement rule, VerticalAlignment side)
    {
        rule.VerticalAlignment = side;
        return rule;
    }

    // The top of the panel.

    FrameworkElement TitleBar()
    {
        var picker = kit.Plain(new Border(), "换皮肤和主题", () => LookWanted?.Invoke());
        var buttons = Kit.Row(8,
            kit.IconButton(Icon.Refresh, "立即刷新", 26, () => { ReloadWanted?.Invoke(); Fill(); }),
            kit.IconButton(Icon.Close, "关闭面板", 26, () => Closed?.Invoke()),
            kit.IconButton(Icon.Power, "退出 Agent Pet", 26, () => QuitWanted?.Invoke()));
        var row = Kit.Columns((picker, true), (buttons, false));
        row.Margin = new Thickness(12, kit.TitleInset, 14, 0);
        return new Grid { Children = { new TitleStripes(kit.Theme), row, Edge(kit.Rule(), VerticalAlignment.Bottom) } };
    }

    /// <summary>The same circles as above the pet, in the same order.</summary>
    FrameworkElement LaneBar(Overview overview)
    {
        var cells = new List<(UIElement, bool)>();
        foreach (var option in Lanes.All)
        {
            var selected = lane == option;
            var label = Kit.Row(6, kit.Badge(option, overview.Count(option), 24), kit.Text(Lanes.Title(option), selected ? Colors.LaneInk : Colors.Ink, true));
            label.Margin = new Thickness(7, 0, 7, 0);
            var button = kit.Button(label, $"{Lanes.Title(option)} {overview.Count(option)}", () => Show(option), selected ? kit.Theme.Of(option) : null, selected);
            button.Height = 36;
            cells.Add((button, false));
            cells.Add((new Border { MinWidth = 4 }, true));
        }
        var all = kit.Text("全部", lane == null ? Colors.Card : Colors.Ink, true);
        all.Margin = new Thickness(9, 0, 9, 0);
        var everything = kit.Button(all, "全部", ShowAll, lane == null ? Colors.Ink : null, lane == null);
        everything.Height = 36;
        cells.Add((everything, false));
        var row = Kit.Columns([.. cells]);
        row.Margin = new Thickness(12, 12, 14, 0);
        return row;
    }

    /// <summary>The two sources split the selected circle's number between them.</summary>
    FrameworkElement SourceTabs(Overview overview)
    {
        var cells = Sources.All.Select(option =>
        {
            var count = lane is { } one ? overview.Count(one, option) : store.Library.Find(option, search.Text).Count;
            var label = Kit.Row(8, kit.Text(Sources.Title(option), Colors.Ink, true), kit.Chip(count, lane));
            label.HorizontalAlignment = HorizontalAlignment.Center;
            var tab = kit.Tab(label, $"{Sources.Title(option)} {count}", category == option, category == option ? 40 : 32,
                              () => { category = option; scroller.ScrollToTop(); Fill(); });
            return ((UIElement)tab, true);
        }).ToList();
        ((FrameworkElement)cells[1].Item1).Margin = Shifted(((FrameworkElement)cells[1].Item1).Margin, 6);
        var row = Kit.Columns([.. cells]);
        row.Margin = new Thickness(12, 0, 12, 0);
        return row;
    }

    static Thickness Shifted(Thickness margin, double left) => new(margin.Left + left, margin.Top, margin.Right, margin.Bottom);

    // One lane.

    UIElement LaneList(Lane one, Overview overview)
    {
        var items = overview.Items(one, category);
        var list = new List<UIElement>();
        if (store.Tasks.IsStale) list.Add(Notice("采集器未更新，快照超过 15 秒，以下状态可能过期"));
        if (store.Tasks.Message.Length > 0) list.Add(Notice(store.Tasks.Message));
        if (items.Count == 0) list.Add(Empty(Lanes.WhenEmpty(one)));
        if (one == Lane.Answers && items.Count > 3)
        {
            var label = kit.Text($"{Sources.Title(category)} 的全部已读", Colors.Ink);
            label.Margin = new Thickness(10, 0, 10, 0);
            var all = kit.Button(label, "全部已读", () => Tick(items));
            (all.Height, all.HorizontalAlignment) = (28, HorizontalAlignment.Right);
            list.Add(all);
        }
        list.AddRange(items.Select(item => Card(item, one)));
        if (one != Lane.Answers) list.AddRange(HandledSection());
        list.AddRange(ThoughtsSection());
        var column = Kit.Column(12, [.. list]);
        column.Margin = new Thickness(12, 14, 14, 14);
        scroller.Content = column;
        return scroller;
    }

    FrameworkElement Card(AgentTask task, Lane one)
    {
        var link = Links.ForTask(task.Id, task.Source, task.Url);
        var details = Kit.Columns(
            (kit.Text(string.Join("  ", new[] { task.Project ?? Sources.Label(task.Source, task.Id), task.Progress }.Where(part => part != null)), Colors.Muted, limit: 1), true),
            (kit.Text(Times.Compact(task.UpdatedAt), Colors.Muted), false));
        var title = kit.Text(task.DisplayTitle, Colors.Ink, true, limit: 2);
        title.Margin = new Thickness(0, 3, 0, 0);
        var lines = Kit.Column(6, task.Reason is { Length: > 0 } reason ? [title, kit.Text(reason, Colors.Ink, limit: 3), details] : [title, details]);
        var arrow = kit.Icon(Icon.Open, link == null ? System.Windows.Media.Colors.Transparent : Colors.Muted);
        (arrow.VerticalAlignment, arrow.Margin) = (VerticalAlignment.Top, new Thickness(8, 6, 0, 0));
        var body = kit.Plain(Kit.Columns((lines, true), (arrow, false)), task.DisplayTitle, link == null ? null : () => Open(link, task));
        body.ToolTip = string.Join("\n", new[] { task.HasTopicLabel ? task.Title : null, Sources.Label(task.Source, task.Id), Times.Format(task.UpdatedAt, "yyyy-MM-dd HH:mm:ss") }.Where(part => part != null));
        var tick = kit.Checkbox(false, one == Lane.Answers ? "标为已读" : "标为已处理", () => Tick([task]));
        body.Margin = new Thickness(8, 0, 0, 0);
        return kit.Boxed(Kit.Columns((tick, false), (body, true)), Colors.Card, new Thickness(10), lifted: true);
    }

    IEnumerable<UIElement> HandledSection()
    {
        var entries = store.Handled.Items.Where(item => Sources.Includes(category, item.Source)).ToList();
        if (entries.Count == 0) yield break;
        yield return Disclosure("已处理", entries.Count);
        if (!IsOpen("已处理")) yield break;
        foreach (var entry in entries)
        {
            var title = kit.Text(entry.Title.Length > 0 ? entry.Title : "未命名对话", Colors.Muted, limit: 2);
            title.Margin = new Thickness(8, 4, 0, 0);
            yield return Kit.Columns((kit.Checkbox(true, "取消勾选即可恢复", () => Try("恢复失败", () => store.Handled.Restore(entry.Id))), false), (title, true));
        }
    }

    IEnumerable<UIElement> ThoughtsSection()
    {
        if (store.Thoughts.Items.Count == 0) yield break;
        yield return Disclosure("随手想法", store.Thoughts.Items.Count);
        if (!IsOpen("随手想法")) yield break;
        foreach (var thought in store.Thoughts.Items.Take(20)) yield return kit.Boxed(kit.Text(thought.Text, Colors.Ink), Colors.Card, new Thickness(10));
    }

    bool IsOpen(string title) => open.TryGetValue(title, out var value) && value;

    FrameworkElement Disclosure(string title, int count)
    {
        var arrow = new Border { Width = 14, Child = kit.Icon(IsOpen(title) ? Icon.Down : Icon.Right, Colors.Muted) };
        var row = Kit.Row(8, arrow, kit.Text(title, Colors.Muted, true), kit.Text(count.ToString(), Colors.Muted));
        row.MinHeight = 24;
        return kit.Plain(row, title, () => { open[title] = !IsOpen(title); Fill(); });
    }

    FrameworkElement Notice(string text)
    {
        var words = kit.Text(text, Colors.LaneInk);
        words.Margin = new Thickness(10, 0, 0, 0);
        var icon = kit.Icon(Icon.Alert, Colors.LaneInk);
        (icon.VerticalAlignment, icon.Margin) = (VerticalAlignment.Top, new Thickness(0, 2, 0, 0));
        return kit.Boxed(Kit.Columns((icon, false), (words, true)), Colors.Answers, new Thickness(10));
    }

    FrameworkElement Empty(string text)
    {
        FrameworkElement pet = store.Look.Pet switch
        {
            StatusPet icons => new StatusImage(icons, icons.DefaultIcon, 66, isPlaceholder: true),
            var other => new PetPortrait(other, 0.8, new Pose { Asleep = true }) { HorizontalAlignment = HorizontalAlignment.Center }
        };
        var words = kit.Text(text, Colors.Muted);
        words.HorizontalAlignment = HorizontalAlignment.Center;
        var column = Kit.Column(4, pet, words);
        column.Margin = new Thickness(0, 22, 0, 14);
        return column;
    }

    // Every conversation.

    UIElement EveryConversation()
    {
        var clear = kit.Plain(kit.Icon(Icon.Close, Colors.Muted), "清空", () => search.Clear());
        void ShowClear() => clear.Visibility = search.Text.Length > 0 ? Visibility.Visible : Visibility.Hidden;
        search.TextChanged += (_, _) => ShowClear();
        ShowClear();
        var field = kit.Boxed(Kit.Columns((kit.Icon(Icon.Search, Colors.Muted), false), (Field(search, "搜标题或项目", 8), true), (clear, false)),
                              Colors.Card, new Thickness(10, 0, 10, 0));
        (field.Height, field.Margin) = (34, new Thickness(12, 14, 14, 12));
        var whole = new Grid { RowDefinitions = { new RowDefinition { Height = GridLength.Auto }, new RowDefinition() } };
        whole.Children.Add(field);
        Grid.SetRow(found, 1);
        whole.Children.Add(found);
        return whole;
    }

    UIElement Found()
    {
        var conversations = store.Library.Find(category, search.Text);
        return conversations.Count == 0 ? Empty(search.Text.Length == 0 ? "还没有读到对话" : "没有找到") : ConversationList.Of(Rows(conversations));
    }

    /// <summary>Conversations under a day, week or month heading. Rows are made only as they scroll into view.</summary>
    List<Func<UIElement>> Rows(List<Conversation> conversations)
    {
        var rows = new List<Func<UIElement>>();
        var heading = "";
        foreach (var conversation in conversations)
        {
            var group = Group(Times.Parse(conversation.UpdatedAt));
            if (group != heading)
            {
                var (title, top) = (group, rows.Count == 0 ? 0 : 14);
                rows.Add(() => new Border { Margin = new Thickness(0, top, 0, 4), Child = kit.Text(title, Colors.Muted, true) });
                heading = group;
            }
            var format = group is "今天" or "昨天" ? "HH:mm" : "M-d";
            rows.Add(() => Line(conversation, format));
        }
        return rows;
    }

    static string Group(DateTimeOffset? time)
    {
        if (time is not { } moment) return "网页";
        var days = (DateTime.Today - moment.Date).Days;
        return days <= 0 ? "今天" : days == 1 ? "昨天" : days < 7 ? "过去 7 天" : moment.ToString("yyyy 年 M 月");
    }

    UIElement Line(Conversation conversation, string format)
    {
        var details = Kit.Columns(
            (kit.Text(conversation.Project ?? Sources.Label(conversation.Source, conversation.Id), Colors.Muted, limit: 1), true),
            (kit.Text(conversation.UpdatedAt == null ? "" : Times.Format(conversation.UpdatedAt, format), Colors.Muted), false));
        var lines = Kit.Column(4, kit.Text(conversation.Title, Colors.Ink, limit: 1), details);
        lines.Margin = new Thickness(0, 8, 0, 8);
        var link = conversation.Destination;
        var row = kit.Plain(lines, conversation.Title, link == null ? null : () => Open(link, null));
        row.ToolTip = conversation.Title;
        return new Grid { Children = { row, Edge(kit.Rule(true), VerticalAlignment.Bottom) } };
    }

    // Quick notes.

    FrameworkElement Composer()
    {
        var field = kit.Boxed(Field(note, "随手记下一个想法…", 0), Colors.Card, new Thickness(10, 7, 10, 7));
        field.MinHeight = 34;
        var send = kit.IconButton(Icon.Up, "保存想法", 34, SaveNote, Colors.Running);
        (send.Margin, send.VerticalAlignment) = (new Thickness(10, 0, 0, 0), VerticalAlignment.Bottom);
        void Enable()
        {
            send.IsEnabled = note.Text.Trim().Length > 0;
            ((UIElement)send.Content).Opacity = send.IsEnabled ? 1 : 0.35;
        }
        note.TextChanged += (_, _) => Enable();
        Enable();
        // Keep the composer clear of the folded corner and the lower rim.
        var margin = kit.Theme.Shape == Shape.Pencil || kit.Theme.Id is "nai" or "otto"
            ? new Thickness(20, 11, 22, 16) : new Thickness(12, 11, 14, 11);
        var column = new StackPanel { Margin = margin, Children = { Kit.Columns((field, true), (send, false)), message } };
        return column;
    }

    /// <summary>A text field without a frame of its own. The prompt shows while it is empty.</summary>
    FrameworkElement Field(TextBox box, string prompt, double indent)
    {
        box.Background = Brushes.Transparent;
        box.BorderThickness = default;
        box.Padding = default;
        box.Foreground = box.CaretBrush = Paint.Brush(Colors.Ink);
        box.FontFamily = new FontFamily(kit.Theme.IsPixel ? "Verdana, SimSun" : "Microsoft YaHei UI, Segoe UI");
        box.FontSize = 14;
        TextOptions.SetTextFormattingMode(box, TextFormattingMode.Display);
        TextOptions.SetTextRenderingMode(box, kit.Theme.IsPixel ? TextRenderingMode.Aliased : TextRenderingMode.Auto);
        box.VerticalContentAlignment = VerticalAlignment.Center;
        (box.AcceptsReturn, box.TextWrapping, box.MaxLines) = (box == note, box == note ? TextWrapping.Wrap : TextWrapping.NoWrap, 3);
        System.Windows.Automation.AutomationProperties.SetName(box, prompt);
        var hint = kit.Text(prompt, Colors.Muted);
        hint.IsHitTestVisible = false;
        hint.VerticalAlignment = VerticalAlignment.Center;
        hint.Margin = new Thickness(2, 0, 0, 0);
        void ShowHint() => hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Hidden;
        box.TextChanged += (_, _) => ShowHint();
        ShowHint();
        return new Grid { Margin = new Thickness(indent, 0, 0, 0), Children = { hint, new Border { Child = box } } };
    }

    void SaveNote()
    {
        var text = note.Text.Trim();
        if (text.Length == 0) return;
        Try("没有存下来", () =>
        {
            store.Thoughts.Add(text);
            feedback = "已保存在本机";
            note.Clear();
        });
    }

    // What clicking does.

    void Open(string link, AgentTask? task)
    {
        if (!Launch(link))
        {
            feedback = "这台电脑上没有能打开这个对话的应用";
            Fill();
            return;
        }
        // Looking at an answer is what the yellow circle was asking for.
        if (task?.Lane == Lanes.Key(Lane.Answers)) Try("没有存下来", () => store.Finish([task]));
    }

    void Tick(IReadOnlyList<AgentTask> tasks)
    {
        confetti.Throw(kit.Theme, Mouse.GetPosition(this));
        Try("没有存下来", () => store.Finish(tasks));
    }

    void Try(string failure, Action action)
    {
        try { action(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { feedback = $"{failure}：{error.Message}"; }
        Fill();
        Changed?.Invoke();
    }
}

/// <summary>A long list that only builds the rows on screen.</summary>
static class ConversationList
{
    public static UIElement Of(List<Func<UIElement>> rows)
    {
        var list = (ItemsControl)XamlReader.Parse("""
            <ItemsControl xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                          VirtualizingPanel.IsVirtualizing="True" VirtualizingPanel.ScrollUnit="Pixel" Focusable="False">
              <ItemsControl.Template>
                <ControlTemplate TargetType="ItemsControl">
                  <ScrollViewer CanContentScroll="True" VerticalScrollBarVisibility="Hidden" Padding="12,0,14,14" Focusable="False">
                    <ItemsPresenter/>
                  </ScrollViewer>
                </ControlTemplate>
              </ItemsControl.Template>
              <ItemsControl.ItemsPanel>
                <ItemsPanelTemplate><VirtualizingStackPanel/></ItemsPanelTemplate>
              </ItemsControl.ItemsPanel>
            </ItemsControl>
            """);
        list.ItemTemplate = new DataTemplate { VisualTree = new FrameworkElementFactory(typeof(Holder)) };
        list.ItemsSource = rows;
        return list;
    }

    sealed class Holder : Decorator
    {
        public Holder() => DataContextChanged += (_, _) => Child = (DataContext as Func<UIElement>)?.Invoke();
    }
}
