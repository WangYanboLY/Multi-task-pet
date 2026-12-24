using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;

namespace AgentPet;

[DataContract]
sealed class UnreadAnswer
{
    [DataMember(Name = "id", IsRequired = true)] public string Id = "";
    [DataMember(Name = "source", IsRequired = true)] public string Source = "";
    [DataMember(Name = "title", IsRequired = true)] public string Title = "";
    [DataMember(Name = "completedAt", IsRequired = true)] public string CompletedAt = "";
    [DataMember(Name = "revision", EmitDefaultValue = false)] public string? Revision;
    [DataMember(Name = "url", EmitDefaultValue = false)] public string? Url;
}

/// <summary>Answers that finished while the pet was watching and have not been looked at.</summary>
sealed class Inbox
{
    const int RevisionHistory = 32;

    [DataContract]
    sealed class Cursor
    {
        [DataMember(Name = "status", IsRequired = true)] public string Status = "";
        [DataMember(Name = "revision", EmitDefaultValue = false)] public string? Revision;
        [DataMember(Name = "seenCompletedRevisions", IsRequired = true)] public List<string> Seen = [];
    }

    [DataContract]
    sealed class Saved
    {
        [DataMember(Name = "version")] public int Version = 1;
        [DataMember(Name = "initialized")] public bool Initialized;
        [DataMember(Name = "cursors", IsRequired = true)] public Dictionary<string, Cursor> Cursors = [];
        [DataMember(Name = "unread", IsRequired = true)] public List<UnreadAnswer> Unread = [];
    }

    readonly string path;
    Saved state = new();

    public Inbox(string? path = null)
    {
        this.path = path ?? Storage.PathOf("read-state.json");
        try
        {
            if (Storage.Read<Saved>(this.path) is { Version: 1 } saved) state = saved;
        }
        catch (Exception error) when (error is IOException or SerializationException or UnauthorizedAccessException)
        {
            // A damaged file must never turn old answers into new alerts, so start over.
        }
    }

    public IReadOnlyList<UnreadAnswer> Unread => state.Unread;

    /// <summary>Returns the answers first seen as finished in this snapshot. The first one only sets the baseline.</summary>
    public List<UnreadAnswer> Ingest(IReadOnlyList<AgentTask> tasks)
    {
        var arrivals = new List<UnreadAnswer>();
        if (tasks.Count == 0) return arrivals;
        var changed = false;
        foreach (var task in tasks)
        {
            var revision = string.IsNullOrWhiteSpace(task.AnswerRevision) ? null : task.AnswerRevision!.Trim();
            var finished = task.Status is "idle" or "done";
            if (!state.Initialized || !state.Cursors.TryGetValue(task.Id, out var cursor))
            {
                // A conversation first seen when already idle is history, not news.
                state.Cursors[task.Id] = new Cursor { Status = task.Status, Revision = revision, Seen = finished && revision != null ? [revision] : [] };
                changed = true;
                continue;
            }
            var isNew = revision != null && !cursor.Seen.Contains(revision);
            if (finished && isNew && (cursor.Status is "working" or "waiting" || cursor.Seen.Count > 0))
            {
                var answer = new UnreadAnswer
                {
                    Id = task.Id, Source = task.Source, Title = task.Title, Revision = revision, Url = task.Url,
                    CompletedAt = task.UpdatedAt.Length > 0 ? task.UpdatedAt : DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'")
                };
                state.Unread.RemoveAll(item => item.Id == task.Id);
                state.Unread.Add(answer);
                arrivals.Add(answer);
            }
            if (finished && isNew)
            {
                cursor.Seen.Add(revision!);
                if (cursor.Seen.Count > RevisionHistory) cursor.Seen.RemoveRange(0, cursor.Seen.Count - RevisionHistory);
                changed = true;
            }
            changed |= cursor.Status != task.Status || cursor.Revision != revision;
            cursor.Status = task.Status;
            cursor.Revision = revision;
        }
        state.Initialized = true;
        if (changed) Save();
        return arrivals;
    }

    public void MarkRead(string id)
    {
        if (state.Unread.RemoveAll(item => item.Id == id) > 0) Save();
    }

    /// <summary>Forgets conversations that turned out to be subagents.</summary>
    public void Discard(HashSet<string> ids)
    {
        var known = state.Cursors.Keys.Where(ids.Contains).ToList();
        known.ForEach(id => state.Cursors.Remove(id));
        if (state.Unread.RemoveAll(item => ids.Contains(item.Id)) + known.Count > 0) Save();
    }

    void Save()
    {
        // The next change writes everything again, so a failed write only risks showing an answer twice.
        try { Storage.Write(path, state); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }
}

[DataContract]
sealed class HandledTask
{
    [DataMember(Name = "id", IsRequired = true)] public string Id = "";
    [DataMember(Name = "source", IsRequired = true)] public string Source = "";
    [DataMember(Name = "title", IsRequired = true)] public string Title = "";
    [DataMember(Name = "status", IsRequired = true)] public string Status = "";
    [DataMember(Name = "revision", EmitDefaultValue = false)] public string? Revision;
    [DataMember(Name = "resolvedAt", IsRequired = true)] public string HandledAt = "";
}

/// <summary>Conversations the user ticked off. They come back when something new happens in them.</summary>
sealed class Handled
{
    [DataContract]
    sealed class Saved
    {
        [DataMember(Name = "version")] public int Version = 1;
        [DataMember(Name = "resolved", IsRequired = true)] public List<HandledTask> Items = [];
    }

    readonly string path;

    public Handled(string? path = null)
    {
        this.path = path ?? Storage.PathOf("resolved-tasks.json");
        try { Items = Storage.Read<Saved>(this.path)?.Items ?? []; }
        catch (Exception error) when (error is IOException or SerializationException or UnauthorizedAccessException) { }
    }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<HandledTask> Items { get; private set; } = [];

    public bool Contains(string id) => Items.Any(item => item.Id == id);

    public void Add(AgentTask task) => Save([
        new HandledTask
        {
            Id = task.Id, Source = task.Source, Title = task.Title, Status = task.Status, Revision = task.AnswerRevision,
            HandledAt = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'")
        },
        .. Items.Where(item => item.Id != task.Id)]);

    public void Restore(string id) => Save([.. Items.Where(item => item.Id != id)]);

    /// <summary>Drops subagents and anything whose status or answer has moved on since it was ticked.</summary>
    public void Reconcile(IReadOnlyList<AgentTask> tasks, HashSet<string> ignored)
    {
        var current = tasks.GroupBy(task => task.Id).ToDictionary(group => group.Key, group => group.Last());
        var kept = Items.Where(item => !ignored.Contains(item.Id)
            && !(current.TryGetValue(item.Id, out var task) && HasMovedOn(item, task))).ToList();
        if (kept.Count != Items.Count) Save(kept);
    }

    /// <summary>"unknown" can be a browser tab that stopped reporting, which says nothing new.</summary>
    static bool HasMovedOn(HandledTask item, AgentTask task) =>
        (task.Status != "unknown" && task.Status != item.Status)
        || (!string.IsNullOrWhiteSpace(task.AnswerRevision) && task.AnswerRevision != item.Revision);

    void Save(List<HandledTask> items)
    {
        Storage.Write(path, new Saved { Items = items });
        Items = items;
    }
}

[DataContract]
sealed class Thought
{
    [DataMember(Name = "id", IsRequired = true)] public string Id = "";
    [DataMember(Name = "text", IsRequired = true)] public string Text = "";
    [DataMember(Name = "createdAt", IsRequired = true)] public string CreatedAt = "";
}

/// <summary>Quick notes. One line of JSON each, appended to a file on this PC.</summary>
sealed class Thoughts
{
    readonly string path;
    readonly List<Thought> items = [];

    public Thoughts(string? path = null)
    {
        this.path = path ?? Storage.PathOf("thoughts.jsonl");
        try
        {
            foreach (var line in File.Exists(this.path) ? File.ReadAllLines(this.path) : [])
                if (Storage.FromLine<Thought>(line) is { } thought) items.Insert(0, thought);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<Thought> Items => items;

    public void Add(string text)
    {
        var thought = new Thought
        {
            Id = Guid.NewGuid().ToString().ToUpperInvariant(), Text = text, CreatedAt = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'")
        };
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.AppendAllText(path, Storage.ToLine(thought) + "\n");
        items.Insert(0, thought);
    }
}
