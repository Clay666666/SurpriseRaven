using Godot;
using SurpriseRaven.Hooks.Raven;
using static Program;

internal static class BirdWingCases
{
    internal static void Run(int fps)
    {
        foreach (bool flying in new[] { false, true })
        {
            var bird = new RavenBirdMotion(RavenLayout.Perch, 7919);
            var timings = new RavenTimings();
            double dt = 1d / fps;
            if (flying) RavenBirdCuesHooks.Apply(bird, RavenCue.Takeoff, timings);
            else
            {
                for (int i = 0; i < fps * 480 && (bird.IdleAction != RavenIdleAction.WingFlap || bird.Pose.WingSpread < 0.07f); i++)
                    bird.Update(dt);
                Check(bird.IdleAction == RavenIdleAction.WingFlap, $"Seeded idle playback reaches a wing flap at {fps} fps");
            }
            var frames = new List<RavenBirdPose>();
            for (int i = 0; i < fps * (flying ? timings.FlyAway : 1.5); i++)
            {
                bird.Update(dt);
                var p = bird.Pose;
                if ((flying ? p.Flight > 0.94f && MathF.Abs(p.WingFacing) > 0.98f : p.WingSpread > 0.94f) &&
                    MathF.Abs(p.WingDrive) > 0.40f) frames.Add(p);
            }
            float Height(RavenBirdPose p) => flying ? p.Lift : p.PerchWingLift;
            var pairs = from down in frames where down.WingDrive > 0
                        from up in frames where up.WingDrive < 0
                        orderby Math.Abs(Height(down) - Height(up)) + 0.3f * Math.Abs(Height(down))
                        select (down, up);
            Check(frames.Any(p => p.WingDrive > 0) && frames.Any(p => p.WingDrive < 0),
                $"Both powered and recovery strokes were sampled at {fps} fps, flying={flying}");
            var matched = pairs.First();
            Check(Math.Abs(Height(matched.down) - Height(matched.up)) < 0.3f,
                $"The {fps} fps track contains both strokes near the same height");
            var recovery = matched.down;
            recovery.WingDrive = matched.up.WingDrive;
            foreach (bool far in new[] { false, true }) CheckStrokes(matched.down, recovery, far);
        }
        CheckBank();
    }

    private static void CheckStrokes(RavenBirdPose down, RavenBirdPose up, bool far)
    {
        var root = RavenBirdWingRigHooks.PerchRoot(far);
        var power = new RavenBirdWingRigHooks(down, far, root);
        var recovery = new RavenBirdWingRigHooks(up, far, root);
        var body = new Ink();
        RavenBirdArtHooks.PaintBody(new RavenPen(body), down);
        Check(body.Polygons.Any(p => p.Length >= 32 && p.Max(v => v.Y) > 16 && Inside(p, power.Shoulder.Lead)),
            "The wing shoulder is seated inside the painted torso");
        var first = new Ink();
        var second = new Ink();
        RavenBirdWingArtHooks.Paint(new RavenPen(first), power, far);
        RavenBirdWingArtHooks.Paint(new RavenPen(second), recovery, far);
        foreach (var colors in new[] { first.FaceColors, second.FaceColors })
        {
            var featherTones = colors.Where(c => c.R > .10f).ToArray();
            Check(featherTones.Length > 6 && featherTones.All(c => c.B > 1.40f * c.R && c.B > c.G
                && c.B <= RavenBirdArtHooks.Sheen.B), "Both sides of the wing stay in the breast's blue-black plumage palette");
        }
        Check(first.Polygons.Any(p => Inside(p, power.Shoulder.Lead)) &&
            second.Polygons.Any(p => Inside(p, recovery.Shoulder.Lead)), "The painted scapula covers its fixed attachment");
        Check(power.Shoulder.Lead == recovery.Shoulder.Lead && power.Elbow.Lead.DistanceTo(recovery.Elbow.Lead) <
            power.Wrist.Lead.DistanceTo(recovery.Wrist.Lead) && power.Wrist.Lead.DistanceTo(recovery.Wrist.Lead) > 12,
            "At fixed shoulder elevation the wrist lags on the downstroke and tucks on recovery");
        var outer = power.Primary(0);
        var folded = recovery.Primary(0);
        Vector2 Bow(RavenWingBlade blade) => blade.Bend - blade.Base.Lerp(blade.Tip, 0.53f);
        Check(outer.Breadth > folded.Breadth && Bow(outer).DistanceTo(Bow(folded)) > 7 &&
            outer.Tip.DistanceTo(folded.Tip) > 21, "The primaries change camber, spread and projection across the stroke");
        Check(recovery.Underside - power.Underside > 0.35f && first.FaceColors.Except(second.FaceColors).Count() > 5,
            "One stroke exposes a different lit surface on the actual painted coverts");
        float separation = 0;
        Vector2[] a = first.Polygons.SelectMany(p => p).ToArray(), b = second.Polygons.SelectMany(p => p).ToArray();
        for (int i = 0; i < 12; i++)
        {
            var ray = Vector2.FromAngle(i * Mathf.Tau / 12);
            separation = Math.Max(separation, MathF.Abs(a.Max(v => v.Dot(ray)) - b.Max(v => v.Dot(ray))));
        }
        Check(separation > 14, $"The painted silhouettes differ at the same wing height ({separation:F1}px)");
    }

    private static void CheckBank()
    {
        foreach (float facing in new[] { -0.021f, 0f, 0.021f })
        {
            var pose = new RavenBirdPose { Flight = 1, WingFacing = facing, TurnFront = 1 - Math.Abs(facing),
                Lift = 0.08f, WingDrive = 0.75f, Fold = 0.15f };
            var mesh = new Ink();
            float sx = MathF.CopySign(Math.Max(0.02f, Math.Abs(facing)), facing);
            var body = new RavenPen(mesh).With(new Transform2D(0, new Vector2(sx, 1), 0, Vector2.Zero));
            RavenBirdWingArtHooks.Paint(body, pose, true);
            RavenBirdWingArtHooks.Paint(body, pose, false);
            var points = mesh.Polygons.SelectMany(p => p).ToArray();
            float span = points.Max(p => p.X) - points.Min(p => p.X);
            Check(span is > 80 and < 350, $"Banking retains the transverse span across both shoulders ({span:F1}px)");
        }
    }

    private static bool Inside(Vector2[] polygon, Vector2 p)
    {
        bool inside = false;
        for (int i = 0; i < polygon.Length; i++)
        {
            var a = polygon[i];
            var b = polygon[(i + 1) % polygon.Length];
            if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < a.X + (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y)) inside = !inside;
        }
        return inside;
    }

    private sealed class Ink : IRavenPainter
    {
        internal List<Vector2[]> Polygons { get; } = [];
        internal HashSet<Color> FaceColors { get; } = [];
        public void Fill(Vector2[] points, Color color) { Polygons.Add(points); FaceColors.Add(color); }
        public void Shade(Vector2[] points, Color[] colors) { Polygons.Add(points); FaceColors.UnionWith(colors); }
        public void Stroke(Vector2[] points, Color color, float width, bool closed) { }
    }
}
