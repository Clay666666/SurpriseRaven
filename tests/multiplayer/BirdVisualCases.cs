using Godot;
using SurpriseRaven.Hooks.Raven;
using static Program;

internal static class BirdVisualCases
{
    internal static void Run()
    {
        foreach (int fps in new[] { 30, 60, 144 })
        {
            TestAttention(fps);
            TestFlight(fps);
            TestInterruptedTurn(fps);
            BirdCircleCases.Run(fps);
            BirdHopCases.Run(fps);
            BirdPerchCases.Run(fps);
        }
        TestNewRound();
        TestEyeEnvelope();
        TestIdle();
    }

    private static void TestAttention(int fps)
    {
        double dt = 1.0 / fps;
        var bird = new RavenBirdMotion(RavenLayout.Perch, 123);
        Vector2 front = RavenLayout.Perch + new Vector2(-350, -190);
        Vector2 behind = RavenLayout.Perch + new Vector2(450, -130);
        void Watch(double duration, Vector2? point)
        {
            for (int i = 0; i < (int)Math.Round(duration * fps); i++) bird.Update(dt, point);
        }
        var rest = bird.BeakDirection;
        bird.Update(dt, front);
        Check(bird.PupilOffset.LengthSquared() > 0 && bird.BeakDirection.Dot(rest) > 0.9f,
            "The eyes respond as the neck starts following the pointer");
        Watch(0.9, behind);
        Check(!bird.Turning && bird.Facing == 1 && bird.BeakDirection.Dot((behind-bird.NeckWorld).Normalized()) > 0.995f,
            "The beak can already point behind while both feet retain the original stance");
        Watch(0.1, RavenLayout.Perch);
        Watch(0.7, behind);
        Check(!bird.Turning && bird.Facing == 1, "Crossing the central dead zone resets turn dwell");
        Watch(0.1, null);
        Watch(1.1, behind);
        Check(!bird.Turning && bird.Facing == 1, "Losing focus resets turn dwell");
        Watch(0.22, behind);
        Check(bird.Turning && bird.Pose.FootLift > 0 && bird.Facing < 1, "Sustained look behind starts a stepped turn");
        Watch(0.7, behind);
        Check(!bird.Turning && bird.Facing == -1, "Raven settles facing the pointer on the opposite side");
        Watch(1.9, null);
        Check(bird.PupilOffset.Length() < 0.02f && bird.BeakDirection.Dot(new Vector2(-rest.X,rest.Y)) > .999f,
            "Losing the pointer restores the resting gaze for the current facing");

        var reduced = new RavenBirdMotion(RavenLayout.Perch, 1) { ReducedMotion = true };
        for (int i = 0; i < 16 * fps; i++) reduced.Update(dt, behind);
        Check(reduced.Facing == 1 && !reduced.Turning && reduced.Pose.WingSpread <= 0.12f &&
            reduced.Pose.FootLift <= 0.12f && reduced.Pose.Ruffle <= 0.12f,
            "Reduced motion keeps the bird facing forward and limits perched gestures");
    }

    private static void TestFlight(int fps)
    {
        var timings = new RavenTimings();
        foreach (bool reduced in new[] { false, true })
        {
            var failures = RavenMotionChecksHooks.Run(timings, fps, reduced);
            Check(failures.Count == 0, string.Join(System.Environment.NewLine, failures));
        }
        var bird = new RavenBirdMotion(RavenLayout.Perch, 52);
        bird.SetOfferingGaze(true);
        RavenBirdCuesHooks.Apply(bird, RavenCue.Takeoff, timings);
        double dt = 1.0 / fps;
        Vector2 target = RavenLayout.Perch + new Vector2(450, -150);
        float gape = 0;
        for (int i = 0; i < (int)Math.Round(timings.FlyAway * timings.GrabFraction * fps); i++)
        {
            bird.Update(dt, target);
            if (i * dt > 0.65) gape = Math.Max(gape, bird.Pose.Beak);
        }
        Check(gape > 0.8f && bird.Pose.Beak < 0.34f, "Jaws open on approach and grip at contact");
        Check(bird.BeakPosition.IsEqualApprox(bird.HeadWorld * RavenBirdArtHooks.BeakTip)
            && bird.CarryPosition.DistanceTo(RavenBirdMotion.OfferingCenter) < 6, "Pose, upper beak and carried offering agree");
        Check(bird.BeakPosition.DistanceTo(bird.NaturalHeadWorld * RavenBirdArtHooks.BeakTip) < .1f,
            "The upper bill aligns with the authored grip even when a pointer is overhead");
        RavenBirdCuesHooks.Apply(bird, RavenCue.Gone, timings);
        RavenBirdCuesHooks.Apply(bird, RavenCue.ReturnStart, timings);
        for (int i = 0; i < Math.Round(timings.DropAt * fps); i++) bird.Update(dt, target);
        Check(bird.Pose.Beak > 0.8f && bird.CarryPosition.Y > bird.BeakPosition.Y, "Returned relic releases below the open jaws");
        Check(bird.BeakPosition.DistanceTo(bird.NaturalHeadWorld * RavenBirdArtHooks.BeakTip) < .1f,
            "The bill returns to its authored release direction with a pointer overhead");
    }

    private static void TestInterruptedTurn(int fps)
    {
        var bird = new RavenBirdMotion(RavenLayout.Perch, 22);
        var behind = RavenLayout.Perch + new Vector2(420, -85);
        double dt = 1.0 / fps;
        for (int i = 0; i < fps * 1.46; i++) bird.Update(dt, behind);
        Check(bird.Turning && bird.Pose.TurnFront > 0.65f, "Mid-turn draws the frontal breast before facing changes sign");
        var timings = new RavenTimings();
        RavenBirdCuesHooks.Apply(bird, RavenCue.Takeoff, timings);
        Check(!bird.Turning && bird.Flying, "Takeoff immediately cancels the perch turn");
        for (int i = 0; i < fps * timings.FlyAway; i++)
        {
            bird.Update(dt, behind);
            if (bird.Turning || !bird.Transform.IsFinite() || Mathf.Abs(bird.Transform.Determinant()) < 0.001f
                || !bird.BeakPosition.IsFinite() || !bird.PupilOffset.IsFinite())
                throw new InvalidOperationException("Flight cannot start a turn or produce a singular mirrored head");
        }
        RavenBirdCuesHooks.Apply(bird, RavenCue.Gone, timings);
        RavenBirdCuesHooks.Apply(bird, RavenCue.ReturnStart, timings);
        for (int i = 0; i < fps * (timings.ReturnFly + 0.72); i++) bird.Update(dt, behind);
        Check(bird.Settled && !bird.Turning && bird.Facing == 1, "Landing restores the perch orientation before a new dwell");
        bird.ForgetPointer();
        for (int i = 0; i < fps; i++) bird.Update(dt, null);
        for (int i = 0; i < fps; i++) bird.Update(dt, behind);
        Check(bird.Facing == 1 && !bird.Turning, "Modal/hidden gap clears the prior dwell");
    }

    private static void TestNewRound()
    {
        var timings = new RavenTimings();
        foreach (bool reduced in new[] { false, true })
        foreach (RavenCue interrupted in new[] { RavenCue.Takeoff, RavenCue.ReturnStart })
        {
            var bird = new RavenBirdMotion(RavenLayout.Perch, 39) { ReducedMotion = reduced };
            RavenBirdCuesHooks.Apply(bird, interrupted, timings);
            for (int i = 0; i < 20; i++) bird.Update(1d / 60);
            bird.ResetToPerch();
            Check(bird.Visible && bird.Settled && bird.Alpha == 1 && bird.Facing == 1
                && bird.PupilOffset == Vector2.Zero && bird.Position == RavenLayout.Perch && !bird.Turning,
                "Replacing a round clears its pending flight, fade, and head pose immediately");
            for (int i = 0; i < 60; i++) bird.Update(1d / 60);
            Check(bird.Visible && bird.Settled && bird.Alpha == 1 && bird.Position.DistanceTo(RavenLayout.Perch) < 1.6f,
                "Old flight and fade remain cancelled on later frames");
        }
    }
    private static void TestEyeEnvelope()
    {
        var eye = new EyePainter();
        foreach (float direction in new[] { -1f, -0.02f, 0.02f, 1f })
        {
            var body = new Transform2D(0.2f, new Vector2(direction * 0.9f, 0.9f), 0, RavenLayout.Perch);
            var head = body * RavenBirdArtHooks.HeadTransform(-0.32f);
            for (int bearing = 0; bearing < 16; bearing++)
            {
                var toward = Vector2.FromAngle(Mathf.Tau * bearing / 16);
                var offset = RavenBirdEyeHooks.Offset(head, head * RavenBirdEyeHooks.Center + 2000 * toward);
                Check(head.BasisXform(offset).Normalized().Dot(toward) > 0.995f, "Gaze follows the screen direction through both mirrors");
                eye.Layers.Clear();
                RavenBirdEyeHooks.Paint(new RavenPen(eye), 0.45f, offset);
                var aperture = eye.Layers[0];
                bool inside = eye.Layers.Skip(1).SelectMany(layer => layer).All(point =>
                    Enumerable.Range(0, aperture.Length).All(i => {
                        Vector2 next = aperture[(i + 1) % aperture.Length], edge = next - aperture[i];
                        return edge.Cross(point - aperture[i]) * edge.Cross(RavenBirdEyeHooks.Center - aperture[i]) >= -0.001f;
                    }));
                Check(inside && eye.Layers.Count == 4, "Iris, pupil and catchlight remain inside the blinking eye");
            }
        }
    }

    private sealed class EyePainter : IRavenPainter
    {
        internal List<Vector2[]> Layers { get; } = [];
        public void Fill(Vector2[] points, Color color) => Layers.Add(points);
        public void Shade(Vector2[] points, Color[] colors) => throw new NotSupportedException();
        public void Stroke(Vector2[] points, Color color, float width, bool closed) => throw new NotSupportedException();
    }
    private static void TestIdle()
    {
        var idle = new RavenBirdMotion(RavenLayout.Perch, 637);
        var repeat = new RavenBirdMotion(RavenLayout.Perch, 637);
        var seen = new HashSet<RavenIdleAction>();
        RavenIdleAction last = RavenIdleAction.None, previous = RavenIdleAction.None;
        int quiet = 0;
        for (int i = 0; i < 7000; i++)
        {
            idle.Update(1.0 / 60);
            repeat.Update(1.0 / 60);
            if (idle.IdleAction != repeat.IdleAction || idle.Pose.Head != repeat.Pose.Head)
                throw new InvalidOperationException("A fixed presentation seed must reproduce each frame");
            if (idle.IdleAction == RavenIdleAction.None) quiet++;
            else if (last == RavenIdleAction.None)
            {
                Check(quiet >= 359 && quiet <= 722 && idle.IdleAction != previous,
                    "Idle gestures start after 6–12 quiet seconds and adjacent choices differ");
                previous = idle.IdleAction;
                seen.Add(previous);
                quiet = 0;
            }
            last = idle.IdleAction;
        }
        Check(seen.SetEquals(Enum.GetValues<RavenIdleAction>().Where(a => a != RavenIdleAction.None)),
            "Quiet playback exercises listening, foot changes, preening, perched wingbeats and the double hop");
        while (idle.IdleAction == RavenIdleAction.None) idle.Update(1.0 / 60);
        idle.Anticipate(0.5);
        Check(idle.IdleAction == RavenIdleAction.None && !idle.Turning, "Offer interrupts an idle gesture immediately");
    }
}
