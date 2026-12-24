using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Threading;

namespace AgentPet;

/// <summary>How the pet is standing at one moment.</summary>
readonly record struct Pose
{
    public bool Bent { get; init; }
    public bool EyesClosed { get; init; }
    public bool Asleep { get; init; }
    /// <summary>Stays on for a moment after a hop has landed.</summary>
    public bool Happy { get; init; }
    /// <summary>Steps above the ground during a hop.</summary>
    public int Lift { get; init; }
    /// <summary>How many "z"s are rising while asleep.</summary>
    public int Dream { get; init; }
}

/// <summary>
/// Decides the pet's pose. It breathes faster while conversations run, hops when asked
/// and falls asleep when nothing has been running for a while.
/// </summary>
sealed class Motion
{
    const int TicksUntilSleep = 200, TicksHappy = 12;
    static readonly int[] Hop = [1, 3, 4, 4, 3, 1, 0];

    readonly Random random = new();
    readonly Queue<int> jumps = new();
    int tick, nextBlink = 20, lastAwake, landed = -TicksHappy;
    bool isWorking;
    readonly DispatcherTimer? timer;

    public Motion()
    {
        // Windows' "animation effects" switch keeps the pet still.
        if (!SystemParameters.ClientAreaAnimation) return;
        timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) => Advance();
        timer.Start();
    }

    public event Action? Changed;
    public Pose Pose { get; private set; }
    public bool IsMoving => timer?.IsEnabled == true;

    public void Stop() => timer?.Stop();

    public bool IsWorking
    {
        set
        {
            isWorking = value;
            if (value) lastAwake = tick;
        }
    }

    public void Jump(int times = 1)
    {
        lastAwake = tick;
        if (!IsMoving || jumps.Count > 0) return;
        foreach (var step in Enumerable.Repeat(Hop, times).SelectMany(steps => steps)) jumps.Enqueue(step);
    }

    void Advance()
    {
        tick++;
        var next = new Pose();
        if (jumps.Count > 0)
        {
            var lift = jumps.Dequeue();
            next = next with { Lift = lift, Bent = lift == 0 };
            landed = tick;
        }
        else
        {
            var asleep = !isWorking && tick - lastAwake > TicksUntilSleep;
            var breath = asleep ? 14 : isWorking ? 4 : 8;
            next = next with { Asleep = asleep, Bent = tick / breath % 2 == 1, Dream = asleep ? tick / 7 % 4 : 0, EyesClosed = !asleep && tick >= nextBlink };
            if (next.EyesClosed && tick > nextBlink) nextBlink = tick + random.Next(25, 61);
        }
        next = next with { Happy = tick - landed < TicksHappy };
        if (next == Pose) return;
        Pose = next;
        Changed?.Invoke();
    }
}
