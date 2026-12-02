using Godot;
using static SurpriseRaven.Hooks.Raven.RavenStyleHooks;

namespace SurpriseRaven.Hooks.Raven;

// An incised gold ring follows the floor plane. Its outer line is also the drop boundary.
internal static class RavenSacrificeArtHooks
{
    internal static readonly Vector2 Radius = new(128, 30);
    private static readonly Color OldGold = new(0.63f, 0.42f, 0.22f);
    private static readonly Color Groove = new(0.065f, 0.065f, 0.075f, 0.70f);

    internal static bool Contains(Vector2 fromCenter, Vector2 radius) =>
        radius.X > 0 && radius.Y > 0 && (fromCenter / radius).LengthSquared() <= 1f;

    internal static Vector2[] Boundary(Vector2 center, Vector2 radius) =>
        Ellipse(center, radius.X, radius.Y)[..^1];

    internal static void Paint(RavenPen pen, Vector2 radius, bool available, bool hot, float accepted)
    {
        if (radius.X <= 0 || radius.Y <= 0) return;
        var p = pen.With(new Transform2D(0, radius / Radius, 0, Vector2.Zero));
        var outer = Boundary(Vector2.Zero, Radius);
        p.Stroke(outer, Groove, 3.6f, true);
        p.Stroke(outer, OldGold, 1.6f, true);
        for (int i = 0; i < 12; i++)
        {
            float start = i * Mathf.Tau / 12 + 0.045f;
            var cut = Ellipse(Vector2.Zero, 111, 23, 7, start, start + 0.32f);
            p.Stroke(cut, new Color(OldGold, 0.78f), 1.5f);
        }
        if (available)
        {
            var light = hot ? Gold : new Color(Gold, 0.36f);
            p.Stroke(outer, light, hot ? 3 : 1, true);
            if (hot) p.Glow(Vector2.Zero, new(119, 25), new Color(Warm, 0.30f), 24);
        }
        if (accepted > 0)
        {
            float strength = Mathf.Clamp(accepted, 0, 1);
            p.Glow(Vector2.Zero, new(53, 12), new Color(Warm, 0.40f * strength), 20);
            p.Stroke(outer, new Color(Cream, 0.82f * strength), 2.5f, true);
        }
    }
}
