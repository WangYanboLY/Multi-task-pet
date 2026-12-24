using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;

namespace AgentPet;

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
            Id = task.Id, Source = task.Source, Title = task.DisplayTitle, Status = task.Status, Revision = task.AnswerRevision,
            HandledAt = DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'")
        },
        .. Items.Where(item => item.Id != task.Id)]);

    public void Restore(string id) => Save([.. Items.Where(item => item.Id != id)]);

    /// <summary>Lets go of anything whose status or answer has moved on since it was ticked.</summary>
    public void Reconcile(IReadOnlyList<AgentTask> tasks)
    {
        var current = tasks.GroupBy(task => task.Id).ToDictionary(group => group.Key, group => group.Last());
        var kept = Items.Where(item => !(current.TryGetValue(item.Id, out var task) && HasMovedOn(item, task))).ToList();
        if (kept.Count == Items.Count) return;
        // Nobody asked for this one, so a file that cannot be written just waits for the next change.
        try { Save(kept); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>"unknown" can be a browser tab that stopped reporting, which says nothing new.</summary>
    static bool HasMovedOn(HandledTask item, AgentTask task) =>
        (task.Status != "unknown" && task.Status != item.Status)
        || (!string.IsNullOrEmpty(task.AnswerRevision) && task.AnswerRevision != item.Revision);

    void Save(List<HandledTask> items)
    {
        Items = items;
        Storage.Write(path, new Saved { Items = items });
    }
}

/// <summary>
/// The answers ticked off or opened from the pet. Codex and Claude only notice the ones that are
/// opened in their own windows.
/// </summary>
sealed class ReadAnswers
{
    readonly string path;
    /// <summary>The last answer dealt with in each conversation.</summary>
    readonly Dictionary<string, string> read = [];

    public ReadAnswers(string? path = null)
    {
        this.path = path ?? Storage.PathOf("read-answers.json");
        try { read = Storage.Read<Dictionary<string, string>>(this.path) ?? []; }
        catch (Exception error) when (error is IOException or SerializationException or UnauthorizedAccessException) { }
    }

    public bool Contains(AgentTask task) => task.Lane == Lanes.Key(Lane.Answers) && read.TryGetValue(task.Id, out var answer) && answer == (task.AnswerRevision ?? "");

    public void Add(IEnumerable<AgentTask> tasks)
    {
        foreach (var task in tasks.Where(task => task.Lane == Lanes.Key(Lane.Answers))) read[task.Id] = task.AnswerRevision ?? "";
        Storage.Write(path, read);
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
            if (!File.Exists(this.path)) return;
            foreach (var line in File.ReadAllLines(this.path))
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
