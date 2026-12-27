using Godot;
using SurpriseRaven.Hooks.Raven;
using static Program;

internal static class BirdCircleCases
{
    internal static void Run(int fps)
    {
        CheckMirror(fps);
        CheckOrbit(fps, false);
        CheckOrbit(fps, true);
        CheckMovingTurn(fps);
        CheckStationaryTarget(fps);
        CheckFlightLook(fps);
        CheckNearNeck(fps);
    }

    private static Vector2 Mirror(Vector2 p) => new(1920 - p.X, p.Y);
    private static Vector2 Direction(RavenBirdMotion bird) =>
        (bird.BeakPosition - bird.NeckWorld).Normalized();

    private static void CheckRigid(RavenBirdMotion bird)
    {
        var head = bird.HeadWorld;
        if (!head.IsFinite() || MathF.Abs(head.X.Length() - bird.Depth) > .001f
            || MathF.Abs(head.Y.Length() - bird.Depth) > .001f || MathF.Abs(head.X.Dot(head.Y)) > .001f)
            throw new InvalidOperationException($"Head changed proportions at facing {bird.Facing}: {head}");
    }

    private static void CheckMirror(int fps)
    {
        var left = new RavenBirdMotion(RavenLayout.Perch, 41);
        var right = new RavenBirdMotion(RavenLayout.Perch, 41);
        var target = new Vector2(545, 120);
        for (int i = 0; i < fps * 4; i++)
        {
            left.Update(1d / fps, target);
            right.Update(1d / fps, Mirror(target));
        }
        Check(left.Facing == 1 && right.Facing == -1, "Both opposite stances settled");
        foreach (var bird in new[] { left, right })
            Check((bird.Transform * RavenBirdArtHooks.Feet).DistanceTo(new Vector2(960, 276)) < .05f,
                "The grip is centered on the finial in both stances");
        var a = new Vertices();
        var b = new Vertices();
        left.Paint(new RavenPen(a));
        right.Paint(new RavenPen(b));
        Check(a.Points.Count > 100 && a.Points.Count == b.Points.Count, "Mirroring preserves the drawn silhouette");
        float error = a.Points.Zip(b.Points, (p, q) => Mirror(p).DistanceTo(q)).Max();
        Check(error < .18f, $"Every painted vertex reflects across the finial, including toes and tail ({error:F3}px)");
    }

    private static void CheckOrbit(int fps, bool reduced)
    {
        var bird = new RavenBirdMotion(RavenLayout.Perch, 41) { ReducedMotion = reduced };
        float worst = 1;
        for (int step = 0; step <= 72; step++)
        {
            Vector2 ray = Vector2.FromAngle(step * Mathf.Tau / 72);
            for (int i = 0; i < fps; i++)
            {
                var pointer = bird.NeckWorld + 300 * ray;
                bird.Update(1d / fps, pointer);
                CheckRigid(bird);
                if (i == fps - 1) worst = Math.Min(worst, Direction(bird).Dot((pointer - bird.NeckWorld).Normalized()));
            }
        }
        Check(worst > .998f, $"Beak covers all 360 degrees including up, down and wraparound ({fps} fps, reduced {reduced}, min dot {worst})");
        foreach (int side in new[] { -1, 1 })
        foreach (float offset in new[] { -.02f, 0, .02f })
        {
            var target = bird.NeckWorld + new Vector2(offset, 30 * side);
            for (int i = 0; i < fps; i++)
            {
                bird.Update(1d / fps, target);
                CheckRigid(bird);
            }
            Check(Direction(bird).Dot((target - bird.NeckWorld).Normalized()) > .998f,
                "Beak remains responsive immediately to either side of the vertical axis");
        }
        var last = Direction(bird);
        bird.Update(0, bird.NeckWorld);
        Check(Direction(bird).Dot(last) > .9999f, "Pointer exactly at the neck preserves its last valid bearing");
    }

    private static void CheckMovingTurn(int fps)
    {
        var bird = new RavenBirdMotion(RavenLayout.Perch, 44);
        for (int i = 0; i < fps * 2 && !bird.Turning; i++)
            bird.Update(1d / fps, bird.NeckWorld + 450 * Vector2.Right);
        Check(bird.Turning, "Continuous attention behind triggers the step-around");
        int frames = 0;
        float lastDot = 1;
        for (; frames < fps && bird.Turning; frames++)
        {
            var previous = Direction(bird);
            float angle = 1.4f * frames / fps;
            bird.Update(1d / fps, bird.NeckWorld + 450 * Vector2.FromAngle(angle));
            CheckRigid(bird);
            lastDot = Math.Min(lastDot, previous.Dot(Direction(bird)));
        }
        Check(frames > fps / 3 && !bird.Turning && Direction(bird).Y > .42f && lastDot > .94f,
            "The gaze follows a moving pointer through a body reversal without snapping or freezing");
    }

    private static void CheckStationaryTarget(int fps)
    {
        var bird = new RavenBirdMotion(RavenLayout.Perch, 71);
        var target = new Vector2(700, 80);
        float min = 1;
        for (int i = 0; i < fps * 20; i++)
        {
            bird.Update(1d / fps, target);
            if (i >= fps && bird.Pose.IdleHeadFocus == 0 && bird.Pose.HeadStretch == 0)
                min = Math.Min(min, Direction(bird).Dot((target - bird.NeckWorld).Normalized()));
        }
        Check(min > .998f, "A stationary pointer keeps its bearing between head gestures");
    }

    private static void CheckFlightLook(int fps)
    {
        var bird = new RavenBirdMotion(RavenLayout.Perch, 97);
        var pointer = new Vector2(1700, 100);
        RavenBirdCuesHooks.Intro(bird);
        for (int i = 0; i < fps; i++)
        {
            bird.Update(1d / fps, pointer);
            CheckRigid(bird);
        }
        Check(bird.Flying && Direction(bird).Dot((pointer - bird.NeckWorld).Normalized()) > .985f,
            "An airborne raven keeps watching a pointer off the arrival path");
    }

    private static void CheckNearNeck(int fps)
    {
        var bird = new RavenBirdMotion(RavenLayout.Perch, 23);
        var breathing = new RavenBirdMotion(RavenLayout.Perch, 23);
        foreach (var direction in new[] { Vector2.Up, Vector2.Down })
        {
            // Use the same breathing phase to locate the neck at the end of each tick.
            for (int i = 0; i < fps; i++)
            {
                breathing.Update(1d / fps);
                bird.Update(1d / fps, breathing.NeckWorld + .25f * direction);
            }
            Check(Direction(bird).Dot(direction) > .998f,
                "A subpixel pointer displacement still has a bearing on the centerline");
        }
    }

    private sealed class Vertices : IRavenPainter
    {
        internal List<Vector2> Points { get; } = [];
        public void Fill(Vector2[] points, Color color) => Points.AddRange(points);
        public void Shade(Vector2[] points, Color[] colors) => Points.AddRange(points);
        public void Stroke(Vector2[] points, Color color, float width, bool closed) => Points.AddRange(points);
    }
}
