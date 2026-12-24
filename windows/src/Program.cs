using System;
using System.IO;
using System.Threading;
using System.Windows;

namespace AgentPet;

static class Program
{
    [STAThread]
    static void Main()
    {
        using var single = new Mutex(true, "Local\\AgentPet", out var isFirst);
        if (!isFirst) return;
        if (!File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "skins", "pixel.json")))
        {
            // Opened from inside the zip file, Windows only unpacks the program itself.
            MessageBox.Show("请先把整个压缩包解压到一个文件夹，再打开里面的 AgentPet.exe。", "Agent Pet");
            return;
        }
        new PetApp().Run();
    }
}
