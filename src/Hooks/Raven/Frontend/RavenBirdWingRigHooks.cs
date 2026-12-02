using Godot;

namespace SurpriseRaven.Hooks.Raven;

internal readonly record struct RavenWingSection(Vector2 Lead, Vector2 Chord, float Depth)
{
    internal Vector2 Back => Lead + Chord;
    internal Vector2 Ridge => Lead + Chord * 0.30f + new Vector2(0, -Depth);
    internal Vector2 Lip => Lead + new Vector2(0, Depth * 0.55f);
}

internal readonly record struct RavenWingBlade(Vector2 Base, Vector2 Bend, Vector2 Tip, float Breadth);

// The longitudinal axis runs towards the tail. An outstretched wing also
// projects towards/away from the viewer; the two shoulders share this skeleton.
internal readonly struct RavenBirdWingRigHooks
{
    internal readonly RavenWingSection Shoulder, Elbow, Wrist, Hand;
    internal readonly float Open, Underside;
    private readonly float _lift, _drive, _recovery, _foreshorten, _heading, _bank;
    private readonly int _side;

    internal static Vector2 PerchRoot(bool far) => far ? new(-21, -22) : new(-30, -18);
    internal static bool OverHead(in RavenBirdPose p) => p.WingSpread > 0.001f || p.Flight > 0.10f;

    internal static float FlightStroke(float phase)
    {
        const float down = Mathf.Tau * 0.55f;
        return phase < down ? Mathf.Pi * phase / down : Mathf.Pi + Mathf.Pi * (phase - down) / (Mathf.Tau - down);
    }

    internal RavenBirdWingRigHooks(in RavenBirdPose pose, bool far, Vector2 origin)
    {
        float flight = Mathf.SmoothStep(0.05f, 0.90f, pose.Flight);
        Open = Mathf.Lerp(pose.WingSpread, 1, flight);
        _lift = Mathf.Lerp(pose.PerchWingLift, pose.Lift, flight);
        _drive = pose.WingDrive;
        _recovery = Mathf.SmoothStep(-0.8f, 0.8f, -_drive);
        _side = far ? -1 : 1;
        _foreshorten = far ? 0.85f : 1;
        _heading = pose.Flight >= 0.35f ? pose.WingFacing : 1;
        _bank = Mathf.Sqrt(Mathf.Max(0, 1 - _heading * _heading));
        Underside = Mathf.Clamp((0.42f + 0.28f * _lift - 0.51f * _drive) * Open, 0, 1);
        origin += (far ? new Vector2(14, -3) : new Vector2(14, -2)) * flight;

        float armAngle = -0.62f + 1.80f * (1 + _lift) / 2;
        // The elbow leads the stroke. The wrist lags behind on the way down;
        // on recovery the forearm bends back toward the tail and shortens.
        Vector2 elbow = Span(armAngle, 28, 15 + 8 * _recovery);
        Vector2 wrist = elbow + Span(armAngle + 0.62f * _drive,
            40 - 9 * _recovery - 6 * flight * pose.Fold, -22 + 21 * _recovery);
        Vector2 hand = wrist + Span(armAngle + 0.82f * _drive, 19 - 4 * _recovery, 3 + 8 * _recovery);
        float incidence = -0.05f + 0.58f * _drive + 0.20f * _lift;
        Shoulder = Section(origin, Vector2.Zero, Vector2.Zero, new(9, 20), new(20, 10), 5.5f);
        Elbow = Section(origin, new(24, -13), elbow, new(7, 35), new(34, 12 + 20 * incidence), 5.4f);
        Wrist = Section(origin, new(46, -7), wrist, new(6, 26), new(29, 5 + 23 * incidence), 4.1f);
        Hand = Section(origin, new(63, 0), hand, new(3, 17), new(19, 3 + 17 * incidence), 2.9f);
    }

    private Vector2 Span(float elevation, float reach, float sweep)
    {
        float depth = _side * reach * Mathf.Cos(elevation);
        return new Vector2(sweep * _heading + (0.55f * _heading + 0.95f * _bank) * depth,
            -reach * Mathf.Sin(elevation) + 0.15f * depth) * _foreshorten;
    }

    private RavenWingSection Section(Vector2 origin, Vector2 tucked, Vector2 open,
        Vector2 tuckedChord, Vector2 openChord, float depth) =>
        new(origin + BodyPlane(tucked).Lerp(open, Open), BodyPlane(tuckedChord).Lerp(
            BodyPlane(openChord) * _foreshorten, Open), depth * _foreshorten);

    private Vector2 BodyPlane(Vector2 v) => new(v.X * (_heading + 0.20f * _side * _bank), v.Y);

    // The torso transform compresses its longitudinal axis during a bank.
    // Wing vertices already contain that projection and their transverse span.
    internal Transform2D WingToBody()
    {
        float scale = MathF.CopySign(Mathf.Max(0.02f, Mathf.Abs(_heading)), _heading);
        return new Transform2D(0, new Vector2(1 / scale, 1), 0, Shoulder.Lead) * new Transform2D(0, -Shoulder.Lead);
    }

    internal RavenWingBlade Primary(int i)
    {
        float f = i / 5f;
        Vector2 root = Hand.Lead.Lerp(Wrist.Lead, 0.80f * f) + Hand.Chord * (0.09f + 0.64f * f);
        float angle = -0.62f + 1.8f * (1 + _lift) / 2 + (0.98f - 0.20f * f) * _drive;
        float reach = (73 - 24 * f) * (1 - 0.27f * _recovery);
        float sweep = 6 + f * (40 - 22 * _recovery) + 22 * _recovery;
        var openAxis = Span(angle, reach, sweep);
        var axis = BodyPlane(new Vector2(69 - 23 * f, 10 + 15 * f)).Lerp(openAxis, Open);
        // The tip carries through the reversal; the shaft has already followed
        // the wrist. Stagger that bend from the long outer quill inwards.
        var bow = new Vector2((2 + 4 * f) * _side * _heading, (3 + 11 * _drive) * (1 - 0.55f * f));
        return new(root, root + axis * 0.53f + new Vector2(0, -2).Lerp(bow, Open),
            root + axis, (8.7f + 1.8f * (1 - _recovery) * Open) * _foreshorten);
    }

    internal RavenWingBlade Secondary(int i)
    {
        float f = i / 4f;
        var root = Elbow.Lead.Lerp(Wrist.Lead, f) + Elbow.Chord.Lerp(Wrist.Chord, f) * 0.38f;
        var openAxis = BodyPlane(new Vector2(27 + 8 * f, 9 + 12 * _drive)) * _foreshorten +
            Span(-0.22f + 0.76f * _lift + 0.42f * _drive, 16 + 9 * f, 0);
        var axis = BodyPlane(new Vector2(29 + 5 * f, 18 - 3 * f)).Lerp(openAxis, Open);
        return new(root, root + axis * 0.55f + new Vector2(0, -3 + 4 * _drive * Open), root + axis,
            (7.8f - 1.5f * f) * _foreshorten);
    }
}
