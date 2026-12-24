using System;
using System.Threading;

namespace AgentPet;

static class Program
{
    [STAThread]
    static void Main()
    {
        using var single = new Mutex(true, "Local\\AgentPet", out var isFirst);
        if (isFirst) new PetApp().Run();
    }
}
