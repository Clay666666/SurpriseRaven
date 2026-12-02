using Godot;

namespace SurpriseRaven.Hooks.Raven;

// Design-space lengths measured against the standing raven. The grip basis is
// rigid in world space, so body breathing and crouching move the hip without
// scaling either leg bone.
internal static class RavenBirdLegRigHooks
{
    internal const float Upper = 11.75f, Lower = 14.25f;

    internal static Vector2 Hip(float turn, bool first)
    {
        float u = Mathf.SmoothStep(0, 1, turn), yaw = Mathf.Pi * u;
        float along = Mathf.Lerp(first ? 0 : 7, first ? 7 : 0, u);
        float x = Mathf.Cos(yaw) * along + Mathf.Sin(yaw) * (first ? -9.5f : 9.5f);
        return new Vector2(x + RavenBirdArtHooks.Feet.X, Mathf.Lerp(first ? 21 : 19, first ? 19 : 21, u));
    }

    internal static (Vector2 Hip, Vector2 Hock) Solve(Vector2 socket, Vector2 ankle, float turn)
    {
        Vector2 reach = ankle - socket;
        float length = reach.Length();
        Vector2 along = length > .0001f ? reach / length : Vector2.Down;
        float d = Mathf.Clamp(length, Lower - Upper + .0001f, Lower + Upper);
        float upperProjection = (d * d + Upper * Upper - Lower * Lower) / (2 * d);
        float bend = Mathf.Sqrt(Math.Max(0, Upper * Upper - upperProjection * upperProjection));
        // In the front view the hock passes behind the shin. Extend the hip
        // under the breast while pivoting so the bend can change sides smoothly.
        float side = Mathf.Cos(Mathf.Pi * Mathf.SmoothStep(0, 1, turn));
        float across = bend * side;
        float lowerAlong = Mathf.Sqrt(Math.Max(0, Lower * Lower - across * across));
        float upperAlong = Mathf.Sqrt(Math.Max(0, Upper * Upper - across * across));
        var hock = ankle - along * lowerAlong + new Vector2(along.Y, -along.X) * across;
        return (ankle - along * (lowerAlong + upperAlong), hock);
    }
}
