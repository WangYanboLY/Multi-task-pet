using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace AgentPet;

/// <summary>One brief reaction to each new answer revision, independent of the unread counter.</summary>
sealed class AnswerReaction
{
    readonly HashSet<(string Id, string Revision)> seen = [];
    readonly Func<TimeSpan> now;
    TimeSpan until;

    public AnswerReaction(Func<TimeSpan>? clock = null)
    {
        var elapsed = Stopwatch.StartNew();
        now = clock ?? (() => elapsed.Elapsed);
    }

    public TimeSpan Remaining => until - now() is { Ticks: > 0 } left ? left : TimeSpan.Zero;
    public bool Active => Remaining > TimeSpan.Zero;
    public TimeSpan StartedAt { get; private set; }
    public TimeSpan Elapsed => now() - StartedAt;

    // Remember startup answers, answered conversations on other themes and read items too.
    // A changed reason may warrant a tray notification but is still the same answer.
    // Browser tabs only report some seconds after a launch, so an answer from before it is never new.
    public bool Observe(IEnumerable<AgentTask> waiting, DateTimeOffset launched, bool ready, bool selected, Func<AgentTask, bool> unread)
    {
        bool arrived = false;
        foreach (var task in waiting)
            if (task.Lane == "answers" && seen.Add((task.Id, task.Revision)) && ready && selected && unread(task)
                && !(Times.Parse(task.UpdatedAt) < launched))
            {
                arrived = true;
                var arrival = now();
                // Another answer extends the deadline without resetting playback.
                if (arrival >= until) StartedAt = arrival;
                until = arrival + TimeSpan.FromSeconds(3);
            }
        return arrived;
    }

    public void Cancel() => until = TimeSpan.Zero;
}
