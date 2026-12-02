using Godot;
using SurpriseRaven.Hooks.Raven;
using static Program;

internal static class BirdMarchCases
{
    internal static void Run(int fps)
    {
        BirdLegRigCases.OtherGestures(fps);
        foreach (bool reduced in new[] { false, true })
        foreach (int startSide in new[] { 1, -1 }) Walk(fps, startSide, reduced);
        foreach (float stopAt in new[] { .10f, .24f, .50f, .79f, 1.18f, 1.36f, 1.52f, 1.83f, 2.15f, 2.40f }) Interrupt(fps, stopAt);
    }

    private static RavenBirdMotion Start(int fps, int side, bool reduced, out Vector2 pointer, BirdLegRigCases? audit = null)
    {
        var bird = new RavenBirdMotion(RavenLayout.Perch, 7919);
        pointer = bird.FootPivot + new Vector2(-420 * side, -90);
        // The second starting side is reached by an ordinary pointer-driven turn.
        for (int i = 0; i < 3 * fps; i++) { bird.Update(1d / fps, pointer); audit?.Observe(bird); }
        Check(bird.Facing == side, "Starting stance is reached through the normal attention path");
        bird.ReducedMotion = reduced;
        for (int i = 0; i < 240 * fps && bird.IdleAction != RavenIdleAction.March; i++)
        { bird.Update(1d / fps, pointer); audit?.Observe(bird); }
        Check(bird.Pose.March.Axis == side && bird.IdleAction == RavenIdleAction.March, "March is selected naturally in either stance");
        return bird;
    }

    private static void Walk(int fps, int side, bool reduced)
    {
        var audit = new BirdLegRigCases(fps);
        var bird = Start(fps, side, reduced, out var pointer, audit);
        var cap = bird.FootPivot;
        int frames = 0, straightKicks = 0, supportFrames = 0;
        bool wasA = false, wasB = false, returnGaze = false, faceSeen = false;
        float farthest = 0, highest = 0;
        List<PaintedFoot>[] steps = [[], [], [], []];
        var previousTip = bird.BeakPosition - bird.NeckWorld;
        Vector2? prevA = null, prevB = null;
        while (bird.IdleAction == RavenIdleAction.March)
        {
            var pose = bird.Pose;
            var m = pose.March;
            audit.Observe(bird);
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
            }
            wasA = raisedA;
            wasB = raisedB;
            float t = (float)frames / fps;
            int stride = t < 1.06f ? (int)(t / .53f) : t >= 1.60f && t < 2.66f ? 2 + (int)((t - 1.60f) / .53f) : -1;
            if (stride is >= 0 and < 4)
            {
                bool firstLeg = stride % 2 == 0;
                var painted = ReadFoot(bird, firstLeg == (m.Turn < .5f));
                steps[stride].Add(painted);
                if ((firstLeg ? m.KickA : m.KickB) >= (reduced ? .22f : .60f)) painted.CheckFlex(fps);
            }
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
        foreach (var step in steps) CheckPeak(step, fps, reduced);
        Check(Math.Abs(farthest - (reduced ? 8 : 12)) < .03f && (reduced ? highest is > 4 and < 8 : highest > 14),
            "The march covers two visible steps with reduced kick height and reach when requested");
        Check(faceSeen && returnGaze && bird.Facing == -side && !bird.Pose.March.Active && bird.FootPivot.DistanceTo(cap) < .02f,
            "March follows its new heading and finishes on the original spot facing back");
        for (int i = 0; i < fps; i++) { bird.Update(1d / fps, pointer); audit.Observe(bird); }
        Check(!bird.Turning && bird.Facing == -side && bird.BeakDirection.Dot((pointer - bird.NeckWorld).Normalized()) > .995f,
            "The pointer regains the bill while the body preserves its return stance through the turn dwell");
        bird.Anticipate(.45);
        for (int i = 0; i < fps * .3; i++) { bird.Update(1d / fps, pointer); audit.Observe(bird); }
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

    internal readonly record struct PaintedFoot(Vector2 Hip, Vector2 Hock, Vector2 Ankle, Vector2 Pad, Vector2 Toe, Vector2 Nail)
    {
        internal void CheckFlex(int fps)
        {
            var shin = Ankle - Hock;
            var sole = Toe - Ankle;
            if (Math.Abs(shin.Normalized().Dot(sole.Normalized())) > .002f || sole.Length() < 10 || shin.Length() < 6)
                throw new InvalidOperationException($"Painted sole must form a right angle with the lower leg at {fps} fps");
        }
    }

    internal static PaintedFoot ReadFoot(RavenBirdMotion bird, bool near)
    {
        var ink = new Strokes();
        RavenBirdGripArtHooks.Paint(new RavenPen(ink).With(bird.Transform), bird.Pose, near);
        var leg = ink.Lines.First(p => p.Length == 4);
        var toe = ink.Lines.First(p => p.Length == 3);
        var nail = ink.Lines.First(p => p.Length == 2);
        if (toe[0].DistanceTo(leg[2]) > .002f || nail[0].DistanceTo(toe[^1]) > .002f)
            throw new InvalidOperationException("The painted sole and claw must connect to the actual ankle");
        return new(leg[0], leg[1], leg[2], leg[3], toe[^1], nail[^1]);
    }

    private static void CheckPeak(List<PaintedFoot> step, int fps, bool reduced)
    {
        // Locate the hold from the tip as actually painted in world coordinates.
        var peak = step.MinBy(p => p.Toe.Y);
        bool AtPeak(PaintedFoot p) => p.Toe.DistanceTo(peak.Toe) < .003f && p.Pad.DistanceTo(peak.Pad) < .003f
            && p.Ankle.DistanceTo(peak.Ankle) < .003f && p.Nail.DistanceTo(peak.Nail) < .003f;
        int first = step.FindIndex(AtPeak), last = step.FindLastIndex(AtPeak);
        Check(first > 0 && last < step.Count - 1 && step.GetRange(first, last - first + 1).All(AtPeak)
            && Math.Abs((last - first + 1d) / fps - .12) <= 1d / fps + .004,
            "The whole painted foot holds at its highest point for 0.12s without sliding in either axis");
        var shaft = peak.Ankle - peak.Hip;
        Check(reduced || Math.Abs(shaft.X) > 17 && Math.Abs(shaft.Normalized().Cross(peak.Hock - peak.Hip)) < 1.85f,
            "The normal kick still extends the leg forward from the hip");
        Check(step[0].Toe.Y - peak.Toe.Y > (reduced ? 7 : 17) && step[^1].Toe.Y - peak.Toe.Y > (reduced ? 7 : 17),
            "The foot rises visibly to the hold and comes down onto the perch");
        Check(step.Zip(step.Skip(1), (a, b) => a.Toe.DistanceTo(b.Toe)).Max() < 900f / fps,
            "The outstretched toe remains continuous entering and leaving the held pose");
    }

    private static void Interrupt(int fps, float stopAt)
    {
        foreach (int side in new[] { 1, -1 })
        foreach (bool reduced in new[] { false, true })
        foreach (bool offering in new[] { false, true })
        {
            var bird = Start(fps, side, reduced, out var pointer);
            var audit = new BirdLegRigCases(fps);
            var cap = bird.FootPivot;
            for (int i = 0; i < fps * stopAt; i++) { bird.Update(1d / fps, pointer); audit.Observe(bird); }
            var before = bird.FootPivot;
            if (offering) { bird.SetOfferingGaze(true); bird.Anticipate(.45); }
            else pointer += Vector2.Right * 24;
            bird.Update(1d / fps, pointer);
            audit.Observe(bird);
            Check(bird.IdleAction == RavenIdleAction.None && bird.Pose.March.Active && before.DistanceTo(bird.FootPivot) < 2,
                "Moving the pointer or starting an offering interrupts without snapping the torso");
            if (offering && stopAt > 2 && !reduced)
            {
                var position = bird.Position;
                RavenBirdCuesHooks.Apply(bird, RavenCue.Takeoff, new RavenTimings());
                Check(bird.Flying && !bird.Pose.March.Active && position.DistanceTo(bird.Position) < .02f,
                    "Takeoff continues directly from the interrupted march");
            }
            else
            {
                for (int i = 0; i < fps * .65; i++) { bird.Update(1d / fps, pointer); audit.Observe(bird); }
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
