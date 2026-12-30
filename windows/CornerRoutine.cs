using System;
using System.Collections.Generic;

/// The corner has its own clock. Start it on arrival, never while crossing the screen.
sealed class CornerRoutine
{
    readonly List<Act> choices = new List<Act>();
    P2 home;
    Act activity;
    int beforeNap;
    double time, duration;
    public bool Approaching { get; private set; }

    public void Reset()
    {
        home = default; Approaching = true;
        choices.Clear();
    }

    void Begin(Act act, double seconds)
    {
        activity = act; time = 0; duration = seconds;
    }

    void Next(bool naps, bool toys)
    {
        if (activity == Act.sleep) { Begin(Act.wake, .9); return; }
        if (activity != Act.sit) { Begin(Act.sit, M.random(1.2, 3.2)); return; }
        if (beforeNap <= 0)
        {
            beforeNap = (int)M.random(2, 5);
            if (naps) { Begin(Act.sleep, M.random(13, 30)); return; }
        }
        // Draw without replacement so a cat never spends the whole break meowing.
        if (!toys) choices.Remove(Act.play);
        if (choices.Count == 0)
        {
            choices.AddRange(new[] { Act.run, Act.stretch, Act.scoot, Act.meow });
            choices.AddRange(Acts.Tricks);
            if (toys) choices.Add(Act.play);
        }
        int index = (int)M.random(0, choices.Count);
        Act pick = choices[index]; choices.RemoveAt(index); beforeNap--;
        Begin(pick, pick == Act.run ? 2.4 : pick == Act.scoot ? 5.3 :
                    pick == Act.play ? M.random(4, 8) : pick.Duration().Value);
    }

    public P2 Step(double dt, P2 edge, P2 pos, double size, bool naps, bool toys, out Act pose)
    {
        var target = new P2(edge.x - 10 - 60*size, edge.y + 10 + 32*size);
        if (home.x != target.x || home.y != target.y) { home = target; Approaching = true; }
        pose = Act.sit;
        if (Approaching)
        {
            if (M.hypot(home.x - pos.x, home.y - pos.y) > 2) return home;
            Approaching = false;
            beforeNap = (int)M.random(2, 5);
            Begin(Act.sit, M.random(2.5, 4.2));
        }
        time += dt;
        if (time >= duration || activity == Act.sleep && !naps || activity == Act.play && !toys)
            Next(naps, toys);
        pose = activity;
        double Ease(double start, double span) => M.smooth((float)((time - start)/span));
        if (activity == Act.run)
        {
            pose = Act.sit; // the follower chooses the stride from the distance travelled
            target.x -= 80 * size * (Ease(0, .34) - Ease(1.25, .34));
        }
        if (activity == Act.scoot)
        {
            pose = time >= 2.4 && time < 4.8 ? Act.scoot : Act.sit;
            target.x -= 80 * size * (Ease(0, 1.5) - Animator.ScootTravel(time - 2.4));
        }
        return target;
    }
}
