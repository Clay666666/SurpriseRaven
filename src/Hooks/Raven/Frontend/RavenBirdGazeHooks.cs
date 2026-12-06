using Godot;

namespace SurpriseRaven.Hooks.Raven;

internal static class RavenBirdGazeHooks
{
    internal const float FollowSeconds = 0.12f, ReturnSeconds = 0.19f, CenterRadius = 0.00001f, SideThreshold = 0.12f;

    // Aim the neck-to-bill axis along the world ray while keeping the head at uniform scale.
    internal static Transform2D PlaceHead(Vector2 neck, float bearing, int side, float depth)
    {
        Vector2 axis = RavenBirdArtHooks.BeakAxis * new Vector2(side, 1);
        var basis = new Transform2D(bearing - axis.Angle(), new Vector2(side * depth, depth), 0, neck);
        return basis * new Transform2D(0, -RavenBirdArtHooks.Neck);
    }
}

internal sealed partial class RavenBirdMotion
{
    private float _aimAngle, _aimWeight;
    private float _travelAngle;
    private bool _hasPointer;
    private int _headSide = 1;
    private bool _unlockGazeWhenSettled;
    internal bool GazeLocked { get; private set; }

    internal Vector2 NeckWorld => Transform * (RavenBirdArtHooks.Neck + _pose.NeckOffset + new Vector2(-2, -6) * _pose.HeadStretch);
    private int BodySide => Facing < 0 ? -1 : 1;
    private float NaturalAngle
    {
        get
        {
            Vector2 axis = RavenBirdArtHooks.BeakAxis.Rotated(_pose.Head);
            if (!Flying) return (axis * new Vector2(BodySide, 1)).Angle() + Rotation;
            // Lead the dive with the bill pointed down through the bank. On the
            // return arc it sweeps overhead. Both side views share this bearing
            // at the midpoint, including while pointer tracking pins the bill.
            float pitch = Mathf.Atan2(axis.Y, -axis.X);
            float bank = Mathf.SmoothStep(-1, 1, -Facing);
            return Mathf.Lerp((_landing ? -Mathf.Pi : Mathf.Pi) - pitch, pitch, bank) + Rotation;
        }
    }
    internal Transform2D NaturalHeadWorld => RavenBirdGazeHooks.PlaceHead(NeckWorld, NaturalAngle, BodySide, Depth);

    // At the grip, translate the body and head together around the contacting tip.
    internal float GrabAnchorWeight
    {
        get
        {
            if (!Flying || _landing || _contactAt < 0) return 0;
            float relative = (float)(_flightTime - _contactAt);
            return Mathf.SmoothStep(-0.28f, -0.01f, relative) * (1 - Mathf.SmoothStep(0.04f, 0.40f, relative));
        }
    }
    internal Vector2 GrabTip => OfferingCenter - Vector2.Down * (19 * Depth);

    private float TrackingWeight => _aimWeight * (1 - _pose.IdleHeadFocus);
    // Choose the pointer arc from the resting neck before applying the gesture's turn.
    internal float IdleHeadTurn => _pose.IdleHeadFocus > 0 && !_pose.March.Active ? _pose.Head * BodySide : 0;
    private float WorldAngle => GazeLocked ? OfferingAngle :
        Mathf.LerpAngle(NaturalAngle - IdleHeadTurn, _aimAngle, TrackingWeight) + IdleHeadTurn * (1 - TrackingWeight);
    internal Vector2 BeakDirection => (BeakPosition - NeckWorld).Normalized();
    internal Transform2D HeadWorld
    {
        get
        {
            float angle = WorldAngle;
            if (_pose.HeadStretch > 0)
            {
                float elevation = Mathf.Asin(-Mathf.Sin(angle));
                float target = Math.Min(Mathf.Pi / 2, Math.Max(0, elevation) + StretchLiftRadians);
                angle += (Mathf.Cos(angle) < 0 ? 1 : -1) * (target - elevation) * _pose.HeadStretch;
            }
            float sideWeight = IdleHeadTurn != 0 ? _aimWeight : TrackingWeight;
            return RavenBirdGazeHooks.PlaceHead(NeckWorld, angle, GazeLocked || sideWeight > 0.5f ? _headSide : BodySide, Depth);
        }
    }

    private float OfferingAngle
    {
        get
        {
            if (!Flying) return NaturalAngle;
            if (_contactAt < 0) return _travelAngle;
            // Turn from the flight tangent toward the authored grip/release,
            // then lead the climb again after the bill has cleared the object.
            float t = (float)(_flightTime - _contactAt);
            float contact = Mathf.SmoothStep(-0.30f, -0.08f, t) * (1 - Mathf.SmoothStep(0.06f, 0.32f, t));
            if (_landing)
                contact = Math.Max(contact, 1 - Mathf.SmoothStep(0, 0.40f, _path!.Duration - (float)_flightTime));
            return Mathf.LerpAngle(_travelAngle, NaturalAngle, contact);
        }
    }

    private void UpdateFlightGaze(Vector2 velocity, float dt)
    {
        if (velocity.LengthSquared() <= 144) return;
        float next = Mathf.LerpAngle(_travelAngle, velocity.Angle(), 1 - Mathf.Exp(-dt / 0.085f));
        // Taking off from the opposite stance can start almost a half turn away.
        _travelAngle = Mathf.MoveToward(_travelAngle, next, 16 * dt);
    }

    internal void LandAfterOffering()
    {
        Perch();
        _unlockGazeWhenSettled = GazeLocked;
    }

    internal void SetOfferingGaze(bool locked)
    {
        _unlockGazeWhenSettled = false;
        if (GazeLocked == locked) return;
        float previous = WorldAngle;
        GazeLocked = locked;
        ForgetPointer();
        _hasPointer = false;
        if (locked)
        {
            ResetIdleHead();
            if (IdleAction != RavenIdleAction.None) EndIdle();
            _aimWeight = 0;
            _headSide = BodySide;
            PupilOffset = OfferingEyeOffset();
        }
        else
        {
            _aimAngle = previous;
            _aimWeight = 1;
        }
    }

    private Vector2 OfferingEyeOffset()
    {
        Vector2 ahead = NeckWorld + Vector2.FromAngle(OfferingAngle) * (150 * Depth);
        return RavenBirdEyeHooks.Offset(HeadWorld, ahead);
    }

    internal void Paint(RavenPen world)
    {
        var body = world.With(Transform);
        RavenBirdArtHooks.PaintBody(body, _pose);
        RavenBirdArtHooks.PaintHead(world.With(HeadWorld), _pose, PupilOffset);
        RavenBirdArtHooks.PaintNearWing(body, _pose);
    }

    private void ResetGaze()
    {
        _hasPointer = false;
        _aimWeight = 0;
        _headSide = 1;
    }

    private void UpdateGaze(float dt, Vector2? pointer)
    {
        if (_unlockGazeWhenSettled && Settled) SetOfferingGaze(false);
        if (GazeLocked)
        {
            float x = Mathf.Cos(OfferingAngle);
            if (Mathf.Abs(x) > RavenBirdGazeHooks.SideThreshold) _headSide = x > 0 ? -1 : 1;
            PupilOffset = PupilOffset.Lerp(OfferingEyeOffset(), 1 - Mathf.Exp(-dt / 0.038f));
            return;
        }
        if (pointer is { } position && position.IsFinite())
        {
            if (!_hasPointer) _aimAngle = WorldAngle;
            _hasPointer = true;
            _aimWeight = 1;
            Vector2 naturalTip = NaturalHeadWorld * RavenBirdArtHooks.BeakTip;
            // Solving against this interpolated origin also keeps the ray aimed
            // during partial anchoring and preserves the scripted tip at the grip.
            Vector2 ray = position - NeckWorld.Lerp(naturalTip, GrabAnchorWeight);
            if (ray.LengthSquared() > RavenBirdGazeHooks.CenterRadius * RavenBirdGazeHooks.CenterRadius)
                _aimAngle = Mathf.LerpAngle(_aimAngle, ray.Angle(), 1 - Mathf.Exp(-dt / RavenBirdGazeHooks.FollowSeconds));
            float x = Mathf.Cos(_aimAngle);
            if (x > RavenBirdGazeHooks.SideThreshold) _headSide = -1;
            else if (x < -RavenBirdGazeHooks.SideThreshold) _headSide = 1;
        }
        else
        {
            _hasPointer = false;
            _aimWeight *= Mathf.Exp(-dt / RavenBirdGazeHooks.ReturnSeconds);
            if (_aimWeight < 0.001f) _aimWeight = 0;
        }

        float grip = GrabAnchorWeight;
        if (grip > 0)
        {
            Vector2 naturalTip = NaturalHeadWorld * RavenBirdArtHooks.BeakTip;
            Position += (naturalTip - BeakPosition) * grip;
        }
        Vector2? eyeTarget = pointer ?? (Flying && _contactAt >= 0 ? (_landing ? RavenLayout.Altar : OfferingCenter) : null);
        var eyeSocket = HeadWorld.TranslatedLocal(RavenBirdMarchHeadHooks.NearEye(_pose) - RavenBirdEyeHooks.Center);
        var desired = RavenBirdEyeHooks.Offset(eyeSocket, eyeTarget) * RavenBirdMarchHeadHooks.Profile(_pose);
        PupilOffset = PupilOffset.Lerp(desired, 1 - Mathf.Exp(-dt / 0.038f));
    }
}
