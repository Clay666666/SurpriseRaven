using Godot;
using static SurpriseRaven.Hooks.Raven.RavenBirdArtHooks;
using static SurpriseRaven.Hooks.Raven.RavenStyleHooks;

namespace SurpriseRaven.Hooks.Raven;

internal static class RavenBirdWingArtHooks
{
    private static readonly Color Underwing = new(0.32f, 0.28f, 0.34f);
    private static readonly Color ReflectedLight = new(0.57f, 0.44f, 0.39f);
    private static readonly Vector2[] Scapula = RavenPen.Curve([new(-0.86f, -0.32f), new(-0.42f, -0.85f),
        new(0.30f, -0.92f), new(1, -0.27f), new(0.83f, 0.45f), new(0.22f, 0.90f),
        new(-0.52f, 0.76f), new(-0.92f, 0.24f)], 3);

    internal static void Paint(RavenPen pen, in RavenBirdPose pose, bool far)
    {
        var wing = new RavenBirdWingRigHooks(pose, far, RavenBirdWingRigHooks.PerchRoot(far));
        Paint(pen.With(wing.WingToBody()), wing, far);
    }

    internal static void Paint(RavenPen pen, in RavenBirdWingRigHooks wing, bool inShadow)
    {
        float dim = inShadow ? 0.32f : 0;
        Color dark = Shadow.Lerp(Underwing, wing.Underside * 0.42f).Darkened(dim);
        Color face = Indigo.Lerp(Sheen, 0.13f).Lerp(Underwing, wing.Underside * 0.85f).Darkened(dim);
        Color ridge = Sheen.Lerp(ReflectedLight, wing.Underside * 0.85f).Darkened(dim);
        for (int i = 0; i < 6; i++)
        {
            var feather = wing.Primary(i);
            FeatherVanes(pen, feather, face.Lerp(dark, i % 2 == 0 ? 0.33f : 0.49f),
                dark, ridge.Lerp(face, 0.56f), shaft: i < 4);
        }
        for (int i = 4; i >= 0; i--)
            FeatherVanes(pen, wing.Secondary(i), face.Lerp(dark, 0.17f), dark, ridge.Lerp(face, 0.48f), shaft: false);
        // The palm carries the overlapping bases of all six primaries. Only
        // the outer fingers separate in the air; the inner fan stays joined.
        var left = wing.Primary(0);
        for (int i = 1; i < 6; i++)
        {
            var right = wing.Primary(i);
            Vector2 l = left.Bend.Lerp(left.Tip, 0.08f), r = right.Bend.Lerp(right.Base, 0.1f);
            ShadeStrip(pen, left.Base, right.Base, l, r, face, dark.Lerp(face, 0.30f));
            pen.Fill([left.Base.Lerp(right.Base, 0.35f), left.Base.Lerp(l, 0.70f), l,
                right.Base.Lerp(r, 0.63f)], face.Lerp(dark, 0.23f));
            left = right;
        }

        var a = wing.Shoulder;
        var b = wing.Elbow;
        var c = wing.Wrist;
        var d = wing.Hand;
        Coverts(pen, c, d, face, dark, ridge);
        Coverts(pen, b, c, face, dark, ridge);
        Coverts(pen, a, b, face, dark, ridge);
        Trace(pen, [a.Lip, a.Lead, b.Lead, c.Lead, d.Lead], Ink, 2.25f);
        Trace(pen, [a.Ridge, b.Ridge, c.Ridge.Lerp(b.Ridge, 0.36f)], ridge.Lerp(face, 0.25f), 1.35f);

        // Rounded scapular coverts overlap the inside of the first section.
        // Their thick leading rim stays on the shoulder at every wing angle.
        var root = a.Lead;
        var arm = b.Lead - root;
        var along = arm.LengthSquared() > 0.01f ? arm.Normalized() : Vector2.Right;
        var across = new Vector2(-along.Y, along.X);
        var cap = pen.With(new Transform2D(along * (8 + 0.22f * arm.Length()),
            across * (5.4f + 0.13f * a.Chord.Length()), root + along * 4.0f));
        cap.Ramp(Scapula, ridge.Lerp(face, 0.48f), face.Lerp(dark, 0.51f), new(-0.4f, -0.8f), new(0.2f, 0.8f));
        var crown = root.Lerp(b.Ridge, 0.19f);
        ShadeStrip(pen, crown - new Vector2(2, 2), crown.Lerp(b.Ridge, 0.31f),
            crown.Lerp(b.Back, 0.32f), crown.Lerp(b.Back, 0.50f), ridge.Lerp(face, 0.54f), face);
        Trace(pen, [root + new Vector2(-4, 5), root + new Vector2(-4, -1), root + new Vector2(0, -5)],
            dark, 1.6f);
    }

    private static void Coverts(RavenPen pen, RavenWingSection a, RavenWingSection b, Color face, Color dark, Color ridge)
    {
        // Each cross-section has a separate top, trailing face and rolled edge.
        // Triangles remain drawable where forearm and wrist overlap in projection.
        ShadeStrip(pen, a.Lip, b.Lip, a.Lead, b.Lead, dark, face);
        ShadeStrip(pen, a.Lead, b.Lead, a.Ridge, b.Ridge, face, ridge.Lerp(face, 0.32f));
        ShadeStrip(pen, a.Ridge, b.Ridge, a.Back, b.Back, face, dark);
        for (int i = 1; i <= 3; i++)
        {
            float t = i / 4f;
            var top = a.Ridge.Lerp(b.Ridge, t);
            var back = a.Back.Lerp(b.Back, t);
            var along = (b.Ridge - a.Ridge) * 0.10f;
            pen.Fill([top.Lerp(back, 0.19f) - along, top.Lerp(back, 0.28f) + along,
                top.Lerp(back, 0.80f) + along * 1.3f, top.Lerp(back, 0.57f)],
                face.Lerp(ridge, 0.27f));
        }
    }

    private static void ShadeStrip(RavenPen pen, Vector2 a, Vector2 b, Vector2 c, Vector2 d,
        Color outer, Color inner)
    {
        pen.Shade([a, b, c], [outer, outer, inner]);
        pen.Shade([b, d, c], [outer, inner, inner]);
    }

    private static void FeatherVanes(RavenPen pen, RavenWingBlade blade, Color lit, Color dark, Color glint, bool shaft)
    {
        Vector2 root = blade.Base, bend = blade.Bend, tip = blade.Tip;
        var axis = tip - root;
        var forward = axis.Normalized();
        var across = new Vector2(-forward.Y, forward.X);
        float bendLimit = 0.33f * axis.Length();
        bend = root + axis * 0.53f + across * Mathf.Clamp((bend - root).Dot(across), -bendLimit, bendLimit);
        var w = across * blade.Breadth;
        var notch = bend.Lerp(tip, 0.57f);
        // The dark edge is feather geometry too. It keeps its true thickness
        // when the preview's outer canvas matrix passes edge-on through a bank.
        pen.Fill([root - w * 0.48f, bend - w * 0.82f, notch - w * 0.55f, tip,
            notch + w * 0.71f, bend + w, root + w * 0.49f], Ink.Lerp(dark, 0.38f));
        pen.Ramp([root - w * 0.36f, bend - w * 0.67f, notch - w * 0.45f, tip, bend, root],
            lit, dark.Lerp(lit, 0.28f), bend, tip);
        pen.Ramp([root, bend, tip, notch + w * 0.56f, bend + w * 0.87f, root + w * 0.36f],
            dark.Lerp(lit, 0.42f), dark, root, tip);
        if (shaft) Trace(pen, [root.Lerp(bend, 0.18f), bend, bend.Lerp(tip, 0.67f)], glint, 0.95f);
    }

    private static void Trace(RavenPen pen, Vector2[] points, Color color, float width)
    {
        for (int i = 1; i < points.Length; i++)
        {
            var a = points[i - 1];
            var b = points[i];
            var axis = (b - a).Normalized();
            var edge = new Vector2(-axis.Y, axis.X) * (width / 2);
            pen.Fill([a - edge, b - edge, b + edge, a + edge], color);
        }
    }
}
