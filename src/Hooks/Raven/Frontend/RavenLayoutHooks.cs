using Godot;

namespace SurpriseRaven.Hooks.Raven;

internal enum RavenCandleKind { Pillar, Brass, Lantern }

internal readonly record struct RavenCandleSpot(string Name, Vector2 Base, float Height, float Width, RavenCandleKind Kind);

// Design-space (1920x1080) composition: central double-headed lamp, stepped pedestal,
// candles on both sides, offering ring at the lamp's foot (after the bilibili 2D replica).
internal static class RavenLayout
{
    // The raven's centre of mass when its feet grip the finial top at (960, 276).
    internal static readonly Vector2 Perch = new Vector2(960, 276) - RavenBirdArtHooks.Feet;
    internal static readonly Vector2 Altar = new(960, 932);
    internal const float GroundStart = 2f / 3f;
    internal static readonly Rect2 SkySource = new(1024, 380, 2048, 1152);
    internal static readonly Color SkyBase = new(9 / 255f, 10 / 255f, 18 / 255f);
    internal const float SkyOpacity = 0.68f;
    internal static readonly Rect2 Stairs = new(680, 743, 560, 134);
    internal static Rect2 Sky(Vector2 viewport) => new(Vector2.Zero, new Vector2(viewport.X, viewport.Y * GroundStart));
    internal static Rect2 Ground(Vector2 viewport) =>
        new(0, viewport.Y * GroundStart, viewport.X, viewport.Y - viewport.Y * GroundStart);

    internal static readonly Vector2[] Slots = [new(620, 932), new(850, 932), new(1080, 932), new(1310, 932)];
    // Bounds of the body-centre routes in design space, including motion around each anchor.
    internal static readonly Rect2 FlightArea = new(150, 90, 1510, 940);

    // Indices 0-5 light in order (both sides, bottom to top); 6-9 are always lit.
    internal static readonly RavenCandleSpot[] Candles =
    [
        new("B4", new(1182, 828), 92, 30, RavenCandleKind.Pillar), new("B5", new(738, 828), 88, 30, RavenCandleKind.Pillar),
        new("B", new(1124, 790), 76, 28, RavenCandleKind.Pillar), new("B1", new(796, 790), 80, 28, RavenCandleKind.Pillar),
        new("B2", new(1066, 754), 64, 26, RavenCandleKind.Pillar), new("B3", new(854, 754), 68, 26, RavenCandleKind.Pillar),
        new("StickL", new(612, 872), 46, 22, RavenCandleKind.Brass), new("StickR", new(1308, 872), 46, 22, RavenCandleKind.Brass),
        new("LanternL", new(800, 400), 0, 18, RavenCandleKind.Lantern), new("LanternR", new(1120, 400), 0, 18, RavenCandleKind.Lantern)
    ];

    // Broad left bank, low pass over the ring, then fade up the right diagonal.
    internal const int AwayGrab = 10;
    private const float GrabDepth = 1.1f;
    internal static readonly RavenRoutePoint[] AwayRoute =
    [
        new(Perch), new(new(915, 176)), new(new(730, 128)), new(new(525, 111)),
        new(new(371, 109)), new(new(247, 148)), new(new(189, 247), 1.01f),
        new(new(199, 370), 1.03f), new(new(457, 655), 1.08f), new(new(717, 815), GrabDepth),
        new(new(838, 858), GrabDepth),
        new(new(941, 888), GrabDepth, 0.93f), new(new(1118, 860), GrabDepth, 0.74f),
        new(new(1195, 806), GrabDepth, 0.63f), new(new(1307, 729), GrabDepth, 0.47f),
        new(new(1444, 595), GrabDepth, 0.24f), new(new(1632, 421), GrabDepth, 0)
    ];

    // Enter from the left, level off at the release and bank back over the right lamp.
    internal const int ReturnDrop = 4;
    private const float DeliveryDepth = 1.08f;
    internal static readonly RavenRoutePoint[] ReturnRoute =
    [
        new(new(296, 329), DeliveryDepth, 0), new(new(333, 394), DeliveryDepth, 0.14f),
        new(new(518, 580), DeliveryDepth, 0.80f), new(new(789, 804), DeliveryDepth),
        new(new(850, 820), DeliveryDepth),
        new(new(1045, 814), DeliveryDepth), new(new(1140, 783), 1.07f), new(new(1230, 710), 1.05f),
        new(new(1344, 536), 1.02f), new(new(1410, 368)), new(new(1402, 247)),
        new(new(1351, 197)), new(new(1156, 170)), new(new(996, 198)), new(Perch)
    ];

    // First arrival: a short glide in from the right, landing on the finial.
    internal static readonly RavenRoutePoint[] IntroRoute =
        [new(new(1290, 215), 0.5f, 0), new(new(1190, 214), 0.75f, 0.9f), new(new(1060, 222), 0.95f), new(Perch)];
}
