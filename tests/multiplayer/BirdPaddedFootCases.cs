using Godot;
using SurpriseRaven.Hooks.Raven;
using static Program;
using static BirdFootMesh;

internal static class BirdPaddedFootCases
{
    internal static void Run(int fps)
    {
        Flights(fps);
        foreach (int side in new[] { -1, 1 })
        foreach (bool reduced in new[] { false, true })
        {
            var bird = new RavenBirdMotion(RavenLayout.Perch, 7919);
            var pointer = bird.FootPivot + new Vector2(side * 420, -80);
            for (int i = 0; i < fps * 3; i++) bird.Update(1d / fps, pointer);
            bird.ReducedMotion = reduced;
            var standing = Dimensions(bird, true);
            // The selected B drawing measured 26.48 design px² and 7.27 × 4.64
            // on the standing near foot. The approved revision enlarges that pad.
            Check(standing.Area > 35 && standing.Length > 8.2f && standing.Width > 5.1f && standing.Curve > .6f
                && !standing.Joined,
                "The standing bird wears a visibly larger filled pad than the selected B sketch");
            for (int i = 0; i < fps * 240 && bird.IdleAction != RavenIdleAction.March; i++) bird.Update(1d / fps, pointer);
            Check(bird.IdleAction == RavenIdleAction.March, "The selected foot is inspected on a natural marching cycle");
            int flat = 0;
            bool wasFlat = false;
            while (bird.IdleAction == RavenIdleAction.March)
            {
                var m = bird.Pose.March;
                bool near = m.NearKick > m.FarKick;
                bool peak = Math.Max(m.NearKick, m.FarKick) >= (reduced ? .35999f : .99999f);
                if (peak && !wasFlat)
                {
                    var sole = Dimensions(bird, near);
                    Check(sole.Width >= 5 && sole.RootFan > 2 && sole.RootDepth < 1.0f
                        && sole.Length > 7 && sole.Area > .6f * sole.Length * sole.Width && sole.Curve < .15f && sole.Joined,
                        "The raised foot presents a solid palm joining three spread, coplanar foretoe roots");
                    Check(Math.Abs(sole.Angle - 90) < .15f, "The raised palm's actual longest toe is square to the painted shin");
                    flat++;
                }
                wasFlat = peak;
                bird.Update(1d / fps, pointer);
            }
            Check(flat == 4, "All four kicks present the full pad, on both stances and with reduced motion");
            var rested = Dimensions(bird, true);
            Check(Math.Abs(standing.Area - rested.Area) < .12f && Math.Abs(standing.RootFan - rested.RootFan) < .05f,
                "The returned foot closes back into the original planted B silhouette");
            if (reduced)
            {
                float returnedSide = bird.Facing;
                RavenBirdCuesHooks.Apply(bird, RavenCue.Takeoff, new RavenTimings());
                for (int i = 0; i < .44 * fps; i++)
                {
                    bird.Update(1d / fps, pointer);
                    if (bird.Facing != returnedSide || WholeBody(bird).Read().Surface.Palm.Length != 32)
                        throw new InvalidOperationException("Fading from the march's final stance changed sides or lost the foot mesh");
                }
                bird.ResetToPerch();
                Check(bird.Facing == 1 && bird.Alpha == 1, "Explicit snapshot replacement restores the original stance after the fade");
            }
        }
    }

    private static void Flights(int fps)
    {
        var timings = new RavenTimings();
        foreach (bool reduced in new[] { false, true })
        foreach (int side in new[] { -1, 1 })
        {
            var bird = new RavenBirdMotion(RavenLayout.Perch, 7919);
            var pointer = bird.FootPivot + new Vector2(side * 420, -80);
            for (int i = 0; i < fps * 3; i++) bird.Update(1d / fps, pointer);
            bird.ReducedMotion = reduced;
            float stance = bird.Facing;
            float standing = Sample();
            foreach (var route in new[] { RavenCue.Takeoff, RavenCue.ReturnStart })
            {
                if (route == RavenCue.ReturnStart) RavenBirdCuesHooks.Apply(bird, RavenCue.Gone, timings);
                RavenBirdCuesHooks.Apply(bird, route, timings);
                double seconds = route == RavenCue.Takeoff ? timings.FlyAway : timings.ReturnFly + .65;
                float first = Sample(), previous = first, shortest = first;
                for (int i = 0; i < fps * seconds; i++)
                {
                    bird.Update(1d / fps, pointer);
                    if (reduced && (bird.Facing != stance || Math.Abs(bird.Pose.GripToBody.Determinant()) < .9f))
                        throw new InvalidOperationException("Reduced travel must fade in place in the actual stance with a rigid grip");
                    float toe = Sample();
                    if (Math.Abs(toe - previous) > 190f / fps)
                        throw new InvalidOperationException($"The projected foot popped between tucked and open poses: {previous:F2} to {toe:F2} at {fps} fps");
                    shortest = Math.Min(shortest, toe);
                    previous = toe;
                }
                if (reduced)
                    Check(Math.Abs(shortest - standing) < .25f, "Reduced travel leaves both painted feet on the lamp");
                else
                {
                    Check(shortest < standing * .72f, "The selected B toes tuck against the bird in flight");
                    if (route == RavenCue.ReturnStart)
                        Check(Math.Abs(previous - standing) < .3f, "The landing flare reopens the toes and settles into their original span");
                }
            }
            bird.ResetToPerch();
            Check(bird.Facing == 1 && !bird.Flying && bird.Visible, "Explicit view replacement clears the retained fade stance");
            float Sample()
            {
                var body = WholeBody(bird);
                if (body.Count != 2) throw new InvalidOperationException("Each flight/perch pose must paint two solid legs");
                float near = 0;
                for (int idx = 0; idx < 2; idx++)
                {
                    var leg = body.Read(idx);
                    var foot = leg.Surface;
                    if (Math.Abs(leg.Hip.DistanceTo(leg.Hock) - 11.75f) > .001f
                        || Math.Abs(leg.Hock.DistanceTo(leg.Ankle) - 14.25f) > .001f || Area(foot.Palm) < 9f)
                        throw new InvalidOperationException($"Flight {bird.Pose.Flight:F3}, legs {bird.Pose.Legs:F3}, foot {idx}, side {side}: painted upper/lower {leg.Hip.DistanceTo(leg.Hock):F3}/{leg.Hock.DistanceTo(leg.Ankle):F3}, palm area {Area(foot.Palm):F3}");
                    if (idx == 1) near = leg.Toe.DistanceTo(leg.Ankle);
                }
                return near;
            }
        }
    }

    private readonly record struct Sole(float Area, float Length, float Width, float RootFan, float RootDepth, float Angle,
        float Curve, bool Joined);

    private static Sole Dimensions(RavenBirdMotion bird, bool near)
    {
        var ink = OnPerch(bird, near);
        var leg = ink.Read();
        var surface = leg.Surface;
        var forward = (leg.Toe - leg.Ankle).Normalized();
        var across = new Vector2(-forward.Y, forward.X);
        var roots = new[] { DigitRoot(surface.Digits[0]), DigitRoot(surface.Digits[2]), DigitRoot(surface.Digits[3]) };
        float curve = 0;
        for (int i = 0; i < 4; i++)
        {
            var digit = surface.Digits[i];
            var claw = surface.Claws[i];
            if (Area(digit) < 5 || Area(claw) < 2 || claw.Min(p => p.DistanceTo(DigitTip(digit))) > 2.9f)
                throw new InvalidOperationException("Every padded toe must end in its own filled short hooked claw");
            float toeReach = (DigitTip(digit) - leg.Ankle).Dot(forward);
            if (i == 1 ? toeReach >= -2 : toeReach <= 2)
                throw new InvalidOperationException("The three forward toes and opposing rear claw must be visible in the foot silhouette");
            if (i != 1)
            {
                var root = DigitRoot(digit);
                curve = Math.Max(curve, Math.Abs((DigitJoint(digit, 2) - root).Cross((DigitTip(digit) - root).Normalized())));
            }
        }
        float angle = Mathf.RadToDeg(Math.Abs((leg.Ankle - leg.Hock).AngleTo(forward)));
        bool joined = surface.Forepad is { } plate && Area(plate) > Area(surface.Palm) && roots.All(root => Inside(root, plate));
        return new(Area(surface.Palm), Span(surface.Palm, forward), Span(surface.Palm, across),
            Span(roots, across), Span(roots, forward), angle, curve, joined);
    }

    private static bool Inside(Vector2 point, Vector2[] rim)
    {
        bool inside = false;
        for (int i = 0; i < rim.Length; i++)
        {
            var a = rim[i];
            var b = rim[(i + 1) % rim.Length];
            if ((a.Y > point.Y) != (b.Y > point.Y) && point.X < a.X + (point.Y - a.Y) * (b.X - a.X) / (b.Y - a.Y))
                inside = !inside;
        }
        return inside;
    }
}
