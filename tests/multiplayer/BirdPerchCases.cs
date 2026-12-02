using Godot;
using SurpriseRaven.Hooks.Raven;
using static Program;

internal static class BirdPerchCases
{
    internal static void Run(int fps)
    {
        BirdWingCases.Run(fps);
        BirdMarchCases.Run(fps);
        BirdPaddedFootCases.Run(fps);
        BirdMirroredIdleCases.Run(fps);
        var bird = new RavenBirdMotion(RavenLayout.Perch, 17);
        double dt = 1d / fps;
        foreach (int side in new[] { 1, -1 })
        {
            var target = RavenLayout.Perch + Vector2.Right * (450 * side);
            for (int i = 0; i < fps * 2 && !bird.Turning; i++) bird.Update(dt, target);
            Check(bird.Turning, "Attention starts a turn in each direction");
            bool firstLift = false, secondLift = false, broad = false;
            var cap = RavenLayout.Perch + RavenBirdArtHooks.Feet;
            while (bird.Turning)
            {
                var pose = bird.Pose;
                var grip = bird.Transform * pose.GripToBody;
                bool firstDown = pose.FootLift < 0.001f, secondDown = pose.FarFootLift < 0.001f;
                if (!firstDown && !secondDown) throw new InvalidOperationException("Both feet left the perch");
                foreach (bool first in new[] { true, false })
                {
                    float lift = first ? pose.FootLift : pose.FarFootLift;
                    var pad = grip * RavenBirdGripArtHooks.Pad(pose.PerchTurn, first, lift);
                    float endpoint = first ? 0.46f : 0.94f;
                    var rest = RavenBirdGripArtHooks.Pad(pose.PerchTurn < endpoint ? 0 : 1, first, 0);
                    var fixedPoint = cap + rest * new Vector2(side, 1);
                    if (lift <= 0 && pad.DistanceTo(fixedPoint) > 0.02f)
                        throw new InvalidOperationException("The supporting toe pad slipped while the body turned");
                    if (lift > 0.8f && pad.Y < cap.Y - 8)
                    {
                        if (first) firstLift = true;
                        else secondLift = firstLift;
                    }
                }
                if (Mathf.Abs(pose.PerchTurn - 0.5f) < 0.04f)
                {
                    var paint = new Contours();
                    RavenBirdArtHooks.PaintBody(new RavenPen(paint).With(bird.Transform), pose);
                    // Only the breast has a shaded belly edge this low; wings
                    // and tail terminate their gradient meshes above this band.
                    broad |= paint.Shades.Any(p => p.Max(v => v.Y) > cap.Y - 23 &&
                        p.Where(v => MathF.Abs(v.Y - (cap.Y - 43)) < 6)
                            .Select(v => v.X).ToArray() is { Length: >= 2 } band && band.Max() - band.Min() > 46);
                }
                bird.Update(dt, target);
            }
            Check(firstLift && secondLift && broad, "Two ordered steps and a full-width, shaded frontal breast");
        }
        Wingbeats(fps, reduced: false);
        Wingbeats(fps, reduced: true);
    }

    private static void Wingbeats(int fps, bool reduced)
    {
        var bird = new RavenBirdMotion(RavenLayout.Perch, 7919) { ReducedMotion = reduced };
        double dt = 1d / fps;
        Vector2? restingMouse = reduced ? RavenLayout.Perch + new Vector2(240, 15) : null;
        for (int i = 0; i < fps * 480 && bird.IdleAction != RavenIdleAction.WingFlap; i++) bird.Update(dt, restingMouse);
        Check(bird.IdleAction == RavenIdleAction.WingFlap, "Seeded quiet playback reaches the wing gesture");
        float peak = 0;
        int downstrokes = 0, frames = 0;
        float firstLow = 0, secondLow = 0;
        bool descending = false;
        while (bird.IdleAction == RavenIdleAction.WingFlap)
        {
            var pose = bird.Pose;
            if (frames * dt < 0.34) firstLow = Math.Min(firstLow, pose.PerchWingLift);
            else secondLow = Math.Min(secondLow, pose.PerchWingLift);
            frames++;
            peak = Math.Max(peak, pose.WingSpread);
            if (pose.PerchWingLift > 0.5f) descending = true;
            if (descending && pose.PerchWingLift < -0.5f) { downstrokes++; descending = false; }
            if (!bird.Settled || bird.Flying || pose.FootLift > 0.001f || pose.FarFootLift > 0.001f ||
                bird.FootPivot.DistanceTo(RavenLayout.Perch + RavenBirdArtHooks.Feet) > 0.02f)
                throw new InvalidOperationException("Perched wingbeats must leave both feet on the cap");
            bird.Update(dt, restingMouse);
        }
        Check(downstrokes == 2 && (reduced ? peak is > 0.08f and < 0.15f : peak > 0.96f),
            "Two strokes use the normal or reduced spread without starting a flight");
        Check(Math.Abs(frames * dt - .72) <= dt + .001 && firstLow < secondLow - .1f,
            "The second beat tapers and both strokes finish within the 0.72s stretch");
        for (int i = 0; i < fps / 2; i++) bird.Update(dt, restingMouse);
        Check(bird.Pose.WingSpread == 0, "The idle wings finish folded");
        for (int i = 0; i < fps * 300 && (bird.IdleAction != RavenIdleAction.WingFlap || bird.Pose.WingSpread < peak / 2); i++)
            bird.Update(dt, restingMouse);
        Check(bird.IdleAction == RavenIdleAction.WingFlap, "The next wing gesture can be interrupted in mid-stroke");
        if (reduced)
        {
            bird.Update(dt, restingMouse + new Vector2(20, 0));
            Check(bird.IdleAction == RavenIdleAction.None && !bird.Turning,
                "A moving pointer interrupts the small beat without turning the bird");
        }
        else
        {
            bird.Anticipate(0.5);
            Check(bird.IdleAction == RavenIdleAction.None && bird.Pose.WingSpread == 0, "Offering interrupts the perched beat");
        }
    }

    private sealed class Contours : IRavenPainter
    {
        internal List<Vector2[]> Shades { get; } = [];
        public void Shade(Vector2[] points, Color[] colors) => Shades.Add(points);
        public void Fill(Vector2[] points, Color color) { }
        public void Stroke(Vector2[] points, Color color, float width, bool closed) { }
    }
}
