using Godot;
using static SurpriseRaven.Hooks.Raven.RavenStyleHooks;

namespace SurpriseRaven.Hooks.Raven;

// The lamp cap is the coordinate system for the toe pads. The hips are attached
// to the rotating torso, so taking weight on a foot bends the hock above it.
internal static class RavenBirdGripArtHooks
{
    private static readonly Color Toes = new(0.37f, 0.31f, 0.34f);
    private static readonly Vector2[] Claws = [new(-12, 1), new(-8, 2.2f), new(-3, 2.5f), new(7, 1)];
    private static float Step(float turn, bool first) => first
        ? Mathf.SmoothStep(0.055f, 0.46f, turn) : Mathf.SmoothStep(0.53f, 0.94f, turn);
    internal static float Lift(float turn, bool first)
    {
        float u = Step(turn, first);
        return 4 * u * (1 - u);
    }

    internal static Vector2 Pad(float turn, bool first, float lift)
    {
        float u = Step(turn, first);
        var start = first ? new Vector2(-6.5f, 0) : new Vector2(2, -2);
        var end = first ? new Vector2(-2, -2) : new Vector2(6.5f, 0);
        return start.Lerp(end, u) + new Vector2(first ? -3.5f : 3.5f, -10) * lift;
    }

    internal static void Paint(RavenPen body, in RavenBirdPose pose, bool near)
    {
        float turn = pose.PerchTurn, yaw = Mathf.Pi * Mathf.SmoothStep(0, 1, turn);
        bool first = turn < 0.5f ? near : !near;
        float lift = first ? pose.FootLift : pose.FarFootLift, step = Step(turn, first);
        bool marching = pose.March.Active;
        if (marching) lift = near ? pose.March.NearKick : pose.March.FarKick;
        var pad = marching ? (near ? pose.March.NearPad : pose.March.FarPad) : Pad(turn, first, lift);
        var grip = pose.GripToBody == default ? new Transform2D(0, RavenBirdArtHooks.Feet) : pose.GripToBody;
        var foot = body.With(grip);
        float hipX = Mathf.Cos(yaw) * (first ? 2 : 10) + Mathf.Sin(yaw) * (first ? -11 : 11);
        float hipY = Mathf.Lerp(first ? 20 : 18, first ? 18 : 20, Mathf.SmoothStep(0, 1, turn));
        var hip = grip.AffineInverse() * new Vector2(RavenBirdArtHooks.Feet.X + hipX, hipY);
        float bend = marching ? 1 - lift : 1;
        var hock = hip.Lerp(pad, 0.48f) + new Vector2(5 * Mathf.Cos(yaw), -1.5f - 2 * lift) * bend;
        var ankle = pad + new Vector2(1.8f * Mathf.Cos(step * Mathf.Pi), -3.5f - 1.5f * lift) * bend;
        Color skin = near ? Toes : Toes.Darkened(0.35f);
        foot.Stroke([hip, hock, ankle, pad], Ink, 4.4f);
        foot.Stroke([hip, hock, ankle, pad], skin, 2.5f);
        for (int i = 0; i < Claws.Length; i++)
        {
            var toe = Claws[i];
            float turnAxis = Mathf.Cos(step * Mathf.Pi);
            float fan = (i - 1.5f) * 3.8f * Mathf.Sin(step * Mathf.Pi);
            float dx = (toe.X * turnAxis + fan) * (marching ? 1 + 0.17f * lift : 1 - 0.50f * lift);
            var knuckle = pad + new Vector2(dx * 0.61f, toe.Y - 2.8f - lift);
            var tip = pad + new Vector2(dx, toe.Y + (marching ? 0.65f : 2.5f) * lift);
            foot.Stroke([ankle, knuckle, tip], Ink, 3.0f);
            foot.Stroke([ankle, knuckle, tip], skin, 1.65f);
            foot.Stroke([tip, tip + new Vector2(Mathf.Sign(dx) * 0.9f, 1.5f)], RavenBirdArtHooks.Indigo, 1.2f);
        }
    }
}
