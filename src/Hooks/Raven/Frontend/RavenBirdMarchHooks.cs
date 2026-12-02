using Godot;

namespace SurpriseRaven.Hooks.Raven;

// A and B identify the same two legs through the half turn. Pads are measured
// from the moving body pivot in the projection of the starting stance.
internal readonly record struct RavenMarchPose(int Axis, float Turn, float Offset, Vector2 A, Vector2 B,
    float KickA, float KickB, float SoleA, float SoleB)
{
    internal bool Active => Axis != 0;
    internal Vector2 NearPad => Turn < .5f ? A : B;
    internal Vector2 FarPad => Turn < .5f ? B : A;
    internal float NearKick => Turn < .5f ? KickA : KickB;
    internal float FarKick => Turn < .5f ? KickB : KickA;
    internal float NearSole => Turn < .5f ? SoleA : SoleB;
    internal float FarSole => Turn < .5f ? SoleB : SoleA;
    internal float Cos => Mathf.Cos(Mathf.Pi * Mathf.SmoothStep(0, 1, Turn));
    internal float Swing => NearKick - FarKick;
}

internal sealed partial class RavenBirdMotion
{
    private const float MarchStep = .53f, MarchTurn = .54f, MarchLength = 4 * MarchStep + MarchTurn;
    private const float MarchLean = .065f, MarchRise = .08f;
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
        float distance = reduced ? 8 : 12;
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
        var first = StepAt(stepTime);
        var second = StepAt(stepTime - 1);
        float height = reduced ? 5 : 15, strength = reduced ? .36f : 1;
        Vector2 Travel(float reach, float kick, Vector2 pad, bool firstLeg)
        {
            // Place the held ankle inside this leg's own reach, measured from
            // its hip with the same lean and rise the torso has at that instant.
            var hip = RavenBirdLegRigHooks.Hip(returning ? 1 : 0, firstLeg) - RavenBirdArtHooks.Feet;
            hip.Y *= 1 + MarchRise * strength;
            hip = hip.Rotated(direction * MarchLean * strength);
            float bodyAtPeak = start + direction * distance * .5f * ((firstLeg ? 0 : 1) + .36f);
            float dy = pad.Y - height - hip.Y;
            float span = RavenBirdLegRigHooks.Upper + RavenBirdLegRigHooks.Lower - (reduced ? 2.3f : .22f);
            float peakX = bodyAtPeak + hip.X + direction * Mathf.Sqrt(Math.Max(0, span * span - dy * dy));
            float swing = peakX - (pad.X + start + direction * distance * .47f);
            return new(start + direction * distance * reach + swing * kick, -height * kick);
        }
        float body = start + direction * distance * .5f * (first.Weight + second.Weight);
        var pivot = Vector2.Right * body;
        return new(axis, turn, axis * body, a + Travel(first.Reach, first.Kick, a, true) - pivot, b + Travel(second.Reach, second.Kick, b, false) - pivot,
            first.Kick * strength + swivelA, second.Kick * strength + swivelB,
            Mathf.SmoothStep(0, .58f, first.Kick), Mathf.SmoothStep(0, .58f, second.Kick));
    }

    private static (float Reach, float Weight, float Kick) StepAt(float phase)
    {
        const float peak = .32f, release = peak + .12f / MarchStep;
        float rise = Mathf.SmoothStep(.02f, peak, phase);
        float fall = Mathf.SmoothStep(release, .90f, phase);
        // All three channels use the same hold. Even the hip stays still while
        // the planted ankle and the outstretched toe frame the kick.
        return (.47f * rise + .53f * fall, .36f * rise + .64f * fall, rise * (1 - fall));
    }

    private static float MarchHeadFocus(float t) => Mathf.SmoothStep(0, .14f, t) * (1 - Mathf.SmoothStep(MarchLength - .20f, MarchLength, t));

    private static RavenMarchPose RecoverMarch(RavenMarchPose cut, float elapsed)
    {
        float endTurn = cut.Turn < .5f ? 0 : 1;
        float turn = Mathf.Lerp(cut.Turn, endTurn, Mathf.SmoothStep(0, .23f, elapsed));
        var fromPivot = Vector2.Right * (cut.Axis * cut.Offset);
        var pivot = fromPivot * (1 - Mathf.SmoothStep(0, .58f, elapsed));
        // Lower a lifted claw first. The other pad stays planted until it is its turn.
        bool firstA = cut.KickA >= cut.KickB;
        (Vector2 Pad, float Kick, float Sole) Plant(bool footA)
        {
            float u = Mathf.Clamp(elapsed / .29f - (footA == firstA ? 0 : 1), 0, 1);
            var from = fromPivot + (footA ? cut.A : cut.B);
            var to = RavenBirdGripArtHooks.Pad(endTurn, footA, 0);
            float weight = Mathf.SmoothStep(0, 1, u);
            float sole = footA ? cut.SoleA : cut.SoleB;
            float lift = Mathf.Clamp(Mathf.Abs(to.X - from.X) / 12, 0, 1) * (1 - sole) * Mathf.Sin(Mathf.Pi * weight);
            var pad = from.Lerp(to, weight) + Vector2.Up * 4 * lift;
            return (pad - pivot, (footA ? cut.KickA : cut.KickB) * (1 - weight) + .25f * lift, sole * (1 - weight));
        }
        var a = Plant(true);
        var b = Plant(false);
        return new(cut.Axis, turn, cut.Axis * pivot.X, a.Pad, b.Pad, a.Kick, b.Kick, a.Sole, b.Sole);
    }
}
