using System.Collections.Generic;
using System.Linq;

namespace AgentPet;

/// <summary>The three things the pet counts. Each has one color and one number everywhere.</summary>
enum Lane { Running, Answers, Attention }

static class Lanes
{
    public static readonly Lane[] All = [Lane.Running, Lane.Answers, Lane.Attention];

    public static string Title(Lane lane) => lane switch
    {
        Lane.Running => "进行中",
        Lane.Answers => "新回答",
        _ => "需要处理"
    };

    public static string WhenEmpty(Lane lane) => lane switch
    {
        Lane.Running => "没有正在跑的对话",
        Lane.Answers => "新回答都看过了",
        _ => "没有等你处理的对话"
    };
}

sealed record LaneItem(string Id, string Source, string Title, string? Original, string? Project, string Status,
                       string Time, string? Progress, string? Destination)
{
    public static LaneItem From(AgentTask task) => new(
        task.Id, task.Source, task.DisplayTitle, task.HasTopicLabel ? task.Title : null, task.Project, task.Status,
        task.UpdatedAt, task.Progress, Links.ForTask(task.Id, task.Source, task.Url));

    public static LaneItem From(UnreadAnswer answer, AgentTask? task) => new(
        answer.Id, answer.Source, task?.DisplayTitle ?? (answer.Title.Length > 0 ? answer.Title : "未命名对话"),
        task?.HasTopicLabel == true ? task.Title : null, task?.Project, "answered",
        answer.CompletedAt, null, Links.ForTask(answer.Id, answer.Source, answer.Url));
}

/// <summary>What each lane holds right now. The pet and the panel both read this.</summary>
sealed class Overview
{
    readonly Dictionary<Lane, List<LaneItem>> lanes;

    public Overview(TaskStore store, Inbox inbox, Handled handled)
    {
        var tasks = store.Tasks.Where(task => Sources.IsKnown(task.Source) && !handled.Contains(task.Id)).ToList();
        var byId = store.Tasks.GroupBy(task => task.Id).ToDictionary(group => group.Key, group => group.First());
        List<LaneItem> Sorted(IEnumerable<LaneItem> items) => items.OrderByDescending(item => item.Time, System.StringComparer.Ordinal).ToList();
        lanes = new()
        {
            [Lane.Running] = Sorted(tasks.Where(task => task.Status == "working").Select(LaneItem.From)),
            [Lane.Answers] = Sorted(inbox.Unread
                .Where(answer => Sources.IsKnown(answer.Source) && !handled.Contains(answer.Id) && !store.Scheduled.Contains(answer.Id))
                .Select(answer => LaneItem.From(answer, byId.TryGetValue(answer.Id, out var task) ? task : null))),
            [Lane.Attention] = Sorted(tasks
                .Where(task => task.Status is "waiting" or "failed" && !store.Scheduled.Contains(task.Id)).Select(LaneItem.From))
        };
    }

    public List<LaneItem> Items(Lane lane, Category category) => lanes[lane].Where(item => Sources.Includes(category, item.Source)).ToList();

    public int Count(Lane lane) => lanes[lane].Count;

    public int Count(Lane lane, Category category) => lanes[lane].Count(item => Sources.Includes(category, item.Source));
}
