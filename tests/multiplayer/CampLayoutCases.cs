using Godot;
using SurpriseRaven.Hooks.Raven;

internal static class CampLayoutCases
{
    private sealed record Footprint(string Subject, double Time, Rect2 Bounds);
    private static readonly Vector2 RewardSize = new(136, 136);

    internal static void Run()
    {
        var footprints = SampleScene();
        foreach (int count in new[] { 2, 3, 4 })
        {
            foreach (int pets in new[] { 0, 1, 2, 3, 4, 5, 8 }) CheckSeats(count, pets, footprints);
            foreach (var size in new Vector2[] { new(1280,720), new(1920,1080), new(1680,1050),
                new(1920,1200), new(1920,1440), new(1440,1080), new(2560,1080) })
                CheckActionPanel(count, size, footprints);
        }
    }

    private static void CheckSeats(int count, int petCount, List<Footprint> footprints)
    {
        var owners = Enumerable.Range(0, count).Select(i => RavenCampLayoutHooks.Seat(i, count)).ToArray();
        var pets = new List<RavenCampSeat>();
        for (int slot = 0; slot < count; slot++)
        {
            var owner = owners[slot];
            Program.Check(owner == RavenCampLayoutHooks.Seat(slot, 4) && owner.FacesLeft == (slot % 2 == 1)
                && owner.Depth == (slot < 2 ? 1 : 0), "Stable camp slot, inward orientation and painter order");
            CheckFloorAndClearance(owner);
            Program.Check(owners.Take(slot).All(other => !owner.Bounds.Intersects(other.Bounds)), "Distinct character silhouettes");
            float distance = 0;
            for (int i = 0; i < petCount; i++)
            {
                var pet = RavenCampLayoutHooks.Pet(slot, count, i, petCount);
                float outward = (pet.Foot.X - owner.Foot.X) * (owner.FacesLeft ? 1 : -1);
                Program.Check(outward >= distance && pet.Depth == owner.Depth && pet.FacesLeft == owner.FacesLeft,
                    "Inventory order runs outward from the owner's feet");
                CheckFloorAndClearance(pet);
                Program.Check(!pet.Bounds.Intersects(owner.Bounds), "Pet remains visible alongside its own character, including the native Osty pose");
                Program.Check(owners.All(other => !pet.Bounds.Intersects(other.Bounds))
                    && pets.All(other => !pet.Bounds.Intersects(other.Bounds)), "Pets stay clear of every character and one another");
                pets.Add(pet);
                distance = outward;
            }
        }
        var occupied = owners.Concat(pets).Select(seat => seat.Bounds).ToArray();
        var hit = footprints.FirstOrDefault(frame => occupied.Any(rect => rect.Intersects(frame.Bounds)));
        Program.Check(hit is null, $"Flight and reward artwork clears {count} seats with {petCount} pets each: {hit}");
    }

    private static void CheckFloorAndClearance(RavenCampSeat seat)
    {
        var offset = (seat.Foot - new Vector2(960, 896)) / new Vector2(690, 112);
        Program.Check(offset.LengthSquared() <= 1 && seat.Bounds.Size.X > 0 && seat.Bounds.Size.Y > 0
            && Mathf.IsEqualApprox(seat.Bounds.GetCenter().X, seat.Foot.X) && Mathf.IsEqualApprox(seat.Bounds.End.Y, seat.Foot.Y),
            "Complete figure uses the stone surface as its bottom-centre anchor");
        var altar = new Rect2(RavenLayout.Altar - RavenSacrificeArtHooks.Radius, 2 * RavenSacrificeArtHooks.Radius);
        Program.Check(!seat.Bounds.Intersects(RavenLayout.FlightArea) && !seat.Bounds.Intersects(altar)
            && RavenLayout.Slots.All(at => !seat.Bounds.Intersects(Centered(at, RewardSize))),
            "The altar, four reward pickups and raven flight stay unobstructed");
    }

    private static void CheckActionPanel(int count, Vector2 size, List<Footprint> footprints)
    {
        float squash = (size.Y - 112) / size.Y;
        float scale = Math.Min(size.X / 1920, (size.Y - 112) / 1080);
        scale = Math.Min(scale, (size.Y / 2 - 110) * squash / (540 - RavenLayout.FlightArea.Position.Y));
        var canvasSize = new Vector2(1920 * scale, 1080 * scale / squash);
        var canvas = new Transform2D(new Vector2(scale, 0), new Vector2(0, scale / squash), (size - canvasSize) / 2);
        foreach (float height in new[] { 64f, 132f })
        {
            var normal = new Rect2(size.X - 310, size.Y - 52 - height, 270, height);
            var box = RavenCampLayoutHooks.ActionBounds(normal, canvas, count);
            Program.Check(box.Position.X == normal.Position.X && box.Size == normal.Size && box.End.Y <= normal.End.Y
                && new Rect2(Vector2.Zero, size).Encloses(box), "One or two buttons stay in the visible right-hand column");
            var figures = Enumerable.Range(0, count).SelectMany(slot => Enumerable.Range(0, 5)
                .Select(i => RavenCampLayoutHooks.Pet(slot, count, i, 5)).Prepend(RavenCampLayoutHooks.Seat(slot, count)));
            Program.Check(figures.All(figure => !box.Intersects(canvas * figure.Bounds)), "Responsive buttons clear every figure");
            var hit = footprints.FirstOrDefault(f => box.Intersects(canvas * f.Bounds));
            Program.Check(hit is null, $"Flight and reward artwork clears {height}px actions at {size}, {count} seats: {hit}");
            if (size.X == 2560) Program.Check(box == normal, "Ultrawide layout keeps the original button anchor");
            if (size.X == 1280 && count == 4 && height == 132)
                Program.Check(box.Position.Y < normal.Position.Y, "Short view moves both vote controls above the right-hand seats");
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
            RavenBirdArtHooks.Paint(new RavenPen(painter).With(bird.Transform), bird.Pose, bird.PupilOffset);
            result.Add(new(flight, time, painter.Bounds ?? throw new Exception("Visible raven produced no artwork")));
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
        public void Fill(Vector2[] points, Color color) => Include(points, 0);
        public void Shade(Vector2[] points, Color[] colors) => Include(points, 0);
        public void Stroke(Vector2[] points, Color color, float width, bool closed) => Include(points, width / 2);

        private void Include(Vector2[] points, float padding)
        {
            var box = new Rect2(points[0], Vector2.Zero);
            foreach (var point in points) box = box.Expand(point);
            box = box.Grow(padding);
            Bounds = Bounds?.Merge(box) ?? box;
        }
    }
}
