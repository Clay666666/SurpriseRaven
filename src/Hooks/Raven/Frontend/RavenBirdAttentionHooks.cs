using Godot;

namespace SurpriseRaven.Hooks.Raven;

internal enum RavenIdleAction { None, Listen, ShiftFoot, Preen, WingFlap, DoubleHopStretch, March }

internal sealed partial class RavenBirdMotion
{
    private double _behindTime, _turnTime = -1, _quietTime, _actionTime, _actionLength;
    private int _perchFacing = 1;
    private float _turnFrom;
    private Vector2? _lastPointer;
    private Vector2 _idleNeckReach;
    private RavenIdleAction _previousAction;
    private static readonly RavenIdleAction[] Gestures = Enum.GetValues<RavenIdleAction>()
        .Where(action => action != RavenIdleAction.None).ToArray();
    internal bool Turning => _turnTime >= 0;
    internal RavenIdleAction IdleAction { get; private set; }
    internal Vector2 PupilOffset { get; private set; }

    internal void Caw() => _caw = 0.45;
    internal void Anticipate(double duration) { ResetAttention(keepStance: true); _crouch = Math.Max(0.1, duration); }

    internal void ForgetPointer()
    {
        _lastPointer = null;
        _behindTime = 0;
    }

    private void ResetAttention(bool keepStance = false)
    {
        ForgetPointer();
        if (!keepStance) { _turnTime = -1; _pose.PerchTurn = 0; _perchFacing = 1; }
        ResetIdleHead();
        _pose.WingSpread = _pose.PerchWingLift = _pose.WingDrive = 0;
        _idleNeckReach = Vector2.Zero;
        EndIdle();
    }

    private void EndIdle()
    {
        EndMarch();
        InterruptHop();
        IdleAction = RavenIdleAction.None;
        _quietTime = Next(6, 12);
    }

    private void ResetIdleHead()
    {
        if (_pose.IdleHeadFocus <= 0) return;
        _pose.IdleHeadFocus = _pose.Head = 0;
        _idleNeckReach = Vector2.Zero;
        _pose.NeckOffset = RavenBirdTurnArtHooks.NeckAt(_pose.PerchTurn) - RavenBirdArtHooks.Neck;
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

        bool watching = !GazeLocked && Settled && _crouch <= 0 && (!ReducedMotion || _alphaTo > 0);
        if (!watching || pointer is { } p && !p.IsFinite()) pointer = null;
        bool moved = pointer is { } mouse && (_lastPointer is not { } previous || mouse.DistanceSquaredTo(previous) > 16);
        if (pointer is null) ForgetPointer();
        else if (moved) _lastPointer = pointer;
        if (!_pose.March.Active) UpdatePerchTurn(dt, pointer);

        if (!watching || moved || Turning || _behindTime > 0)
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
            int lastGesture = Array.IndexOf(Gestures, _previousAction);
            int choice = _random.Next(Gestures.Length - (lastGesture < 0 ? 0 : 1));
            if (lastGesture >= 0 && choice >= lastGesture) choice++;
            IdleAction = _previousAction = Gestures[choice];
            _actionTime = 0;
            _actionLength = IdleAction switch { RavenIdleAction.March => MarchLength, RavenIdleAction.Preen => 1.75,
                RavenIdleAction.WingFlap => 0.72, _ => 1.15 };
        }

        UpdateMarch(dt);
        float gesture = IdleAction == RavenIdleAction.None ? 0 : Mathf.Pow(Mathf.Sin(Mathf.Pi * (float)(_actionTime / _actionLength)), 2);
        float headFocus = IdleAction is RavenIdleAction.Listen or RavenIdleAction.Preen ? Mathf.SmoothStep(0, 0.72f, gesture) : 0;
        headFocus = IdleAction == RavenIdleAction.March ? MarchHeadFocus((float)_actionTime) : headFocus * (ReducedMotion ? 0.3f : 1);
        _pose.IdleHeadFocus = Lag(_pose.IdleHeadFocus, headFocus, dt, 0.06f);
        if (_pose.IdleHeadFocus < 0.001f) _pose.IdleHeadFocus = 0;
        float pitch = 0;
        Vector2 reach = Vector2.Zero;
        float foot = 0, farFoot = 0;
        float ruffle = 0, tail = 0, spread = 0, beat = 0, drive = 0;
        switch (IdleAction)
        {
            case RavenIdleAction.Listen:
                pitch += 0.43f * gesture;
                reach += new Vector2(-7, -3) * gesture;
                break;
            case RavenIdleAction.ShiftFoot:
                foot = gesture; tail = -0.13f * gesture;
                break;
            case RavenIdleAction.Preen:
                pitch = -2.52f * gesture;
                reach += new Vector2(8, -8) * gesture;
                ruffle = gesture * (0.66f + 0.34f * Mathf.Sin((float)_actionTime * 18));
                break;
            case RavenIdleAction.WingFlap:
                float t = (float)_actionTime;
                spread = Mathf.SmoothStep(0, 0.10f, t) * (1 - Mathf.SmoothStep(0.57f, 0.70f, t));
                float beats = Mathf.Clamp((t - 0.095f) / 0.48f, 0, 1);
                float strength = 1 - 0.25f * Mathf.SmoothStep(0.42f, 0.55f, beats);
                beat = strength * Mathf.Cos(2 * Mathf.Tau * beats);
                drive = strength * Mathf.Sin(2 * Mathf.Tau * beats);
                tail = -0.15f * spread * beat;
                reach += new Vector2(0, -3.5f * spread * Math.Max(0, beat));
                break;
        }
        if (ReducedMotion) { spread *= 0.12f; tail *= 0.12f; foot *= 0.12f; ruffle *= 0.12f; }
        _pose.WingSpread = Lag(_pose.WingSpread, spread, dt, 0.026f);
        if (_pose.WingSpread < 0.001f) _pose.WingSpread = 0;
        _pose.PerchWingLift = Lag(_pose.PerchWingLift, beat, dt, 0.018f);
        _pose.WingDrive = Lag(_pose.WingDrive, drive, dt, 0.018f);
        if (ReducedMotion) { pitch *= 0.24f; reach *= 0.2f; }
        _pose.Head = Lag(_pose.Head, _crouch > 0 ? -0.32f : pitch, dt, IdleAction == RavenIdleAction.Preen ? 0.12f : 0.19f);
        _idleNeckReach = _idleNeckReach.Lerp(reach, 1 - Mathf.Exp(-dt / 0.16f));
        if (Turning)
        {
            foot = RavenBirdGripArtHooks.Lift(_pose.PerchTurn, true);
            farFoot = RavenBirdGripArtHooks.Lift(_pose.PerchTurn, false);
        }
        var hop = UpdateHop(dt);
        bool hopping = IdleAction == RavenIdleAction.DoubleHopStretch || _hopRecoveryTime >= 0;
        _pose.FootLift = Turning ? foot : Lag(_pose.FootLift, foot, dt, 0.065f);
        _pose.FarFootLift = Turning ? farFoot : 0;
        if (hopping) _pose.FootLift = _pose.FarFootLift = hop.Tuck;
        _pose.Tail = Lag(_pose.Tail, tail, dt, 0.15f);
        if ((_nextBlink -= dt) <= 0) _nextBlink = Next(3, 5.5f);
        _pose.Blink = Mathf.SmoothStep(0, 1, 1 - Mathf.Abs((float)(_nextBlink - 0.09) / 0.09f));
        if ((_nextRuffle -= dt) <= 0) _nextRuffle = Next(6, 10);
        if (_nextRuffle < 0.35 && !ReducedMotion && !Turning) ruffle = Math.Max(ruffle, Mathf.Sin((float)(_nextRuffle / 0.35) * Mathf.Pi));
        _pose.Ruffle = Lag(_pose.Ruffle, ruffle, dt, 0.045f);
        Rotation = (_pitch - 0.08f * _pose.Crouch + 0.035f * (foot - farFoot)) * (Turning ? _turnFrom : Facing);
        Rotation -= MarchLean * Facing * Mathf.Abs(_pose.March.Swing);
        float breathe = Mathf.Sin((float)(_idle * Mathf.Tau / 3.4)) * (ReducedMotion ? 0.35f : 1.5f) * (1 - _pose.Flight);
        breathe *= 1 - Math.Max(_pose.March.SoleA, _pose.March.SoleB);
        _bob = 0;
        // The feet grip the finial. Breathing and crouching compress the torso
        // above that joint; rotation and side changes pivot about it as well.
        _bodyStretch = 1 - (breathe + 5 * _pose.Crouch + hop.Bend + 2.5f * spread * (1 - beat)) / 76f;
        _bodyStretch += MarchRise * Mathf.Abs(_pose.March.Swing);
        Vector2 feet = PerchPoint + RavenBirdArtHooks.Feet + new Vector2(_pose.March.Offset, -HopHeight);
        Position = feet - Transform.BasisXform(RavenBirdArtHooks.Feet);
        // Body pitch and compression take place above a stationary lamp cap.
        float side = _pose.March.Active ? _pose.March.Axis : Turning ? _turnFrom : MathF.CopySign(1, Facing);
        var grip = new Transform2D(0, new Vector2(side, 1), 0, feet);
        _pose.GripToBody = Transform.AffineInverse() * grip;
        _pose.NeckOffset = _idleNeckReach + RavenBirdTurnArtHooks.NeckAt(_pose.PerchTurn) - RavenBirdArtHooks.Neck;
    }

    private float TurnFraction => Mathf.Clamp((float)(_turnTime / 0.58), 0, 1);

    private void UpdatePerchTurn(float dt, Vector2? pointer)
    {
        float behind = pointer is { } point ? (point.X - (PerchPoint.X + RavenBirdArtHooks.Feet.X)) * _perchFacing : 0;
        if (!Turning && !ReducedMotion && behind > (_behindTime > 0 ? 38 : 82))
        {
            _behindTime += dt;
            if (_behindTime + 0.000001 >= 1.2) { _turnTime = 0; _turnFrom = Facing; _perchFacing *= -1; }
        }
        else _behindTime = 0;
        if (Turning)
        {
            _turnTime += dt;
            Facing = _turnFrom * Mathf.Cos(Mathf.Pi * Mathf.SmoothStep(0, 1, TurnFraction));
            if (TurnFraction >= 1) _turnTime = -1;
        }
        else Facing = Mathf.MoveToward(Facing, _perchFacing, dt * TurnRate);
        _pose.TurnFront = 1 - Mathf.Abs(Facing);
        _pose.WingFacing = Facing;
        _pose.PerchTurn = Turning ? TurnFraction : 0;
    }
}
