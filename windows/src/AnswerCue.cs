using System;
using System.IO;
using System.Media;
using System.Text;

namespace AgentPet;

/// <summary>Preload the local notification sound when its theme is selected.</summary>
sealed class AnswerCue : IDisposable
{
    string? loaded;
    MemoryStream? clip;
    SoundPlayer? player;
    bool started;

    public void Prepare(string path)
    {
        if (path == loaded) return;
        Dispose();
        try
        {
            var bytes = File.ReadAllBytes(path);
            if (bytes.Length < 44 || Encoding.ASCII.GetString(bytes, 0, 4) != "RIFF"
                || Encoding.ASCII.GetString(bytes, 8, 4) != "WAVE") return;
            clip = new MemoryStream(bytes, writable: false);
            player = new SoundPlayer(clip);
            player.Load();
            loaded = path;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException
            or ArgumentException or TimeoutException)
        {
            // Missing or damaged audio must not interrupt visual notifications.
            Dispose();
        }
    }

    public void Play(string path)
    {
        Prepare(path);
        if (player == null) return;
        try
        {
            // The recording already contains the entire cue. Play once, asynchronously.
            player.Play();
            started = true;
        }
        catch (Exception error) when (error is IOException or InvalidOperationException or TimeoutException)
        {
            Dispose();
        }
    }

    public void Stop()
    {
        if (!started) return;
        player?.Stop();
        started = false;
    }

    public void Dispose()
    {
        Stop();
        player?.Dispose();
        clip?.Dispose();
        loaded = null;
        player = null;
        clip = null;
    }
}
