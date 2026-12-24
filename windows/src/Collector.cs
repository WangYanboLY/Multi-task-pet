using System;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;

namespace AgentPet;

/// <summary>Runs the same collector as the Mac app, with the copy of Python that ships next to this program.</summary>
sealed class Collector : IDisposable
{
    readonly IntPtr job = Native.CreateJob();
    Process? process;
    bool isQuitting;

    public void Start()
    {
        var folder = AppDomain.CurrentDomain.BaseDirectory;
        var script = Path.Combine(folder, "collector", "collector.py");
        var python = Path.Combine(folder, "python", "python.exe");
        if (!File.Exists(script) || !File.Exists(python)) return;
        process = new Process
        {
            StartInfo = new ProcessStartInfo(python, $"\"{script}\" --parent-pid {Process.GetCurrentProcess().Id}")
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true
            },
            EnableRaisingEvents = true
        };
        var errors = "";
        process.ErrorDataReceived += (_, e) => errors = (errors + "\n" + e.Data).Trim();
        process.Exited += async (_, _) =>
        {
            if (isQuitting) return;
            // The reason stays on this PC, for when someone asks why the pet stopped counting.
            try { File.WriteAllText(Storage.PathOf("collector-error.log"), $"{DateTime.Now:s}\n{errors}\n"); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            await Task.Delay(3000);
            if (!isQuitting) Start();
        };
        process.Start();
        process.BeginErrorReadLine();
        Native.AssignProcessToJobObject(job, process.Handle);
    }

    public void Dispose()
    {
        isQuitting = true;
        try { process?.Kill(); }
        catch (InvalidOperationException) { }
    }
}
