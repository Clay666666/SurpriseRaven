using Godot;

namespace SurpriseRaven.Hooks.Raven;

// Solve the two bones in the rigid grip basis. Breathing above the finial does
// not stretch the bones or move a planted toe pad.
internal static class RavenBirdGripArtHooks
{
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

    internal static RavenBirdFoot Standing(in RavenBirdPose pose, bool near)
    {
        float turn = pose.PerchTurn;
        bool first = turn < 0.5f ? near : !near;
        float step = Step(turn, first), turnAxis = Mathf.Cos(step * Mathf.Pi);
        var march = pose.March;
        float lift = first ? pose.FootLift : pose.FarFootLift;
        if (march.Active) lift = near ? march.NearKick : march.FarKick;
        var pad = march.Active ? (near ? march.NearPad : march.FarPad) : Pad(turn, first, lift);
        var grip = pose.GripToBody == default ? new Transform2D(0, RavenBirdArtHooks.Feet) : pose.GripToBody;
        var socket = grip.AffineInverse() * RavenBirdLegRigHooks.Hip(turn, first);
        float fold = march.Active ? 1 - lift : 1;
        float open = near ? march.NearSole : march.FarSole;
        var ankle = pad + new Vector2(1.8f * turnAxis, -3.5f - 1.5f * lift) * (fold * (1 - open));
        var (hip, hock) = RavenBirdLegRigHooks.Solve(socket, ankle, turn);
        float extension = march.Active ? 1 + .17f * lift : 1 - .50f * lift;
        float fan = -1.5f * 3.8f * Mathf.Sin(step * Mathf.Pi);
        var axis = pad + new Vector2(-12 * turnAxis * extension + fan, 1 + (march.Active ? .65f : 2.5f) * lift) - ankle;
        var shin = ankle - hock;
        var rightAngle = new Vector2(-shin.Y, shin.X) * turnAxis;
        float length = Mathf.Clamp(axis.Length() / 13.7f, .55f, 1.24f);
        var forward = axis.Rotated(axis.AngleTo(rightAngle) * open).Normalized();
        var across = new Vector2(-forward.Y, forward.X);
        if (across.Dot(shin) < 0) across = -across;
        return new(grip, hip, hock, ankle, pad, forward, across, length, open, 0, near);
    }

    internal static RavenBirdFoot Flying(in RavenBirdPose pose, bool near)
    {
        var leg = Standing(pose, near);
        // The first and last flight silhouettes meet the perched pose before
        // switching painters. The landing flare opens the tucked toes again.
        float tuck = Mathf.SmoothStep(.35f, 1, pose.Flight) * (1 - Mathf.Clamp(pose.Legs, 0, 1));
        if (tuck <= 0) return leg;
        var inverse = leg.Grip.AffineInverse();
        var offset = near ? Vector2.Zero : new Vector2(8, -2);
        var socket = leg.Hip.Lerp(inverse * (new Vector2(4, 20) + offset), tuck);
        var ankle = leg.Ankle.Lerp(inverse * (new Vector2(24, 22) + offset), tuck);
        var (hip, hock) = RavenBirdLegRigHooks.Solve(socket, ankle, pose.PerchTurn);
        var tuckedAxis = inverse.BasisXform(new Vector2(5, 4)).Normalized();
        float rotation = leg.Forward.AngleTo(tuckedAxis) * tuck;
        return leg with { Hip = hip, Hock = hock, Ankle = ankle, Pad = leg.Pad.Lerp(ankle, tuck),
            Forward = leg.Forward.Rotated(rotation), Across = leg.Across.Rotated(rotation),
            Length = Mathf.Lerp(leg.Length, .56f, tuck), Open = leg.Open * (1 - tuck), Tuck = tuck };
    }

    internal static void Paint(RavenPen body, in RavenBirdPose pose, bool near) => Standing(pose, near).Paint(body);
}
