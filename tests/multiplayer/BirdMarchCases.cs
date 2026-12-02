using Godot;
using SurpriseRaven.Hooks.Raven;
using static Program;

internal static class BirdMarchCases
{
    internal static void Run(int fps)
    {
        foreach (bool reduced in new[] { false, true })
        foreach (int startSide in new[] { 1, -1 }) Walk(fps, startSide, reduced);
        foreach (float stopAt in new[] { .24f, 1.36f, 2.15f }) Interrupt(fps, stopAt);
    }

    private static RavenBirdMotion Start(int fps, int side, bool reduced, out Vector2 pointer)
    {
        var bird = new RavenBirdMotion(RavenLayout.Perch, 7919);
        pointer = bird.FootPivot + new Vector2(-420 * side, -90);
        // The second starting side is reached by an ordinary pointer-driven turn.
        for (int i = 0; i < 3 * fps; i++) bird.Update(1d / fps, pointer);
        Check(bird.Facing == side, "Starting stance is reached through the normal attention path");
        bird.ReducedMotion = reduced;
        for (int i = 0; i < 240 * fps && bird.IdleAction != RavenIdleAction.March; i++) bird.Update(1d / fps, pointer);
        Check(bird.Pose.March.Axis == side && bird.IdleAction == RavenIdleAction.March, "March is selected naturally in either stance");
        return bird;
    }

    private static void Walk(int fps, int side, bool reduced)
    {
        var bird = Start(fps, side, reduced, out var pointer);
        var cap = bird.FootPivot;
        int frames = 0, straightKicks = 0, supportFrames = 0;
        bool wasA = false, wasB = false, returnGaze = false, faceSeen = false;
        float farthest = 0, highest = 0;
        var previousTip = bird.BeakPosition - bird.NeckWorld;
        Vector2? prevA = null, prevB = null;
        while (bird.IdleAction == RavenIdleAction.March)
        {
            var pose = bird.Pose;
            var m = pose.March;
            var grip = bird.Transform * pose.GripToBody;
            var a = grip * m.A;
            var b = grip * m.B;
            if (bird.Flying || (m.KickA > .0001f && m.KickB > .0001f) || !bird.Transform.IsFinite()
                || Math.Abs(bird.FootPivot.Y - cap.Y) > .02f) throw new InvalidOperationException("March lost its support");
            farthest = Math.Max(farthest, (cap.X - bird.FootPivot.X) * side);
            TestSupport(a, m.KickA, ref prevA);
            TestSupport(b, m.KickB, ref prevB);
            if (m.Turn is > 0 and < 1) supportFrames++;
            bool raisedA = m.KickA > (reduced ? .33f : .93f), raisedB = m.KickB > (reduced ? .33f : .93f);
            if (raisedA && !wasA || raisedB && !wasB)
            {
                straightKicks++;
                if (raisedA != (straightKicks % 2 == 1)) throw new InvalidOperationException("The same leg led two consecutive steps");
                var pad = raisedA ? a : b;
                highest = Math.Max(highest, cap.Y - pad.Y);
                if (!reduced) CheckPaintedLeg(bird, (raisedA == (m.Turn < .5f)), pad);
            }
            wasA = raisedA;
            wasB = raisedB;
            float t = (float)frames / fps;
            if (t is > 1.80f and < 2.35f && bird.BeakDirection.X * side > .9f) returnGaze = true;
            var tip = bird.BeakPosition - bird.NeckWorld;
            if (m.Turn is > 0 and < 1)
            {
                if (Math.Abs(tip.Y + 10) > 2.1f || previousTip.DistanceTo(tip) > 770f / fps)
                    throw new InvalidOperationException("The projected bill snapped or tilted while pivoting");
                if (Math.Abs(bird.Facing) < .20f)
                {
                    var face = new Strokes();
                    RavenBirdArtHooks.PaintHead(new RavenPen(face).With(bird.HeadWorld), pose, Vector2.Zero);
                    if (Math.Abs(tip.X) > 16 || face.Eyes.Count != 2 || Math.Abs(face.Eyes[0].X - face.Eyes[1].X) < 22)
                        throw new InvalidOperationException("The front view must show a shortened bill centered between two eyes");
                    faceSeen = true;
                }
            }
            previousTip = tip;
            bird.Perch();
            if (bird.Pose.March != m) throw new InvalidOperationException("A ready snapshot restarted the march");
            bird.Update(1d / fps, pointer);
            frames++;
        }
        Check(straightKicks == 4 && supportFrames > .45f * fps && Math.Abs(frames / (double)fps - 2.66) <= 1d / fps + .001,
            "Four alternating steps at the prescribed cadence bracket a planted half turn");
        Check(Math.Abs(farthest - (reduced ? 12 : 22)) < .03f && (reduced ? highest is > 4 and < 8 : highest > 14),
            "The march covers two visible steps with reduced kick height and reach when requested");
        Check(faceSeen && returnGaze && bird.Facing == -side && !bird.Pose.March.Active && bird.FootPivot.DistanceTo(cap) < .02f,
            "March follows its new heading and finishes on the original spot facing back");
        for (int i = 0; i < fps; i++) bird.Update(1d / fps, pointer);
        Check(!bird.Turning && bird.Facing == -side && bird.BeakDirection.Dot((pointer - bird.NeckWorld).Normalized()) > .995f,
            "The pointer regains the bill while the body preserves its return stance through the turn dwell");
        bird.Anticipate(.45);
        for (int i = 0; i < fps * .3; i++) bird.Update(1d / fps, pointer);
        Check(bird.Facing == -side && Math.Abs(bird.Scale.X) > .98f,
            "Offering anticipation keeps the returned stance upright before the takeoff cue");

        void TestSupport(Vector2 pad, float kick, ref Vector2? last)
        {
            if (kick > .0001f) { last = null; return; }
            if (Math.Abs(pad.X - cap.X) > 33 || pad.Y < cap.Y - 2.02f || pad.Y > cap.Y + .02f ||
                last is { } planted && planted.DistanceTo(pad) > .025f)
                throw new InvalidOperationException($"Grounded claw moved on the perch at frame {frames}, {fps} fps");
            last = pad;
        }
    }

    private static void CheckPaintedLeg(RavenBirdMotion bird, bool near, Vector2 pad)
    {
        var ink = new Strokes();
        RavenBirdGripArtHooks.Paint(new RavenPen(ink).With(bird.Transform), bird.Pose, near);
        var leg = ink.Lines.First(p => p.Length == 4);
        var shaft = pad - leg[0];
        Check(pad.DistanceTo(leg[^1]) < .02f && Math.Abs(shaft.X) > 17 &&
            Math.Abs(shaft.Normalized().Cross(leg[1] - leg[0])) < 1.2f,
            "The painted kick projects forward with a straight hock and reaches the sampled pad");
        var toe = ink.Lines.First(p => p.Length == 3);
        Check(Math.Abs(toe[^1].X - pad.X) > 11 && toe[^1].Y >= pad.Y && toe[^1].Y < pad.Y + 4,
            "The foretoes extend almost horizontally with the claw tips down");
    }

    private static void Interrupt(int fps, float stopAt)
    {
        foreach (bool offering in new[] { false, true })
        {
            var bird = Start(fps, 1, false, out var pointer);
            var cap = bird.FootPivot;
            for (int i = 0; i < fps * stopAt; i++) bird.Update(1d / fps, pointer);
            var before = bird.FootPivot;
            if (offering) { bird.SetOfferingGaze(true); bird.Anticipate(.45); }
            else pointer += Vector2.Right * 24;
            bird.Update(1d / fps, pointer);
            Check(bird.IdleAction == RavenIdleAction.None && bird.Pose.March.Active && before.DistanceTo(bird.FootPivot) < 2,
                "Moving the pointer or starting an offering interrupts without snapping the torso");
            if (offering && stopAt > 2)
            {
                var position = bird.Position;
                RavenBirdCuesHooks.Apply(bird, RavenCue.Takeoff, new RavenTimings());
                Check(bird.Flying && !bird.Pose.March.Active && position.DistanceTo(bird.Position) < .02f,
                    "Takeoff continues directly from the interrupted march");
            }
            else
            {
                for (int i = 0; i < fps * .65; i++) bird.Update(1d / fps, pointer);
                Check(!bird.Pose.March.Active && bird.FootPivot.DistanceTo(cap) < .02f, "Both claws settle after the interruption");
            }
            bird.ResetToPerch();
            Check(!bird.Pose.March.Active && !bird.Flying && bird.Facing == 1 && bird.FootPivot.DistanceTo(cap) < .02f,
                "Explicit snapshot replacement immediately restores the default stance");
        }
        var snapshot = Start(fps, -1, false, out var target);
        for (int i = 0; i < fps * stopAt; i++) snapshot.Update(1d / fps, target);
        snapshot.ResetToPerch();
        snapshot.Update(1d / fps);
        Check(!snapshot.Pose.March.Active && snapshot.IdleAction == RavenIdleAction.None && snapshot.Facing == 1
            && snapshot.FootPivot.DistanceTo(snapshot.PerchPoint + RavenBirdArtHooks.Feet) < .02f,
            "Replacing a live march with a fresh snapshot clears stride, offset, and recovery");
    }

    private sealed class Strokes : IRavenPainter
    {
        internal List<Vector2[]> Lines { get; } = [];
        internal List<Vector2> Eyes { get; } = [];
        public void Fill(Vector2[] points, Color color)
        {
            if (Math.Abs(color.R - .69f) < .001f && Math.Abs(color.G - .42f) < .001f && color.A > .9f)
                Eyes.Add(points.Aggregate(Vector2.Zero, (sum,p) => sum + p) / points.Length);
        }
        public void Shade(Vector2[] points, Color[] colors) { }
        public void Stroke(Vector2[] points, Color color, float width, bool closed) => Lines.Add(points);
    }
}
