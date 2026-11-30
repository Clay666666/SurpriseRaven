using Godot;

namespace SurpriseRaven.Hooks.Raven;

// The side silhouette narrows while the feet pivot. Show the breast, throat,
// short foreshortened bill and second eye as the bird passes through front view.
internal static class RavenBirdTurnArtHooks
{
    private static readonly Vector2[] Breast = RavenPen.Curve(
        [new(-15, -38), new(5, -40), new(23, -20), new(25, 2), new(10, 22), new(-8, 25), new(-24, 7), new(-26, -14)], 4);
    private static readonly Vector2[] Crown = RavenPen.Curve(
        [new(-19, -52), new(-12, -64), new(3, -66), new(17, -57), new(18, -41), new(8, -27), new(-4, -24), new(-18, -37)], 4);

    internal static void Paint(RavenPen pen, in RavenBirdPose pose)
    {
        float front = pose.TurnFront;
        float width = Mathf.SmoothStep(0.01f, 0.8f, front);
        if (width <= 0.025f) return;
        float side = Math.Max(0.02f, 1 - front);
        var face = pen.With(new Transform2D(0, new Vector2(width / side, 1), 0, Vector2.Zero));
        FrontFoot(face, -8, pose.FarFootLift);
        FrontFoot(face, 7, pose.FootLift);
        face.Ramp(Breast, RavenBirdArtHooks.Indigo, RavenBirdArtHooks.Shadow, new(-12, -32), new(16, 18));
        face.Stroke(Breast, RavenStyleHooks.Ink, 2.3f, true);
        face.Ramp(Crown, RavenBirdArtHooks.Sheen, RavenBirdArtHooks.Plumage, new(-7, -65), new(1, -41));
        face.Stroke(Crown, RavenStyleHooks.Ink, 2, true);
        face.Fill([new(-8, -48), new(0, -51), new(8, -47), new(0, -36)], RavenStyleHooks.Ink);
        face.Fill([new(-7, -48), new(-1, -50), new(0, -40)], RavenBirdArtHooks.Indigo);
        face.Fill([new(-13, -51), new(-9, -52), new(-10, -49)], new Color(0.66f, 0.40f, 0.2f));
        face.Fill([new(9, -52), new(13, -51), new(10, -49)], new Color(0.66f, 0.40f, 0.2f));
        face.Fill([new(-12, -26), new(-6, -22), new(-2, -24), new(5, -20), new(11, -25),
            new(6, -16), new(0, -12), new(1, -19), new(-7, -14)], RavenBirdArtHooks.Indigo);
    }

    private static void FrontFoot(RavenPen pen, float x, float lift)
    {
        float ground = 46 - 7 * lift;
        pen.Stroke([new(x, 17), new(x * 1.2f, ground - 5), new(x * 1.4f, ground)], RavenBirdArtHooks.Indigo, 3);
        pen.Stroke([new(x * 1.2f - 3, ground), new(x * 1.2f, ground - 3), new(x * 1.2f + 3, ground)],
            RavenStyleHooks.Ink, 2);
    }
}
