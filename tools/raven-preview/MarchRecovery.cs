#if !BEFORE
using SurpriseRaven.Hooks.Raven;

namespace RavenPreview;

internal sealed partial class Clips
{
    // Each interruption starts at a sampled march pose. Reuse the game's actual
    // recovery, including the supporting claw and partially completed turn.
    internal BirdFrame[][] MarchRecovery(BirdFrame[] idle)
    {
        const string action = nameof(RavenIdleAction.March);
        int start = Array.FindIndex(idle, f => f.action == action);
        int end = Array.FindIndex(idle, start, f => f.action != action);
        var result = new BirdFrame[end-start][];
        for (int i = start; i < end; i++)
        {
            var bird = NewIdleBird();
            for (int tick = 0; tick < (i + 1) * Steps; tick++) bird.Update(Dt);
            var frames = new List<BirdFrame> { idle[i] };
            do
            {
                for (int tick = 0; tick < Steps; tick++) bird.Update(Dt, bird.PerchPoint);
                frames.Add(Bird(bird));
                if (frames.Count > Fps) throw new InvalidOperationException("March did not recover onto the lamp.");
            } while (bird.IdleAction == RavenIdleAction.March || bird.Pose.March.Active);
            result[i-start] = frames.ToArray();
        }
        return result;
    }
}
#endif
