using Godot;
using static SurpriseRaven.Hooks.Raven.RavenStyleHooks;

namespace SurpriseRaven.Hooks.Raven;

internal static class RavenBirdEyeHooks
{
    internal static readonly Vector2 Center = new(-63, -53);
    internal static float CheekShift(float shake) => 5.5f * shake;
    private static readonly Vector2[] Aperture = RavenPen.Curve(
        [new(-69.4f, -53), new(-65.7f, -56.9f), new(-60.2f, -56.1f), new(-56.9f, -54), new(-60.7f, -49.3f), new(-65.5f, -49.6f)], 3);
    private static readonly Vector2[] Iris = Ellipse(Center, 2.8f, 2.7f, 16)[..^1];
    private static readonly Vector2[] Pupil = Ellipse(Center, 1.8f, 2.0f, 12)[..^1];
    private static readonly Vector2[] Glint = Ellipse(Center + new Vector2(-0.85f, -1), 0.88f, 0.8f, 8)[..^1];
    internal static readonly (Vector2 Inward, float Clearance)[] Limits = EyeLimits();
    internal const float PointerGain = 0.0125f;

    internal static Vector2 Offset(Transform2D headToViewport, Vector2? pointer)
    {
        if (pointer is not { } position || !position.IsFinite() || !headToViewport.IsFinite()
            || Mathf.IsZeroApprox(headToViewport.Determinant()))
            return Vector2.Zero;

        var fromCenter = position - headToViewport * Center;
        var offset = headToViewport.AffineInverse().BasisXform(fromCenter) * PointerGain;
        if (!offset.IsFinite()) return Vector2.Zero;

        float fraction = 1f;
        foreach (var (inward, clearance) in Limits)
        {
            float towardEdge = -inward.Dot(offset);
            if (towardEdge > clearance) fraction = Math.Min(fraction, clearance / towardEdge);
        }
        return offset * fraction;
    }

    internal static void Paint(RavenPen pen, float blink, Vector2 offset)
    {
        var lid = pen.With(new Transform2D(0, new Vector2(1, 1 - 0.88f * blink), 0, Center) * new Transform2D(0, -Center));
        lid.Fill(Aperture, new Color(0.69f, 0.42f, 0.18f));
        var gaze = lid.At(offset);
        gaze.Fill(Iris, new Color(0.37f, 0.205f, 0.091f));
        gaze.Fill(Pupil, Ink);
        if (blink < 0.5f) gaze.Fill(Glint, Cream);
    }

    private static (Vector2 Inward, float Clearance)[] EyeLimits()
    {
        var marks = Iris.Concat(Pupil).Concat(Glint).ToArray();
        var limits = new (Vector2, float)[Aperture.Length];
        for (int index = 0; index < Aperture.Length; index++)
        {
            var start = Aperture[index];
            var edge = Aperture[(index + 1) % Aperture.Length] - start;
            var inward = new Vector2(-edge.Y, edge.X).Normalized();
            if (inward.Dot(Center - start) < 0) inward = -inward;
            float clearance = marks.Min(point => inward.Dot(point - start));
            limits[index] = (inward, Math.Max(0, clearance - 0.05f));
        }
        return limits;
    }
}
