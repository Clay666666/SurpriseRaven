using Godot;
using static Program;
using SurpriseRaven.Hooks.Raven;

internal static class BirdOfferingGazeCases
{
    internal static void Run()
    {
        InterruptHopAtSettlement(shaking: false);
        InterruptHopAtSettlement(shaking: true);
        foreach (int fps in new[] { 30, 60, 144 })
        {
            ComparePointers(fps, immediate: false, reduced: false, swallow: false, hasRewards: true);
            ComparePointers(fps, immediate: true, reduced: false, swallow: false, hasRewards: true);
            ComparePointers(fps, immediate: true, reduced: true, swallow: false, hasRewards: true);
            ComparePointers(fps, immediate: false, reduced: false, swallow: true, hasRewards: false);
            ComparePointers(fps, immediate: false, reduced: false, swallow: false, hasRewards: false);
        }
    }

    private static void InterruptHopAtSettlement(bool shaking)
    {
        var bird = new RavenBirdMotion(RavenLayout.Perch, 7919);
        const double dt = 1d / 60;
        for (int tick = 0; tick < 240 * 60; tick++)
        {
            bird.Update(dt);
            if (bird.IdleAction != RavenIdleAction.DoubleHopShake ||
                (shaking ? Math.Abs(bird.IdleShakeAngle) < .06f : bird.HopHeight < 4)) continue;
            float height = bird.HopHeight;
            bird.SetOfferingGaze(true);
            Check(bird.IdleAction == RavenIdleAction.None && bird.IdleShakeAngle == 0 && bird.HopHeight == height,
                "Immediate settlement clears the head shake on the same frame and preserves airborne height");
            for (int i = 0; i < 60; i++) bird.Update(dt, RavenLayout.Perch + Vector2.Right * 450);
            Check(bird.HopHeight == 0 && bird.IdleShakeAngle == 0 && bird.BeakDirection.Dot(Vector2.Left) > .94f,
                "An interrupted hop finishes its current landing and faces forward");
            return;
        }
        throw new InvalidOperationException("The seeded idle sequence did not reach the settlement interrupt pose");
    }

    private static void ComparePointers(int fps, bool immediate, bool reduced, bool swallow, bool hasRewards)
    {
        RavenBirdMotion NewBird() => new(RavenLayout.Perch, 52) { ReducedMotion = reduced };
        var left = NewBird();
        var right = NewBird();
        var leftPointer = new Vector2(90, 170);
        var rightPointer = new Vector2(1750, 900);
        var timings = new RavenTimings();
        var round = new RavenTimeline(timings, swallow, gainsLight: true);
        double dt = 1d / fps;
        for (int tick = 0; tick < fps; tick++)
        {
            left.Update(dt, leftPointer);
            right.Update(dt, rightPointer);
        }
        Check(left.BeakDirection.Dot(right.BeakDirection) < 0, "Both birds were watching opposite pointers before the stake settled");
        Vector2? release = null;
        int forwardSamples = 0;
        int matched = 0;
        int resumed = 0;
        bool resumedSmoothly = false;
        for (int tick = 0; tick * dt < round.TimeOf(RavenCue.Finish) + .65; tick++)
        {
            double t = tick * dt;
            if (immediate || t + 1e-9 >= timings.OfferFly) round.StakeSettled();
            bool locked = round.GazeLocked;
            left.SetOfferingGaze(locked);
            right.SetOfferingGaze(locked);
            Vector2 from = left.Position, previousLook = left.BeakDirection;
            if (tick > 0)
            {
                left.Update(dt, leftPointer);
                right.Update(dt, rightPointer);
            }
            if (locked)
            {
                if (left.HeadWorld.Origin.DistanceTo(right.HeadWorld.Origin) > .002f
                    || left.BeakDirection.Dot(right.BeakDirection) < .99999f
                    || left.PupilOffset.DistanceTo(right.PupilOffset) > .0001f
                    || left.CarryPosition.DistanceTo(right.CarryPosition) > .002f)
                    throw new InvalidOperationException($"Offering gaze leaked a pointer at {t:F3}s, {fps} fps");
                if (left.Visible && left.Alpha > .1f && Math.Abs(left.BeakDirection.AngleTo(previousLook)) > 18 * dt)
                    throw new InvalidOperationException($"Scripted bill turned abruptly at {t:F3}s, {fps} fps");
                matched++;
                if (t > .52 && t < .64 && !left.Flying)
                    Check(left.BeakDirection.Dot(Vector2.Left) > .94f && left.PupilOffset.X < 0, "Perched bill and pupil face forward");
                if (!reduced && t > 2.42 && t < 2.58)
                {
                    if (left.BeakDirection.Dot((left.Position - from).Normalized()) < .92f || left.PupilOffset.X >= 0)
                        throw new InvalidOperationException("The climbing bird must look along its travel, ahead of its shoulder");
                    forwardSamples++;
                }
            }
            else if (release.HasValue && left.Visible)
            {
                if (resumed++ == 0) resumedSmoothly = previousLook.Dot(left.BeakDirection) > .70f;
            }
            foreach (var cue in round.Advance(tick == 0 ? 0 : dt))
            {
                RavenBirdCuesHooks.Apply(left, cue, timings);
                RavenBirdCuesHooks.Apply(right, cue, timings);
                if (cue == RavenCue.Drop)
                {
                    Check(locked, "The actual release frame still uses the same forward-looking bill for both pointers");
                    if (hasRewards)
                    {
                        release = left.CarryPosition;
                        round.RewardProduced();
                    }
                }
                if (cue == RavenCue.Finish && !hasRewards)
                    Check(locked, "Swallows and a missing reward retain scripted gaze through the last cue");
            }
        }
        Check(matched > fps && !round.GazeLocked && (reduced || forwardSamples > 0),
            "The round owns its lock from the settled stake until production or completion");
        if (release.HasValue)
        {
            Check(resumedSmoothly && resumed > fps / 2 && left.BeakDirection.Dot(right.BeakDirection) < 0,
                "The next update takes the current still pointer smoothly and the two birds follow it again");
        }
        var restored = new RavenTimeline(timings, false, true);
        Check(!restored.GazeLocked, "A fresh or restored view inherits no gaze from the preceding round");
    }
}
