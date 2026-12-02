using Godot;
using static SurpriseRaven.Hooks.Raven.RavenBirdArtHooks;
using static SurpriseRaven.Hooks.Raven.RavenStyleHooks;

namespace SurpriseRaven.Hooks.Raven;

// The neck stays rigid. Yaw projects the long profile toward the camera while
// revealing the width across the temples, the far eye and both sides of the bill.
internal static class RavenBirdMarchHeadHooks
{
    private static readonly Vector2[] Mask =
    [
        .. RavenPen.Curve([new(-21, -47), new(-21, -59), new(-13, -66), new(0, -69),
            new(13, -66), new(21, -59), new(21, -47)], 4, false),
        new(25, -37), new(20, -39), new(24, -28), new(18, -30), new(19, -21),
        new(14, -24), new(13, -15), new(8, -19), new(5, -10), new(0, -16),
        new(-5, -10), new(-8, -19), new(-13, -15), new(-14, -24), new(-19, -21),
        new(-18, -30), new(-24, -28), new(-20, -39), new(-25, -37)
    ];

    internal static float Profile(in RavenBirdPose pose) => pose.March.Active ? Mathf.Abs(pose.March.Cos) : 1;
    private static float Front(float profile) => Mathf.Sqrt(Math.Max(0, 1 - profile * profile));
    private static Vector2 Project(float x, float y, float across, float profile, float front) =>
        new(Neck.X + (x - Neck.X) * profile + across * front, y);

    internal static Vector2 BillTip(in RavenBirdPose pose) =>
        new(Neck.X + (BeakTip.X - Neck.X) * Profile(pose), BeakTip.Y);

    internal static Vector2 NearEye(in RavenBirdPose pose)
    {
        float c = Profile(pose);
        return Project(RavenBirdEyeHooks.Center.X, RavenBirdEyeHooks.Center.Y, 13, c, Front(c));
    }

    internal static void Paint(RavenPen pen, in RavenBirdPose pose)
    {
        float profile = Profile(pose), front = Front(profile);
        var temple = Project(-50, 0, 0, profile, front);
        var skull = pen.With(new Transform2D(0, new Vector2(.65f + .35f * front, 1), 0, temple))
            .Faded(Mathf.SmoothStep(.03f, .48f, front));
        skull.Ramp(Mask, Indigo, Shadow, new(-5 * profile, -63), new(0, -25));
        skull.Stroke(Mask, Ink, 2.7f, true);
        foreach (int side in new[] { -1, 1 })
        {
            var cheek = skull.With(new Transform2D(0, new Vector2(side, 1), 0, Vector2.Zero));
            cheek.Fill([new(1, -65), new(9, -65), new(17, -61), new(19, -57), new(13, -60), new(7, -61)], Sheen);
            cheek.Fill([new(5, -40), new(15, -47), new(21, -46), new(17, -39), new(19, -40),
                new(15, -32), new(15, -36), new(9, -31), new(11, -36)], Plumage.Lerp(Sheen, .36f));
            cheek.Fill([new(1, -37), new(11, -39), new(9, -32), new(7, -33), new(5, -26)], Indigo);
        }
        float sideOpacity = 1 - Mathf.SmoothStep(.12f, .90f, 1 - profile);
        if (sideOpacity > .004f)
        {
            var projected = new Transform2D(0, new Vector2(profile, 1), 0, Neck) * new Transform2D(0, -Neck);
            PaintProfile(pen.With(projected).Faded(sideOpacity), pose);
        }
        var face = pen.Faded(Mathf.SmoothStep(.20f, .76f, front));
        var top = Project(-68, -54, 0, profile, front);
        var tip = BillTip(pose);
        var cheekL = Project(-70, -45, -9, profile, front);
        var cheekR = Project(-70, -45, 9, profile, front);
        var chin = Project(-82, -39 + 3 * pose.Beak, 0, profile, front);
        face.Ink([cheekL, chin, cheekR, top], Plumage, 1.8f);
        face.Fill([cheekL, top, tip], new Color(.22f, .24f, .32f));
        face.Fill([top, cheekR, tip], new Color(.22f, .24f, .32f).Darkened(.32f * profile));
        face.Stroke([cheekL, top, cheekR, tip, cheekL], Ink, 1.8f);
        face.Stroke([top, top.Lerp(tip, .68f)], Sheen, 1.05f);
        foreach (var edge in new[] { cheekL, cheekR })
        {
            var nostril = top.Lerp(edge, .48f);
            face.Stroke([nostril, nostril.Lerp(tip, .24f)], Ink, 1.3f);
        }
        var farEye = Project(RavenBirdEyeHooks.Center.X, RavenBirdEyeHooks.Center.Y, -13, profile, front);
        RavenBirdEyeHooks.Paint(pen.At(farEye - RavenBirdEyeHooks.Center).Faded(Mathf.SmoothStep(.48f, .89f, front)),
            pose.Blink, Vector2.Zero);
    }
}
