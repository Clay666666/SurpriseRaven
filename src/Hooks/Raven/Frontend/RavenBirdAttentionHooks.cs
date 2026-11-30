using Godot;

namespace SurpriseRaven.Hooks.Raven;

internal enum RavenIdleAction { None, Listen, ShiftFoot, Preen }

internal sealed partial class RavenBirdMotion
{
    private double _behindTime, _turnTime = -1, _quietTime, _actionTime, _actionLength;
    private int _perchFacing = 1;
    private float _turnFrom;
    private Vector2? _lastPointer;
    private RavenIdleAction _previousAction;
    internal bool Turning => _turnTime >= 0;
    internal RavenIdleAction IdleAction { get; private set; }
    internal Vector2 PupilOffset { get; private set; }

    internal void ForgetPointer()
    {
        _lastPointer = null;
        _behindTime = 0;
    }

    private void ResetAttention()
    {
        ForgetPointer();
        _turnTime = -1;
        _perchFacing = 1;
        EndIdle();
    }

    private void EndIdle()
    {
        IdleAction = RavenIdleAction.None;
        _quietTime = Next(6, 12);
    }

    private void UpdatePerched(float dt, Vector2? pointer)
    {
        _idle += dt;
        _amp = Lag(_amp, 0, dt, 0.1f);
        _speed = _accel = 0;
        _pose.Flight = Lag(_pose.Flight, 0, dt, 0.1f);
        _pose.Lift = Lag(_pose.Lift, 0.15f, dt, 0.08f);
        _pose.Fold = Lag(_pose.Fold, 1, dt, 0.08f);
        _pose.Legs = Lag(_pose.Legs, 0, dt, 0.1f);
        _pitch = Lag(_pitch, 0, dt, 0.1f);
        Depth = Lag(Depth, 1, dt, 0.1f);
        _crouch = Math.Max(0, _crouch - dt);
        _pose.Crouch = Lag(_pose.Crouch, _crouch > 0 ? 1 : 0, dt, 0.08f);
        if (!ReducedMotion) Alpha = Lag(Alpha, 1, dt, 0.1f);

        bool watching = Settled && _crouch <= 0 && (!ReducedMotion || _alphaTo > 0);
        if (!watching || pointer is { } p && !p.IsFinite()) pointer = null;
        bool moved = pointer is { } mouse && (_lastPointer is not { } previous || mouse.DistanceSquaredTo(previous) > 16);
        if (pointer is null) ForgetPointer();
        else if (moved) _lastPointer = pointer;
        UpdatePerchTurn(dt, pointer);

        if (!watching || ReducedMotion || moved || Turning || _behindTime > 0)
        {
            if (IdleAction != RavenIdleAction.None) EndIdle();
            if (moved && _quietTime < 6) _quietTime = Next(6, 12);
        }
        else if (IdleAction != RavenIdleAction.None)
        {
            if ((_actionTime += dt) >= _actionLength) EndIdle();
        }
        else if ((_quietTime -= dt) <= 0)
        {
            int first = _random.Next(1, 4);
            if ((RavenIdleAction)first == _previousAction) first = first % 3 + 1;
            IdleAction = _previousAction = (RavenIdleAction)first;
            _actionTime = 0;
            _actionLength = IdleAction == RavenIdleAction.Preen ? 1.75 : 1.15;
        }

        float gesture = IdleAction == RavenIdleAction.None ? 0 : Mathf.Pow(Mathf.Sin(Mathf.Pi * (float)(_actionTime / _actionLength)), 2);
        Vector2 eyeCenter = Transform * RavenBirdArtHooks.HeadTransform(_pose) * RavenBirdEyeHooks.Center;
        var sight = pointer.GetValueOrDefault(eyeCenter) - eyeCenter;
        float behind = Mathf.SmoothStep(16, 220, sight.X * _perchFacing);
        float pitch = -Mathf.Clamp(sight.Y / (Mathf.Abs(sight.X) * 0.6f + 150), -1, 1) * 0.52f;
        float yaw = behind * 0.52f;
        var reach = new Vector2(behind * 4 - Mathf.SmoothStep(12, 260, -sight.X * _perchFacing) * 4, 0);
        float foot = Turning ? Mathf.Max(0, Mathf.Sin(TurnFraction * Mathf.Tau)) : 0;
        float farFoot = Turning ? Mathf.Max(0, -Mathf.Sin(TurnFraction * Mathf.Tau)) : 0;
        float ruffle = 0, tail = 0;
        switch (IdleAction)
        {
            case RavenIdleAction.Listen:
                pitch += 0.43f * gesture; yaw += 0.28f * gesture;
                reach += new Vector2(-7, -3) * gesture;
                break;
            case RavenIdleAction.ShiftFoot:
                foot = gesture; tail = -0.13f * gesture;
                break;
            case RavenIdleAction.Preen:
                pitch = Mathf.Lerp(pitch, -1.98f, gesture);
                yaw = Mathf.Lerp(yaw, 0.85f, gesture);
                reach += new Vector2(8, -8) * gesture;
                ruffle = gesture * (0.66f + 0.34f * Mathf.Sin((float)_actionTime * 18));
                break;
        }
        if (ReducedMotion) { pitch *= 0.24f; yaw *= 0.25f; reach *= 0.2f; }
        _pose.Head = Lag(_pose.Head, _crouch > 0 ? -0.32f : pitch, dt, 0.19f);
        _pose.Yaw = Lag(_pose.Yaw, yaw, dt, 0.19f);
        _pose.NeckOffset = _pose.NeckOffset.Lerp(reach, 1 - Mathf.Exp(-dt / 0.16f));
        _pose.FootLift = Lag(_pose.FootLift, foot, dt, 0.065f);
        _pose.FarFootLift = Lag(_pose.FarFootLift, farFoot, dt, 0.065f);
        _pose.Tail = Lag(_pose.Tail, tail, dt, 0.15f);
        if ((_nextBlink -= dt) <= 0) _nextBlink = Next(3, 5.5f);
        _pose.Blink = Mathf.SmoothStep(0, 1, 1 - Mathf.Abs((float)(_nextBlink - 0.09) / 0.09f));
        if ((_nextRuffle -= dt) <= 0) _nextRuffle = Next(6, 10);
        if (_nextRuffle < 0.35 && !ReducedMotion && !Turning) ruffle = Math.Max(ruffle, Mathf.Sin((float)(_nextRuffle / 0.35) * Mathf.Pi));
        _pose.Ruffle = Lag(_pose.Ruffle, ruffle, dt, 0.045f);
        Rotation = (_pitch - 0.08f * _pose.Crouch + 0.035f * (foot - farFoot)) * Facing;
        float breathe = Mathf.Sin((float)(_idle * Mathf.Tau / 3.4)) * (ReducedMotion ? 0.35f : 1.5f) * (1 - _pose.Flight);
        _bob = 0;
        Position = PerchPoint + new Vector2(1.7f * (foot - farFoot), breathe + 5 * _pose.Crouch);
    }

    private float TurnFraction => Mathf.Clamp((float)(_turnTime / 0.58), 0, 1);

    private void UpdatePerchTurn(float dt, Vector2? pointer)
    {
        float behind = pointer is { } point ? (point.X - PerchPoint.X) * _perchFacing : 0;
        if (!Turning && !ReducedMotion && behind > (_behindTime > 0 ? 38 : 82))
        {
            _behindTime += dt;
            if (_behindTime + 0.000001 >= 1.2) { _turnTime = 0; _turnFrom = Facing; _perchFacing *= -1; }
        }
        else _behindTime = 0;
        if (Turning)
        {
            _turnTime += dt;
            Facing = Mathf.Lerp(_turnFrom, _perchFacing, Mathf.SmoothStep(0, 1, TurnFraction));
            if (TurnFraction >= 1) _turnTime = -1;
        }
        else Facing = Mathf.MoveToward(Facing, _perchFacing, dt * TurnRate);
        _pose.TurnFront = 1 - Mathf.Abs(Facing);
    }
}
