using Godot;
using SurpriseRaven.Hooks.Raven;
using static Program;

internal static class BirdContactCases
{
    internal static void Run()
    {
        foreach (int fps in new[] { 30, 60, 144 })
        {
            CheckRewardArrival(fps, reduced: false);
            CheckRewardArrival(fps, reduced: true);
        }
        foreach (int fps in new[] { 30, 60, 144 })
        foreach (Vector2? pointer in new Vector2?[] { null, new(530, 240), new(1520, 920) })
        {
            var bird = new RavenBirdMotion(RavenLayout.Perch, 52);
            var timings = new RavenTimings();
            var timeline = new RavenTimeline(timings, swallow: false, gainsLight: true);
            float grabError = float.PositiveInfinity;
            float maxFollowSpeed = 0;
            Vector2? release = null;
            float? carriedDepth = null;
            float previousAlpha = 1;
            int fadingFrames = 0;
            bool stakeSettled = false;
            double dt = 1d / fps;
            if (pointer is { } target && target.X > RavenLayout.Perch.X)
            {
                for (int i = 0; i < 3 * fps; i++) bird.Update(dt, target);
                Check(bird.Facing < 0, "The opposite stance takes off into the same left bank");
            }
            while (!timeline.Finished)
            {
                if (!stakeSettled && timeline.Elapsed + dt + 1e-9 >= timings.OfferFly)
                {
                    bird.SetOfferingGaze(true);
                    stakeSettled = true;
                }
                Vector2 previous = bird.Position;
                Vector2 previousLook = bird.BeakDirection;
                bool airborne = bird.Flying && bird.Visible;
                bird.Update(dt, pointer);
                if (carriedDepth is { } depth)
                {
                    if (Math.Abs(bird.Depth - depth) > .00001f || bird.Alpha > previousAlpha || bird.Alpha < 0)
                        throw new InvalidOperationException($"Held offering changes size or brightens at {timeline.Elapsed + dt:F3}s, {fps} fps");
                    if (bird.Alpha is > .05f and < .95f) fadingFrames++;
                    previousAlpha = bird.Alpha;
                }
                if (bird.Visible && bird.Flying)
                {
                    CheckJoint(bird, timeline.Elapsed + dt, fps);
                    if (airborne)
                    {
                        maxFollowSpeed = Math.Max(maxFollowSpeed, previous.DistanceTo(bird.Position) * fps);
                        if (bird.Alpha > .1f && Math.Abs(previousLook.AngleTo(bird.BeakDirection)) > 18 * dt)
                            throw new InvalidOperationException($"Flight gaze snaps at {timeline.Elapsed + dt:F3}s, {fps} fps");
                    }
                }
                foreach (var cue in timeline.Advance(dt))
                {
                    RavenBirdCuesHooks.Apply(bird, cue, timings);
                    if (cue == RavenCue.Grab)
                    {
                        grabError = bird.CarryPosition.DistanceTo(RavenBirdMotion.OfferingCenter);
                        carriedDepth = bird.Depth;
                        Check(bird.Alpha > .99f, "The offering is fully visible as the bill closes");
                    }
                    if (cue == RavenCue.Gone)
                    {
                        Check(previousAlpha < .01f && fadingFrames > fps / 2, "The carried offering fades progressively into the sky");
                        carriedDepth = null;
                    }
                    if (cue == RavenCue.Drop)
                    {
                        var drawnTip = bird.HeadWorld * RavenBirdArtHooks.BeakTip;
                        release = bird.CarryPosition;
                        Check(release.Value.IsEqualApprox(drawnTip + Vector2.Down * (19 * bird.Depth)),
                            "The released item hangs directly below the drawn tip of the upper bill");
                    }
                }
            }

            Check(grabError < 1, $"Offering meets the gripping bill ({fps} fps, pointer {pointer}, error {grabError:F3}px)");
            Check(maxFollowSpeed <= RavenMotionChecksHooks.MaxSpeed, $"Both wide arcs stay within the flight speed limit ({fps} fps, {maxFollowSpeed:F1}px/s)");
            Check(release.HasValue, "A returning raven released the reward");
            foreach (var homes in new[] { new[] { RavenLayout.Altar }, RavenLayout.Slots })
            for (int i = 0; i < homes.Length; i++)
            {
                var start = RavenRewardDeliveryHooks.Sample(release!.Value, homes[i], 0, i, false);
                var end = RavenRewardDeliveryHooks.Sample(release.Value, homes[i], 1, i, false);
                Check(start.Center.IsEqualApprox(release.Value) && end.Center.IsEqualApprox(homes[i]),
                    "The normal reward or each of the four bonus items travels from the painted bill to its slot");
            }
        }
    }

    private static void CheckRewardArrival(int fps, bool reduced)
    {
        var bird = new RavenBirdMotion(RavenLayout.Perch) { ReducedMotion = reduced };
        var timings = new RavenTimings();
        bird.Away();
        RavenBirdCuesHooks.Apply(bird, RavenCue.ReturnStart, timings);
        float depth = bird.Depth, previousAlpha = bird.Alpha;
        int translucentFrames = 0, firstOpaque = -1;
        Check(bird.Visible && bird.Alpha == 0, "The returning raven starts fully transparent");
        int dropFrame = (int)Math.Ceiling(timings.DropAt * fps);
        for (int tick = 1; tick <= dropFrame; tick++)
        {
            bird.Update(1d / fps);
            if (Math.Abs(bird.Depth - depth) > .0001f || Math.Abs(bird.HeadWorld.X.Length() - depth) > .0001f)
                throw new InvalidOperationException($"The returning raven changes size before the handoff at {fps} fps");
            if (bird.Alpha < previousAlpha || bird.Alpha > 1)
                throw new InvalidOperationException("The return opacity must rise continuously");
            if (bird.Alpha is > .05f and < .95f) translucentFrames++;
            if (firstOpaque < 0 && bird.Alpha >= .9999f) firstOpaque = tick;
            previousAlpha = bird.Alpha;
        }
        Check(translucentFrames > fps / 5 && firstOpaque > 0 && firstOpaque < dropFrame,
            "The raven fades into view over multiple frames and is fully visible before releasing the reward");
    }

    private static void CheckJoint(RavenBirdMotion bird, double time, int fps)
    {
        // Probe inside both filled silhouettes. Touching outlines alone can hide a detached neck at full size.
        Vector2 joint = bird.NeckWorld, x = bird.Transform.X, y = bird.Transform.Y;
        Vector2[] probes = [joint, joint + x, joint - x, joint + y, joint - y];
        var body = new Coverage(probes);
        var head = new Coverage(probes);
        RavenBirdArtHooks.PaintBody(new RavenPen(body).With(bird.Transform), bird.Pose);
        RavenBirdArtHooks.PaintHead(new RavenPen(head).With(bird.HeadWorld), bird.Pose, bird.PupilOffset);
        if (!body.Complete || !head.Complete)
            throw new InvalidOperationException($"Painted neck separates from the breast at {time:F3}s ({fps} fps)");
    }

    private sealed class Coverage(Vector2[] probes) : IRavenPainter
    {
        private readonly bool[] _covered = new bool[probes.Length];
        internal bool Complete => Array.TrueForAll(_covered, hit => hit);

        public void Fill(Vector2[] polygon, Color color) => Include(polygon);
        public void Shade(Vector2[] polygon, Color[] colors) => Include(polygon);
        public void Stroke(Vector2[] points, Color color, float width, bool closed) { }

        private void Include(Vector2[] polygon)
        {
            for (int n = 0; n < probes.Length; n++)
            {
                if (_covered[n]) continue;
                var p = probes[n];
                bool inside = false;
                for (int i = 0, j = polygon.Length - 1; i < polygon.Length; j = i++)
                {
                    var a = polygon[j];
                    var b = polygon[i];
                    if ((a.Y > p.Y) != (b.Y > p.Y) && p.X < (b.X - a.X) * (p.Y - a.Y) / (b.Y - a.Y) + a.X)
                        inside = !inside;
                }
                _covered[n] = inside;
            }
        }
    }
}
