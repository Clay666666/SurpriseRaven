using Godot;
using SurpriseRaven.Hooks.Raven;

internal static class CampLayoutCases
{
    internal static void Run()
    {
        foreach (int count in new[] { 2, 3, 4 })
        {
            foreach (int pets in new[] { 0, 1, 2, 3, 4, 5, 8 }) CheckSeats(count, pets);
            foreach (var size in new Vector2[] { new(1280,720), new(1920,1080), new(1680,1050),
                new(1920,1200), new(1920,1440), new(1440,1080), new(2560,1080) })
                CheckActionPanel(count, size);
        }
    }

    private static void CheckSeats(int count, int petCount)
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
    }

    private static void CheckFloorAndClearance(RavenCampSeat seat)
    {
        var offset = (seat.Foot - new Vector2(960, 896)) / new Vector2(690, 112);
        Program.Check(offset.LengthSquared() <= 1 && seat.Bounds.Size.X > 0 && seat.Bounds.Size.Y > 0
            && Mathf.IsEqualApprox(seat.Bounds.GetCenter().X, seat.Foot.X) && Mathf.IsEqualApprox(seat.Bounds.End.Y, seat.Foot.Y),
            "Complete figure uses the stone surface as its bottom-centre anchor");
        var altar = new Rect2(RavenLayout.Altar - new Vector2(128, 30), new Vector2(256, 60));
        Program.Check(!seat.Bounds.Intersects(RavenLayout.FlightArea) && !seat.Bounds.Intersects(altar)
            && RavenLayout.Slots.All(at => !seat.Bounds.Intersects(new Rect2(at - new Vector2(68, 68), new Vector2(136, 136)))),
            "The altar, four reward pickups and raven flight stay unobstructed");
    }

    private static void CheckActionPanel(int count, Vector2 size)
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
            if (size.X == 2560) Program.Check(box == normal, "Ultrawide layout keeps the original button anchor");
            if (size.X == 1280 && count == 4 && height == 132)
                Program.Check(box.Position.Y < normal.Position.Y, "Short view moves both vote controls above the right-hand seats");
        }
    }
}
