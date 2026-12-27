using Godot;
using SurpriseRaven.Hooks.Raven;

internal static class SharedLayoutCases
{
    private sealed record Footprint(string Subject, double Time, Rect2 Bounds, List<Rect2>? Parts = null,
        Vector2 Center = default, float Alpha = 0)
    {
        internal bool Intersects(Rect2 rect) => Bounds.Intersects(rect)
            && (Parts is null || Parts.Any(part => part.Intersects(rect)));
    }
    private static readonly Vector2 RewardSize = new(136, 136);

    internal static void Run()
    {
        var footprints = SampleScene();
        foreach (var size in new Vector2[] { new(1280,720), new(1920,1080), new(1680,1050),
            new(1920,1200), new(1920,1440), new(1440,1080), new(2560,1080) })
            CheckActionPanel(size, footprints);
    }

    private static void CheckActionPanel(Vector2 size, List<Footprint> footprints)
    {
        float squash = (size.Y - 112) / size.Y;
        var canvas = RavenStageFramingHooks.Canvas(size, squash, 106);
        var toDesign = canvas.AffineInverse();
        var banner = toDesign * new Rect2((size.X - 425) / 2, 8, 425, 106);
        var round = toDesign * new Rect2(36, 83, Math.Min(452, (size.X - 425) / 2 - 48), 107);
        foreach (var header in new[] { banner, round })
        {
            var covered = footprints.Where(f => f.Subject == "Round" && f.Alpha >= .3f && f.Intersects(header));
            Program.Check(covered.All(f => RavenStageFramingHooks.HeaderOpacity(header, f.Center, f.Alpha) < .01f),
                $"Header fades before the raven crosses it at {size}");
        }
        var exit = toDesign * new Rect2(36, size.Y - 150, 200, 110);
        Program.Check(footprints.All(f => !f.Intersects(exit)), $"Flight and rewards clear the back button at {size}");
        double drop = new RavenTimeline(new RavenTimings(), swallow: false, gainsLight: true).TimeOf(RavenCue.Drop);
        foreach (float height in new[] { 64f, 132f })
        {
            var box = new Rect2(size.X - RavenSharedPanelHooks.ActionRight - RavenSharedPanelHooks.ActionWidth,
                size.Y - RavenSharedPanelHooks.ActionBottom - height, RavenSharedPanelHooks.ActionWidth, height);
            Program.Check(new Rect2(Vector2.Zero, size).Encloses(box), "Shared actions stay within the page");
            var bounds = toDesign * box;
            // Vote and claim controls appear only after the shared reward drop.
            var hit = footprints.FirstOrDefault(f => (f.Subject == "Arrival" || f.Time >= drop) && f.Intersects(bounds));
            Program.Check(hit is null, $"Flight and reward artwork clears {height}px actions at {size}: {hit}");
        }
    }

    private static Rect2 Centered(Vector2 center, Vector2 size) => new(center - size / 2, size);

    private static List<Footprint> SampleScene()
    {
        const double dt = 1d / 60;
        var timings = new RavenTimings();
        var bird = new RavenBirdMotion(RavenLayout.Perch);
        var result = new List<Footprint>();
        void RecordBird(string flight, double time)
        {
            if (!bird.Visible || bird.Alpha < 0.005f) return;
            var painter = new Silhouette();
            bird.Paint(new RavenPen(painter));
            var bounds = painter.Bounds ?? throw new Exception("Visible raven produced no artwork");
            Program.Check(new Rect2(Vector2.Zero, RavenStyleHooks.Design).Encloses(bounds),
                $"Wings fit the visible stage during {flight} at {time:0.000}: {bounds}");
            result.Add(new(flight, time, bounds, painter.Parts, bird.Position, bird.Alpha));
        }
        RavenBirdCuesHooks.Intro(bird);
        for (double t = 0; t < RavenBirdCuesHooks.IntroSeconds + 0.5; t += dt)
        {
            bird.Update(dt);
            RecordBird("Arrival", t);
        }

        var timeline = new RavenTimeline(timings, swallow: false, gainsLight: true);
        Vector2? release = null;
        double drop = 0;
        bool carrying = false;
        while (!timeline.Finished)
        {
            if (timeline.Elapsed < timings.OfferFly && timeline.Elapsed + dt >= timings.OfferFly)
                bird.SetOfferingGaze(true);
            bird.Update(dt);
            foreach (var cue in timeline.Advance(dt))
            {
                RavenBirdCuesHooks.Apply(bird, cue, timings);
                if (cue is RavenCue.Grab or RavenCue.ReturnStart) carrying = true;
                if (cue is RavenCue.Gone or RavenCue.Drop) carrying = false;
                if (cue == RavenCue.Drop) { release = bird.CarryPosition; drop = timeline.Elapsed; }
            }
            RecordBird("Round", timeline.Elapsed);
            if (carrying && bird.Visible && bird.Alpha >= 0.005f)
                result.Add(new("Carried relic", timeline.Elapsed, Centered(bird.CarryPosition, Vector2.One * (56 * bird.Depth))));
            if (release is not { } from) continue;
            float progress = (float)((timeline.Elapsed - drop) / timings.DropFall);
            void RecordReward(Vector2 home, int order)
            {
                var pose = RavenRewardDeliveryHooks.Sample(from, home, progress, order, reduced: false);
                if (pose.Opacity > 0) result.Add(new("Dropping relic", timeline.Elapsed, Centered(pose.Center, RewardSize * pose.Scale)));
            }
            RecordReward(RavenRewardEntryHooks.Home(1, 0, false, false), 0);
            for (int i = 0; i < RavenLayout.Slots.Length; i++) RecordReward(RavenLayout.Slots[i], i);
        }
        return result;
    }

    // Bounding boxes include the transformed width of the ink outline and all moving head and wing layers.
    private sealed class Silhouette : IRavenPainter
    {
        internal Rect2? Bounds { get; private set; }
        internal List<Rect2> Parts { get; } = [];
        public void Fill(Vector2[] points, Color color) => Include(points, 0);
        public void Shade(Vector2[] points, Color[] colors) => Include(points, 0);
        public void Stroke(Vector2[] points, Color color, float width, bool closed) => Include(points, width / 2);

        private void Include(Vector2[] points, float padding)
        {
            var box = new Rect2(points[0], Vector2.Zero);
            foreach (var point in points) box = box.Expand(point);
            box = box.Grow(padding);
            Parts.Add(box);
            Bounds = Bounds?.Merge(box) ?? box;
        }
    }
}
