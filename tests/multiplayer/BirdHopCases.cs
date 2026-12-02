using Godot;
using SurpriseRaven.Hooks.Raven;
using static Program;

internal static class BirdHopCases
{
    internal static void Run(int fps)
    {
        double dt = 1d / fps;
        foreach (bool reduced in new[] { false, true })
        foreach (int side in new[] { -1, 1 })
        {
            var pointer = RavenLayout.Perch + new Vector2(310 * side, 10);
            var bird = new RavenBirdMotion(RavenLayout.Perch, 7919) { ReducedMotion = reduced };
            SeekHop();
            int lifts = 0, landings = 0;
            bool airborne = false;
            float[] peaks = [0, 0];
            int frames = 0, openings = 0;
            float peakElevationGain = 0, peakElevation = 0;
            List<float> jawAngles = [];
            RavenBirdPose peakJawPose = default;
            bool jawOpen = false;
            while (bird.IdleAction == RavenIdleAction.DoubleHopStretch)
            {
                frames++;
                jawAngles.Add(RavenBirdArtHooks.JawAngle(bird.Pose));
                if (jawAngles[^1] > RavenBirdArtHooks.JawAngle(peakJawPose)) peakJawPose = bird.Pose;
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
                if (bird.Pose.HeadStretch > 0 || bird.Pose.Beak > 0)
                {
                    if (landings != 2 || airborne) throw new InvalidOperationException("The neck and bill stretch only after regripping");
                    var target = (pointer - bird.NeckWorld).Normalized();
                    float elevation = Mathf.Asin(-bird.BeakDirection.Y);
                    float elevationGain = elevation - Mathf.Asin(-target.Y);
                    if (Math.Sign(bird.BeakDirection.X) != side || bird.Pose.HeadStretch > .05f && elevationGain < -.005f)
                        throw new InvalidOperationException($"The bill must rise on its current side (side {side}, gain {elevationGain:F3}, {fps} fps)");
                    peakElevationGain = Math.Max(peakElevationGain, elevationGain);
                    peakElevation = Math.Max(peakElevation, elevation);
                }
                if (!jawOpen && bird.Pose.Beak > .03f) openings++;
                jawOpen = bird.Pose.Beak > .03f;
                bird.Update(dt, pointer);
            }
            Check(Math.Abs(frames * dt - 1.15) <= dt + .001, "Two hops, the open-bill hold and recovery finish in 1.15s");
            Check(lifts == 2 && landings == 2 && (reduced
                ? peaks[0] is > 4.2f and < 4.5f && peaks[1] is > 3.3f and < 3.6f
                : peaks[0] is > 33f and <= 34.01f && peaks[1] is > 26f and <= 27.01f),
                "The two hop peaks reach 34 and 27 design pixels, with small reduced-motion arcs");
            float peak = jawAngles.Max();
            float drawn = MandibleAxis(default).AngleTo(MandibleAxis(peakJawPose));
            Check(Math.Abs(drawn + peak) < .001f, "The painted contour of the lower mandible reaches the measured opening angle");
            int full = jawAngles.FindIndex(angle => peak - angle < .00001f);
            int closes = jawAngles.FindIndex(full, angle => peak - angle >= .00001f);
            Check(closes > full && Math.Abs((closes - full) * dt - .32) <= dt + .001,
                "The painted lower mandible holds its maximum angle for 0.32s before closing");
            Check(openings == 1 && (reduced ? Mathf.RadToDeg(peak) is > 10 and < 12 : Mathf.RadToDeg(peak) is > 49 and < 51)
                && peakElevationGain > (reduced ? .09f : .73f)
                && (reduced || Mathf.RadToDeg(peakElevation) is > 41 and < 43),
                "Both headings lift the bill and open the jaw once with a stationary pointer");
            bird.Update(dt, pointer);
            Check(bird.Pose.Beak == 0 && bird.BeakDirection.Dot((pointer - bird.NeckWorld).Normalized()) > 0.998f,
                "The bill closes and finishes on the pointer");
            SeekHop();
            for (int i = 0; i < fps && bird.HopHeight < peaks[0] * 0.7f; i++) bird.Update(dt, pointer);
            float before = bird.HopHeight;
            Check(before >= peaks[0] * 0.7f, "Interrupt during the first arc");
            bird.Anticipate(0.7);
            bird.Update(dt, pointer);
            Check(bird.IdleAction == RavenIdleAction.None && bird.HopHeight > before * 0.6f, "An offering interrupts without teleporting to the cap");
            for (int i = 0; i < fps; i++) bird.Update(dt, pointer);
            Check(bird.HopHeight == 0 && bird.Pose.HeadStretch == 0 && bird.Pose.Beak == 0, "The interrupted hop lands with a closed bill");

            void SeekHop()
            {
                for (int i = 0; i < 360 * fps && bird.IdleAction != RavenIdleAction.DoubleHopStretch; i++) bird.Update(dt, pointer);
                Check(bird.IdleAction == RavenIdleAction.DoubleHopStretch, "The random idle pool includes the double hop");
            }
        }
    }

    private static Vector2 MandibleAxis(RavenBirdPose pose)
    {
        var painter = new Mandible();
        RavenBirdArtHooks.PaintHead(new RavenPen(painter), pose, Vector2.Zero);
        if (painter.Axis.IsZeroApprox()) throw new InvalidOperationException("No lower mandible outline was painted");
        return painter.Axis;
    }

    private sealed class Mandible : IRavenPainter
    {
        internal Vector2 Axis { get; private set; }
        public void Fill(Vector2[] points, Color color) { }
        public void Shade(Vector2[] points, Color[] colors) { }
        public void Stroke(Vector2[] points, Color color, float width, bool closed)
        {
            if (closed && points.Length == 8 && Math.Abs(width - 2.3f) < .001f) Axis = points[3] - points[0];
        }
    }
}
