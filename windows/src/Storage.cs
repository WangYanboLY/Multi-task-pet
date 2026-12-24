using System;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace AgentPet;

/// <summary>The files in <c>.agent-pet</c>, in the same format as on the Mac.</summary>
static class Storage
{
    public static readonly string UserFolder = Setting("USERPROFILE") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
    public static readonly string Home = Setting("AGENT_PET_HOME") ?? Path.Combine(UserFolder, ".agent-pet");

    static readonly DataContractJsonSerializerSettings Format = new() { UseSimpleDictionaryFormat = true };

    public static string PathOf(string name) => Path.Combine(Home, name);

    /// <summary>Null when the file is missing. Leaves it free for the collector to replace.</summary>
    public static T? Read<T>(string path) where T : class
    {
        if (!File.Exists(path)) return null;
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
        return (T?)new DataContractJsonSerializer(typeof(T), Format).ReadObject(file);
    }

    public static void Write<T>(string path, T value)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write))
            {
                new DataContractJsonSerializer(typeof(T), Format).WriteObject(file, value);
                file.Flush(true);
            }
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    public static string ToLine<T>(T value)
    {
        using var buffer = new MemoryStream();
        new DataContractJsonSerializer(typeof(T), Format).WriteObject(buffer, value);
        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    public static T? FromLine<T>(string line) where T : class
    {
        using var buffer = new MemoryStream(Encoding.UTF8.GetBytes(line));
        try { return (T?)new DataContractJsonSerializer(typeof(T), Format).ReadObject(buffer); }
        catch (System.Runtime.Serialization.SerializationException) { return null; }
    }

    static string? Setting(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        return string.IsNullOrEmpty(value) ? null : value;
    }
}
