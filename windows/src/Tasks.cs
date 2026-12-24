using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.Serialization;

namespace AgentPet;

[DataContract]
sealed class AgentTask
{
    [DataMember(Name = "id", IsRequired = true)] public string Id = "";
    [DataMember(Name = "source", IsRequired = true)] public string Source = "";
    [DataMember(Name = "family_id", IsRequired = true)] public string FamilyId = "";
    [DataMember(Name = "family", IsRequired = true)] public string Family = "";
    [DataMember(Name = "title", IsRequired = true)] public string Title = "";
    [DataMember(Name = "topic_label")] public string? TopicLabel;
    [DataMember(Name = "status", IsRequired = true)] public string Status = "";
    [DataMember(Name = "updated_at", IsRequired = true)] public string UpdatedAt = "";
    [DataMember(Name = "completed")] public int? Completed;
    [DataMember(Name = "total")] public int? Total;
    [DataMember(Name = "url")] public string? Url;
    [DataMember(Name = "answer_revision")] public string? AnswerRevision;

    /// <summary>Null for chats that were started without a folder.</summary>
    public string? Project => FamilyId == Id || FamilyId.StartsWith("web:") || Family.Length == 0 ? null : Family;

    public string DisplayTitle
    {
        get
        {
            var label = TopicLabel?.Trim() ?? "";
            return label.Length > 0 ? label : Title.Length > 0 ? Title : "未命名对话";
        }
    }

    public bool HasTopicLabel => TopicLabel?.Trim() is { Length: > 0 } label && Title.Length > 0 && label != Title.Trim();

    public string? Progress => Completed is { } done && Total is { } all && all > 0 && done >= 0 && done <= all ? $"{done}/{all}" : null;
}

[DataContract]
sealed class TaskSnapshot
{
    [DataMember(Name = "generated_at", IsRequired = true)] public string GeneratedAt = "";
    [DataMember(Name = "tasks", IsRequired = true)] public List<AgentTask> Tasks = [];
    [DataMember(Name = "ignored_task_ids")] public List<string>? IgnoredTaskIds;
    [DataMember(Name = "scheduled_task_ids")] public List<string>? ScheduledTaskIds;
}

/// <summary>What the collector last wrote about running and recent conversations.</summary>
sealed class TaskStore
{
    readonly string path;

    public TaskStore(string? path = null) => this.path = path ?? Storage.PathOf("tasks.json");

    public IReadOnlyList<AgentTask> Tasks { get; private set; } = [];
    public HashSet<string> Ignored { get; private set; } = [];
    public HashSet<string> Scheduled { get; private set; } = [];
    public string Message { get; private set; } = "正在读取任务…";
    public bool HasSnapshot { get; private set; }
    DateTimeOffset? generatedAt;

    public bool IsStale => HasSnapshot && (generatedAt is not { } made || (DateTimeOffset.Now - made).Duration() > TimeSpan.FromSeconds(15));

    public void Reload()
    {
        try
        {
            var snapshot = Storage.Read<TaskSnapshot>(path);
            HasSnapshot = snapshot != null;
            generatedAt = Times.Parse(snapshot?.GeneratedAt);
            Ignored = [.. snapshot?.IgnoredTaskIds ?? []];
            Scheduled = [.. snapshot?.ScheduledTaskIds ?? []];
            Tasks = snapshot?.Tasks.Where(task => !Ignored.Contains(task.Id)).ToList() ?? [];
            Message = Tasks.Count > 0 ? "" : HasSnapshot ? "目前没有观察到任务。" : "等待任务数据。";
        }
        catch (Exception error) when (error is IOException or SerializationException or UnauthorizedAccessException)
        {
            // Keep the last good snapshot while the collector is replacing the file.
            Message = "本次读取失败：" + error.Message;
        }
    }
}

[DataContract]
sealed class Conversation
{
    [DataMember(Name = "id", IsRequired = true)] public string Id = "";
    [DataMember(Name = "source", IsRequired = true)] public string Source = "";
    [DataMember(Name = "title", IsRequired = true)] public string Title = "";
    [DataMember(Name = "project")] public string? Project;
    [DataMember(Name = "updated_at")] public string? UpdatedAt;
    [DataMember(Name = "url")] public string? Url;

    public string? Destination => Links.ForTask(Id, Source, Url);
}

/// <summary>Every conversation this PC knows about, however old.</summary>
sealed class Library
{
    [DataContract]
    sealed class Saved
    {
        [DataMember(Name = "conversations", IsRequired = true)] public List<Conversation> Conversations = [];
    }

    readonly string path;
    DateTime loaded;
    List<Conversation> conversations = [];

    public Library(string? path = null) => this.path = path ?? Storage.PathOf("conversations.json");

    /// <summary>True when the list changed.</summary>
    public bool Reload()
    {
        var modified = File.GetLastWriteTimeUtc(path);
        if (modified == loaded || !File.Exists(path)) return false;
        try { conversations = Storage.Read<Saved>(path)?.Conversations ?? []; }
        catch (Exception error) when (error is IOException or SerializationException or UnauthorizedAccessException) { return false; }
        loaded = modified;
        return true;
    }

    public List<Conversation> Find(Category category, string query)
    {
        var words = query.Split([' '], StringSplitOptions.RemoveEmptyEntries);
        return conversations.Where(item => Sources.Includes(category, item.Source)
            && words.All(word => Has(item.Title, word) || Has(item.Project, word))).ToList();
    }

    static bool Has(string? text, string word) => text?.IndexOf(word, StringComparison.CurrentCultureIgnoreCase) >= 0;
}

enum Category { Gpt, Claude }

static class Sources
{
    public static readonly Category[] All = [Category.Gpt, Category.Claude];

    public static string Title(Category category) => category == Category.Gpt ? "GPT" : "Claude";

    public static bool Includes(Category category, string source) => category == Category.Gpt
        ? Normalized(source) is "codex" or "chatgpt" or "gpt"
        : Normalized(source) is "claude" or "claude_code" or "claudecode";

    public static bool IsKnown(string source) => All.Any(category => Includes(category, source));

    /// <summary>Claude Code sessions opened in the desktop app also call themselves "Claude".</summary>
    public static string Label(string source, string id) => id.StartsWith("claude-code:") ? "Claude Code" : Normalized(source) switch
    {
        "codex" => "Codex",
        "claude_code" or "claudecode" => "Claude Code",
        "claude" => "Claude",
        "chatgpt" or "gpt" => "ChatGPT",
        _ => source.Length == 0 ? "其他" : source
    };

    static string Normalized(string source) => source.ToLowerInvariant().Replace('-', '_').Replace(' ', '_');
}

/// <summary>The links that open a conversation. Anything unexpected is dropped rather than launched.</summary>
static class Links
{
    public static string? ForTask(string id, string source, string? raw)
    {
        if (Uri.TryCreate(raw, UriKind.Absolute, out var link))
        {
            if (link.Scheme is "https" or "http" or "codex") return link.AbsoluteUri;
            const string resume = "claude://code/continue?session=local_";
            if (id.StartsWith("claude-code:") && raw!.StartsWith(resume) && IsId(raw.Substring(resume.Length))) return raw;
        }
        return Sources.Includes(Category.Gpt, source) && id.StartsWith("codex:") && IsId(id.Substring(6)) ? "codex://threads/" + id.Substring(6) : null;
    }

    static bool IsId(string text) => Guid.TryParseExact(text, "D", out _);
}

static class Times
{
    public static DateTimeOffset? Parse(string? raw) =>
        DateTimeOffset.TryParse(raw, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var time) ? time.ToLocalTime() : null;

    /// <summary>Clock time for today, with the date in front for anything older.</summary>
    public static string Compact(string? raw) =>
        Format(raw, Parse(raw)?.Date == DateTime.Today ? "HH:mm" : "M-d HH:mm");

    public static string Format(string? raw, string format) => Parse(raw)?.ToString(format, CultureInfo.InvariantCulture) ?? "时间未知";
}
