using Godot;
using SurpriseRaven.Hooks.Raven;
using static Program;

internal static class BirdHopCases
{
    internal static void Run(int fps)
    {
        double dt = 1d / fps;
        var pointer = RavenLayout.Perch + new Vector2(-310, -50);
        foreach (bool reduced in new[] { false, true })
        {
            var bird = new RavenBirdMotion(RavenLayout.Perch, 7919) { ReducedMotion = reduced };
            SeekHop();
            int lifts = 0, landings = 0;
            bool airborne = false;
            float[] peaks = [0, 0];
            float minShake = 0, maxShake = 0, maxVisibleSwing = 0;
            while (bird.IdleAction == RavenIdleAction.DoubleHopShake)
            {
                if (bird.HopHeight > 0.001f)
                {
                    if (!airborne) lifts++;
                    if (lifts > 2 || bird.Flying || bird.Pose.FootLift <= 0 || bird.Pose.FarFootLift <= 0)
                        throw new InvalidOperationException("Both claws must tuck on each of the two hops");
                    peaks[lifts-1] = Math.Max(peaks[lifts-1], bird.HopHeight);
                    bird.Perch(); // an existing ready-state snapshot can arrive mid-hop
                }
                else if (airborne)
                {
                    landings++;
                    Check(bird.Pose.FootLift < 0.001f && bird.Pose.FarFootLift < 0.001f, "Both feet regrip on landing");
                }
                airborne = bird.HopHeight > 0.001f;
                float expectedY = RavenLayout.Perch.Y + RavenBirdArtHooks.Feet.Y - bird.HopHeight;
                var grip = bird.Transform * bird.Pose.GripToBody;
                if (Math.Abs(grip.Origin.Y - expectedY) > 0.02f || Math.Abs(bird.FootPivot.Y - expectedY) > 0.02f)
                    throw new InvalidOperationException("The body and claw rig must follow the same arc");
                if (bird.IdleShakeAngle != 0)
                {
                    if (landings != 2 || airborne) throw new InvalidOperationException("Head shake began before second landing");
                    minShake = Math.Min(minShake, bird.IdleShakeAngle);
                    maxShake = Math.Max(maxShake, bird.IdleShakeAngle);
                    float swing = Mathf.Abs((pointer - bird.NeckWorld).AngleTo(bird.BeakPosition - bird.NeckWorld));
                    maxVisibleSwing = Math.Max(maxVisibleSwing, swing);
                }
                bird.Update(dt, pointer);
            }
            Check(lifts == 2 && landings == 2 && peaks[0] > peaks[1] &&
                (reduced ? peaks[0] is > 3 and < 5 : peaks[0] > 23), "Two distinct jump arcs respect reduced motion");
            Check(minShake < -0.01f && maxShake > 0.01f && maxVisibleSwing > (reduced ? 0.01f : 0.09f),
                "The head swings both ways with the pointer held still");
            bird.Update(dt, pointer);
            Check(bird.BeakDirection.Dot((pointer - bird.NeckWorld).Normalized()) > 0.998f, "The shake settles back on the pointer");
            SeekHop();
            for (int i = 0; i < fps && bird.HopHeight < peaks[0] * 0.7f; i++) bird.Update(dt, pointer);
            float before = bird.HopHeight;
            Check(before >= peaks[0] * 0.7f, "Interrupt during the first arc");
            bird.Anticipate(0.7);
            bird.Update(dt, pointer);
            Check(bird.IdleAction == RavenIdleAction.None && bird.HopHeight > before * 0.6f, "An offering interrupts without teleporting to the cap");
            for (int i = 0; i < fps; i++) bird.Update(dt, pointer);
            Check(bird.HopHeight == 0 && bird.IdleShakeAngle == 0, "The interrupted hop lands without a second jump or shake");

            void SeekHop()
            {
                for (int i = 0; i < 360 * fps && bird.IdleAction != RavenIdleAction.DoubleHopShake; i++) bird.Update(dt, pointer);
                Check(bird.IdleAction == RavenIdleAction.DoubleHopShake, "The random idle pool includes the double hop");
            }
        }
    }
}
