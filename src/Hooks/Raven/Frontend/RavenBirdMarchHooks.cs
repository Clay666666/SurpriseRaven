using Godot;

namespace SurpriseRaven.Hooks.Raven;

// A and B identify the same two legs through the half turn. Pads are measured
// from the moving body pivot in the projection of the starting stance.
internal readonly record struct RavenMarchPose(int Axis, float Turn, float Offset, Vector2 A, Vector2 B, float KickA, float KickB)
{
    internal bool Active => Axis != 0;
    internal Vector2 NearPad => Turn < .5f ? A : B;
    internal Vector2 FarPad => Turn < .5f ? B : A;
    internal float NearKick => Turn < .5f ? KickA : KickB;
    internal float FarKick => Turn < .5f ? KickB : KickA;
    internal float Cos => Mathf.Cos(Mathf.Pi * Mathf.SmoothStep(0, 1, Turn));
    internal float Swing => NearKick - FarKick;
}

internal sealed partial class RavenBirdMotion
{
    private const float MarchStep = .53f, MarchTurn = .54f, MarchLength = 4 * MarchStep + MarchTurn;
    private int _marchAxis;
    private RavenMarchPose _cutMarch;
    private float _marchRecovery;

    private void EndMarch()
    {
        if (IdleAction != RavenIdleAction.March || !_pose.March.Active) return;
        if (_actionTime >= MarchLength) FinishMarch(-_marchAxis);
        else
        {
            _cutMarch = _pose.March;
            _marchRecovery = 0;
        }
    }

    private void FinishMarch(int side)
    {
        _perchFacing = side;
        Facing = _pose.WingFacing = side;
        _pose.PerchTurn = _pose.TurnFront = 0;
        _pose.March = _cutMarch = default;
    }

    private void ClearPerchGestures()
    {
        ClearHop();
        _pose.March = _cutMarch = default;
    }

    private void UpdateMarch(float dt)
    {
        if (IdleAction == RavenIdleAction.March)
        {
            if (!_pose.March.Active) _marchAxis = _perchFacing;
            _pose.March = MarchAt((float)_actionTime, _marchAxis, ReducedMotion);
        }
        else if (_cutMarch.Active)
        {
            _marchRecovery += dt;
            if (_marchRecovery >= .58f) { FinishMarch(_cutMarch.Axis * (_cutMarch.Turn < .5f ? 1 : -1)); return; }
            _pose.March = RecoverMarch(_cutMarch, _marchRecovery);
        }
        else return;
        Facing = _pose.WingFacing = _pose.March.Axis * _pose.March.Cos;
        _pose.PerchTurn = _pose.March.Turn;
        _pose.TurnFront = 1 - Mathf.Abs(Facing);
    }

    private static RavenMarchPose MarchAt(float t, int axis, bool reduced)
    {
        float distance = reduced ? 12 : 22;
        float turn = Mathf.Clamp((t - 2 * MarchStep) / MarchTurn, 0, 1);
        // Pivot first on one forefoot and then the other. The supporting pad
        // has no displacement until the opposite foot is back on the bronze.
        float swivelA = RavenBirdGripArtHooks.Lift(turn, true) * (reduced ? .17f : .34f);
        float swivelB = RavenBirdGripArtHooks.Lift(turn, false) * (reduced ? .17f : .34f);
        var a = RavenBirdGripArtHooks.Pad(turn, true, swivelA);
        var b = RavenBirdGripArtHooks.Pad(turn, false, swivelB);
        bool returning = t >= 2 * MarchStep + MarchTurn;
        float stepTime = Mathf.Clamp(returning ? t - 2 * MarchStep - MarchTurn : t, 0, 2 * MarchStep) / MarchStep;
        float direction = returning ? 1 : -1;
        float start = returning ? -distance : 0;
        float first = Mathf.Clamp(stepTime, 0, 1), second = Mathf.Clamp(stepTime - 1, 0, 1);
        float kickA = Kick(first), kickB = Kick(second);
        Vector2 Travel(float phase, float kick) => new(start + direction * (distance * Mathf.SmoothStep(.04f, .86f, phase)
            + (reduced ? 8 : 34) * kick), -(reduced ? 5 : 15) * kick);
        float body = start + direction * distance * .5f * (Mathf.SmoothStep(.22f, .98f, first) + Mathf.SmoothStep(.22f, .98f, second));
        var pivot = Vector2.Right * body;
        return new(axis, turn, axis * body, a + Travel(first, kickA) - pivot, b + Travel(second, kickB) - pivot,
            kickA * (reduced ? .36f : 1) + swivelA, kickB * (reduced ? .36f : 1) + swivelB);
    }

    private static float Kick(float u) => Mathf.SmoothStep(.02f, .32f, u) * (1 - Mathf.SmoothStep(.49f, .88f, u));

    private static float MarchHeadFocus(float t) => Mathf.SmoothStep(0, .14f, t) * (1 - Mathf.SmoothStep(MarchLength - .20f, MarchLength, t));

    private static RavenMarchPose RecoverMarch(RavenMarchPose cut, float elapsed)
    {
        float endTurn = cut.Turn < .5f ? 0 : 1;
        float turn = Mathf.Lerp(cut.Turn, endTurn, Mathf.SmoothStep(0, .23f, elapsed));
        var fromPivot = Vector2.Right * (cut.Axis * cut.Offset);
        var pivot = fromPivot * (1 - Mathf.SmoothStep(0, .58f, elapsed));
        // Lower a lifted claw first. The other pad stays planted until it is its turn.
        bool firstA = cut.KickA >= cut.KickB;
        (Vector2 Pad, float Kick) Plant(bool footA)
        {
            float u = Mathf.Clamp(elapsed / .29f - (footA == firstA ? 0 : 1), 0, 1);
            var from = fromPivot + (footA ? cut.A : cut.B);
            var to = RavenBirdGripArtHooks.Pad(endTurn, footA, 0);
            float lift = Mathf.Clamp(Mathf.Abs(to.X - from.X) / 12, 0, 1) * Kick(u);
            var pad = from.Lerp(to, Mathf.SmoothStep(0, 1, u)) + Vector2.Up * 4 * lift;
            return (pad - pivot, (footA ? cut.KickA : cut.KickB) * (1 - u) + .25f * lift);
        }
        var a = Plant(true);
        var b = Plant(false);
        return new(cut.Axis, turn, cut.Axis * pivot.X, a.Pad, b.Pad, a.Kick, b.Kick);
    }
}
