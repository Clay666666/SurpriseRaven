using Godot;

namespace SurpriseRaven.Hooks.Raven;

// Foot is the bottom centre of the complete visible pose in the stage's 1920 × 1080 canvas.
internal readonly record struct RavenCampSeat(Vector2 Foot, Rect2 Bounds, bool FacesLeft, int Depth);

internal static class RavenCampLayoutHooks
{
    private const float DesignWidth = 1920;
    internal const float ActionBottomMargin = 52;
    private const float Clearance = 12;

    internal static RavenCampSeat Seat(int slot, int playerCount)
    {
        ValidateSlot(slot, playerCount);
        return slot < 2
            ? Place(slot, 463, 960, 152, 124)
            : Place(slot, 423, 835, 140, 118);
    }

    internal static RavenCampSeat Pet(int slot, int playerCount, int petIndex, int petCount)
    {
        ValidateSlot(slot, playerCount);
        if (petCount <= 0 || (uint)petIndex >= (uint)petCount) throw new ArgumentOutOfRangeException(nameof(petIndex));
        bool front = slot < 2;
        // Front pets stand along the outer arc. The rear seats use a staggered second row
        // when crowded, leaving the foreground player's silhouette and pets fully clear.
        int rows = !front && petCount >= 3 ? 2 : 1;
        int columns = (petCount - 1) / rows + 1;
        float outer = front ? 304 : 292;
        float inner = front ? 384 : 373;
        float pitch = Math.Min(front ? 54 : 44, (inner - outer) / columns);
        float width = pitch * 0.92f;
        int column = petIndex / rows, row = petIndex % rows;
        float x = inner - pitch * (column + 0.5f);
        float y = front ? 923 + (x - outer) * 0.22f : rows == 1 ? 882 : 870 + row * 30;
        float height = Math.Min(front ? y - 901 : rows == 1 ? 40 : 27, width * 1.06f);
        return Place(slot, x, y, width, height);
    }

    private static RavenCampSeat Place(int slot, float x, float y, float width, float height)
    {
        bool right = (slot & 1) != 0;
        var foot = new Vector2(right ? DesignWidth - x : x, y);
        var bounds = new Rect2(foot - new Vector2(width / 2, height), new Vector2(width, height));
        return new(foot, bounds, right, slot < 2 ? 1 : 0);
    }

    private static void ValidateSlot(int slot, int playerCount)
    {
        if (playerCount is < 1 or > 4) throw new ArgumentOutOfRangeException(nameof(playerCount));
        if ((uint)slot >= (uint)playerCount) throw new ArgumentOutOfRangeException(nameof(slot));
    }

    internal static Rect2 ActionBounds(Rect2 normal, Transform2D canvasToPage, int playerCount)
    {
        bool blocked = false;
        float highest = normal.Position.Y;
        for (int slot = 0; slot < playerCount; slot++)
        {
            var actor = Seat(slot, playerCount);
            // Keep the full pet lane clear even when an inventory changes while the buttons are visible.
            var lane = slot < 2 ? new Rect2(304, 901, 80, 40) : new Rect2(292, 842, 81, 58);
            if (actor.FacesLeft) lane.Position = new Vector2(DesignWidth - lane.End.X, lane.Position.Y);
            var occupied = (canvasToPage * actor.Bounds.Merge(lane)).Grow(Clearance);
            if (normal.End.X <= occupied.Position.X || normal.Position.X >= occupied.End.X) continue;
            blocked |= normal.Intersects(occupied);
            highest = Math.Min(highest, occupied.Position.Y - normal.Size.Y);
        }
        return blocked ? new Rect2(normal.Position.X, Math.Max(0, highest), normal.Size.X, normal.Size.Y) : normal;
    }
}
