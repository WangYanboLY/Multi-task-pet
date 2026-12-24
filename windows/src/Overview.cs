using System;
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

    /// <summary>The collector's name for the lane.</summary>
    public static string Key(Lane lane) => lane.ToString().ToLowerInvariant();
}

/// <summary>What each lane holds right now. The pet and the panel both read this.</summary>
sealed class Overview
{
    readonly Dictionary<Lane, List<AgentTask>> lanes;

    public Overview(IReadOnlyList<AgentTask> tasks, Handled handled, ReadAnswers read) => lanes = Lanes.All.ToDictionary(lane => lane, lane => tasks
        .Where(task => task.Lane == Lanes.Key(lane) && Sources.IsKnown(task.Source) && !handled.Contains(task.Id) && !read.Contains(task))
        .OrderByDescending(task => task.UpdatedAt, StringComparer.Ordinal).ToList());

    public List<AgentTask> Items(Lane lane, Category category) => lanes[lane].Where(task => Sources.Includes(category, task.Source)).ToList();

    public int Count(Lane lane) => lanes[lane].Count;

    public int Count(Lane lane, Category category) => lanes[lane].Count(task => Sources.Includes(category, task.Source));
}
