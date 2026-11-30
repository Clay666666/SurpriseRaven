using Godot;
using static SurpriseRaven.Hooks.Raven.RavenStyleHooks;

namespace SurpriseRaven.Hooks.Raven;

// The copper lip is the drop boundary. The same profile scales with the main and fallback pages.
internal static class RavenSacrificeArtHooks
{
    internal static readonly Vector2 Radius = new(128, 30);
    private static readonly Color Stone = new(0.23f, 0.235f, 0.26f), Basin = new(0.105f, 0.115f, 0.14f);
    private static readonly Color Bronze = new(0.46f, 0.30f, 0.20f), Tarnish = new(0.27f, 0.34f, 0.31f);
    private static readonly Color CopperEdge = new(0.79f, 0.58f, 0.36f);

    internal static bool Contains(Vector2 fromCenter, Vector2 radius) =>
        radius.X > 0 && radius.Y > 0 && (fromCenter / radius).LengthSquared() <= 1f;

    internal static Vector2[] Boundary(Vector2 center, Vector2 radius) =>
        Ellipse(center, radius.X, radius.Y)[..^1];

    internal static void Paint(RavenPen pen, Vector2 radius, bool available, bool hot, float accepted)
    {
        if (radius.X <= 0 || radius.Y <= 0) return;
        var p = pen.With(new Transform2D(0, radius / Radius, 0, Vector2.Zero));
        var outer = Boundary(Vector2.Zero, Radius);
        var inner = Boundary(new Vector2(0, -1), new Vector2(117, 23));
        // The sunken rim meets the flagstone along a fine dark joint, deepest on the near side.
        p.Fill(Boundary(new(0, 3.4f), new(131, 31.5f)), new Color(0.035f, 0.039f, 0.048f, 0.34f));
        p.Fill(Boundary(new(0, 2), new(129, 31)), new Color(0.035f, 0.039f, 0.048f, 0.55f));
        p.Ramp(outer, Tarnish, Bronze, new(-91, -20), new(70, 28));
        p.Stroke(outer, Ink, 2.6f, true);
        p.Ramp(inner, Basin, Stone, new(-10, -23), new(32, 21));
        Slate(p);
        p.Stroke(inner, Basin.Darkened(0.42f), 2.3f, true);
        p.Stroke(Ellipse(Vector2.Zero, 125, 28, 17, 0.38f, 2.33f), CopperEdge, 2.3f);
        p.Stroke(Ellipse(Vector2.Zero, 123, 27, 10, 3.35f, 4.18f), Tarnish.Lightened(0.12f), 2);
        p.Stroke([new(82, -20), new(78, -18), new(74, -18)], Bronze.Darkened(0.28f), 1.4f);
        if (available)
        {
            Color edge = hot ? Gold : CopperEdge;
            foreach (float start in new[] { 0.2f, 3.34f })
                p.Stroke(Ellipse(Vector2.Zero, 122, 26, 16, start, start + (hot ? 2.73f : 1.46f)), edge, hot ? 3.5f : 1.8f);
            if (hot) p.Glow(Vector2.Zero, new(108, 20), new Color(Warm, 0.32f), 20);
        }
        // The missing piece interrupts even the polished line; its broken lip exposes the substrate.
        Vector2[] chip = [new(-50, 20.1f), new(-57, 19.2f), new(-65, 18), new(-74, 16.2f),
            new(-72, 18.8f), new(-77, 19.4f), new(-75, 23.1f), new(-68, 24.5f),
            new(-59, 25.6f), new(-58, 23.2f), new(-52, 23.6f)];
        p.Ramp(chip, Basin.Darkened(0.42f), Stone.Lightened(0.05f), new(-59, 19), new(-65, 26));
        p.Stroke([new(-50, 20.1f), new(-52, 23.6f), new(-58, 23.2f), new(-59, 25.6f)], CopperEdge, 1.35f);
        p.Stroke([new(-75, 23.1f), new(-77, 19.4f), new(-72, 18.8f)], Ink, 1.5f);
        if (accepted > 0)
        {
            float s = Mathf.Clamp(accepted, 0, 1);
            p.Glow(new(0, 2), new(45, 10), new Color(Ink, 0.86f * s), 16);
            p.Stroke(Ellipse(Vector2.Zero, 112, 22, 24, 0.28f, 2.87f), new Color(Cream, 0.78f * s), 3);
        }
    }

    private static void Slate(RavenPen p)
    {
        // Existing cleavage divides the slab obliquely. Broken edges follow each other while
        // the central handoff area stays within the same narrow band of cool stone values.
        var plane = new Color(0.255f, 0.272f, 0.294f);
        var shadow = new Color(0.17f, 0.18f, 0.20f);
        var grain = new Color(0.33f, 0.35f, 0.36f);
        Vector2[] Arc(float a, float b) => Ellipse(new(0, -1), 115.4f, 21.7f, 15, a, b);
        Vector2[] left = [.. Arc(Mathf.Pi, 4.51f), new(-29, -13), new(-47, -8), new(-54, -3),
            new(-70, 1), new(-78, 0), new(-96, 4)];
        p.Ramp(left, plane, shadow, new(-83, -15), new(-57, 3));
        Vector2[] back = [.. Arc(4.51f, 5.45f), new(65, -12), new(43, -10), new(34, -6),
            new(13, -8), new(2, -5), new(-27, -4), new(-41, -1), new(-54, -3), new(-47, -8), new(-29, -13)];
        p.Ramp(back, plane.Darkened(0.18f), plane, new(41, -18), new(-26, -4));
        Vector2[] right = [.. Arc(5.45f, Mathf.Tau + 0.38f), new(88, 7), new(73, 2),
            new(52, 4), new(38, 1), new(34, -6), new(43, -10), new(65, -12)];
        p.Ramp(right, shadow, plane.Lightened(0.035f), new(89, -12), new(64, 5));
        Vector2[] front = [.. Arc(0.38f, 1.88f), new(-18, 17), new(-9, 11), new(11, 10),
            new(24, 6), new(36, 7), new(52, 4), new(73, 2), new(88, 7)];
        p.Ramp(front, plane, shadow, new(14, 7), new(50, 22));
        p.Stroke([new(-97, 4), new(-78, 0), new(-70, 1), new(-54, -3), new(-47, -8), new(-35, -10.8f)],
            Basin.Darkened(0.28f), 1.55f);
        p.Stroke([new(-84, 2.1f), new(-77, 1.5f), new(-70, 2.5f), new(-59, -0.5f)], grain, 1.05f);
        p.Stroke([new(35, 7), new(52, 4), new(73, 2), new(85, 6)], shadow.Darkened(0.37f), 1.35f);
        p.Stroke([new(47, 6.1f), new(58, 4.9f), new(69, 4.0f)], grain, 1.0f);
        p.Stroke([new(-32, 12), new(-22, 10), new(-16, 10.6f)], new Color(grain, 0.49f), 1);
    }
}
