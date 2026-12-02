using Godot;
using static SurpriseRaven.Hooks.Raven.RavenBirdArtHooks;
using static SurpriseRaven.Hooks.Raven.RavenStyleHooks;

namespace SurpriseRaven.Hooks.Raven;

internal static class RavenBirdTurnArtHooks
{
    // Elliptical sections from the nape through the belly, in side-view units.
    // Projecting their radii keeps the keel and shoulders broad in the front view.
    private static readonly (float Y, float X, float Length, float Width)[] Sections =
    [
        (-38, -30, 6, 6), (-34, -16, 29, 15), (-24, -4, 45, 23),
        (-9, 2, 53, 27), (3, 4, 53, 28), (14, 0, 43, 25),
        (23, -6, 27, 18), (27, -11, 9, 8)
    ];
    private static readonly Vector2 WingRoot = new(-30, -18), TailRoot = new(38, 2);
    private static readonly Vector2[] BackCoverts =
        [new(-32, -27), new(-12, -32), new(10, -26), new(26, -17), new(42, -9),
         new(18, -15), new(26, -8), new(0, -15), new(7, -9), new(-16, -18)];
    private static readonly Vector2[] BellyCoverts =
        [new(-39, -3), new(-23, 7), new(-26, 0), new(-3, 12), new(-9, 6),
         new(20, 14), new(9, 16), new(17, 18), new(-5, 23), new(-24, 17)];

    private readonly record struct View(float Cos, float Sin, float Shift)
    {
        internal static View At(float turn)
        {
            float yaw = Mathf.Pi * Mathf.SmoothStep(0, 1, turn);
            return new(Mathf.Cos(yaw), Mathf.Sin(yaw), 3.5f * Mathf.Sin(turn * Mathf.Tau));
        }
        internal Vector2 Point(Vector2 side, float across = 0) =>
            new(Feet.X + Shift + (side.X - Feet.X) * Cos + across * Sin, side.Y);

        internal Transform2D Around(Vector2 local, Vector2 projected, Vector2 x, Vector2 y) =>
            new Transform2D(x, y, projected) * new Transform2D(0, -local);
    }

    internal static Vector2 NeckAt(float turn) => View.At(turn).Point(Neck);

    private static readonly Vector2[] FlightBreast = RavenPen.Curve(
        [new(-15, -38), new(5, -40), new(23, -20), new(25, 2), new(10, 22), new(-8, 25), new(-24, 7), new(-26, -14)], 4);

    internal static void PaintFlightBreast(RavenPen pen, float front)
    {
        float width = Mathf.SmoothStep(0.01f, 0.8f, front);
        if (width <= 0.025f) return;
        var face = pen.With(new Transform2D(0, new Vector2(width / Math.Max(0.02f, 1 - front), 1),
            0, new Vector2(Feet.X * front, 0)));
        face.Ramp(FlightBreast, Indigo, Shadow, new(-12, -32), new(16, 18));
        face.Stroke(FlightBreast, Ink, 2.3f, true);
    }

    internal static void Paint(RavenPen pen, in RavenBirdPose pose)
    {
        var view = View.At(pose.PerchTurn);
        var root = view.Point(TailRoot);
        var tail = view.Around(TailRoot, root, new Vector2(view.Cos, -0.23f * view.Sin),
            new Vector2(0.65f * view.Sin, 1));
        PaintTail(pen.With(tail).Around(TailRoot, pose.Tail));
        PaintWing(pen, view, pose, near: false, shadow: true);
        RavenBirdGripArtHooks.Paint(pen, pose, near: false);
        var foot = RavenBirdGripArtHooks.Standing(pose, near: true);
        bool raised = pose.March.NearKick > .05f;
        foot.PaintShank(pen);
        if (!raised) foot.PaintPalm(pen);
        Torso(pen, view);
        if (raised) foot.PaintPalm(pen);
        // Both shoulder ridges are visible from the front. Reveal the back
        // wing before the depth ordering swaps, so the lit face stays continuous.
        float exposed = Mathf.SmoothStep(0.70f, 0.985f, view.Sin);
        if (exposed > 0.004f) PaintWing(pen.Faded(exposed), view, pose, near: false, shadow: false);
        if (!RavenBirdWingRigHooks.OverHead(pose)) PaintWing(pen, view, pose, near: true, shadow: false);
    }

    internal static void PaintNearWing(RavenPen pen, in RavenBirdPose pose) =>
        PaintWing(pen, View.At(pose.PerchTurn), pose, near: true, shadow: false);

    private static void Torso(RavenPen pen, View view)
    {
        Vector2[] rim = new Vector2[Sections.Length * 2];
        for (int i = 0; i < Sections.Length; i++)
        {
            var (y, x, length, width) = Sections[i];
            var center = view.Point(new Vector2(x, y));
            float radius = Mathf.Sqrt(Mathf.Pow(length * view.Cos, 2) + Mathf.Pow(width * view.Sin, 2));
            rim[i] = center + Vector2.Left * radius;
            rim[^(i + 1)] = center + Vector2.Right * radius;
        }
        var chest = RavenPen.Curve(rim, 3);
        pen.Ramp(chest, Indigo, Shadow, view.Point(new(-12, -33), -12), view.Point(new(4, 22), 12));
        // Dorsal coverts follow the long axis. Their foreshortened ends sit
        // behind the hackles when the bird presents the front of its chest.
        var vane = new Vector2(view.Cos + 0.15f * view.Sin, 0);
        var plumage = pen.With(view.Around(Feet, view.Point(Feet, -12), vane, Vector2.Down));
        plumage.Fill(BackCoverts, Indigo.Lerp(Sheen, 0.31f));
        plumage.Fill(BellyCoverts, Plumage.Lerp(Indigo, 0.25f));
        pen.Stroke(chest, Ink, 2.7f, true);
        // Two rows of tapering hackles wrap over the rounded breast. The farther
        // roots tuck behind the nearer row as the keel turns towards the lamp.
        for (int row = 0; row < 2; row++)
        for (int i = -2; i <= 2; i++)
        {
            float across = i * (row == 0 ? 7 : 6);
            float y = -16 + row * 14 - 1.1f * Mathf.Abs(i);
            float x = -43 + 2.4f * i * i + row * 2 + 4 * i;
            var at = view.Point(new Vector2(x, y), across);
            var outside = new Vector2(i * view.Sin - 2.7f * view.Cos, 0);
            pen.Fill([at + new Vector2(-3.2f, -3), at + new Vector2(3.4f, -3),
                at + outside + new Vector2(1, 3), at + outside + new Vector2(0, 7)],
                row == 0 ? Plumage.Lerp(Sheen, 0.22f) : Indigo.Darkened(0.22f));
        }
    }

    private static void PaintWing(RavenPen pen, View view, in RavenBirdPose pose, bool near, bool shadow)
    {
        float flank = (view.Cos >= 0 ? 1 : -1) * (near ? 1 : -1);
        // When viewed side-on the far wing is tucked entirely behind the body.
        float offset = near ? 0 : -4 * Mathf.Abs(view.Cos);
        var shoulder = view.Point(WingRoot + new Vector2(near ? 0 : 9, offset), flank * 18);
        var along = new Vector2(view.Cos + flank * 0.19f * view.Sin, 0.37f * view.Sin);
        var thickness = new Vector2(-flank * 0.84f * view.Sin, 1 - 0.23f * view.Sin);
        var wing = pen.With(view.Around(WingRoot, shoulder, along, thickness));
        var bones = new RavenBirdWingRigHooks(pose, far: !near, WingRoot);
        float swing = (near ? 1 : -1) * .13f * pose.March.Swing;
        RavenBirdWingArtHooks.Paint(wing.Around(WingRoot, swing - 0.12f * pose.Ruffle), bones, shadow);
    }
}
