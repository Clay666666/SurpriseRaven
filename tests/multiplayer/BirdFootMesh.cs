using Godot;
using SurpriseRaven.Hooks.Raven;
using static BirdMarchCases;

// Read the two inked bone ribbons, four toe silhouettes, four hooked nails and
// shaded palm. A line drawn through the foot would not satisfy these checks.
internal sealed class BirdFootMesh : IRavenPainter
{
    private readonly List<Vector2[]> _boneFills = [], _upper = [], _lower = [], _digits = [], _hooks = [], _palms = [];
    private readonly Dictionary<int, Vector2[]> _forepads = [];
    private static readonly Color Skin = new("696772"), FarSkin = Skin.Darkened(.32f), Nail = new("171722");

    public void Fill(Vector2[] p, Color color)
    {
        if (p.Length is 8 or 10) _boneFills.Add(p);
        if (p.Length == 36 && (color.IsEqualApprox(Skin) || color.IsEqualApprox(FarSkin)))
            _digits.Add(p);
        if (p.Length == 24 && color.IsEqualApprox(Nail)) _hooks.Add(p);
    }
    public void Shade(Vector2[] p, Color[] colors)
    {
        if (p.Length == 32 && colors.Any(c => c.IsEqualApprox(Skin) || c.IsEqualApprox(FarSkin))) _palms.Add(p);
        if (p.Length == 54 && colors.Any(c => new Color(c, 1).IsEqualApprox(Skin) || new Color(c, 1).IsEqualApprox(FarSkin)))
            _forepads[_palms.Count - 1] = p;
    }
    public void Stroke(Vector2[] p, Color color, float width, bool closed)
    {
        if (!closed) return;
        if (p.Length == 8 && Math.Abs(width - .85f) < .002f) _upper.Add(p);
        if (p.Length == 10 && Math.Abs(width - .94f) < .002f) _lower.Add(p);
    }

    internal static BirdFootMesh OnPerch(RavenBirdMotion bird, bool near)
    {
        var ink = new BirdFootMesh();
        RavenBirdGripArtHooks.Paint(new RavenPen(ink).With(bird.Transform), bird.Pose, near);
        return ink;
    }

    internal int Count => _upper.Count;

    internal static BirdFootMesh WholeBody(RavenBirdMotion bird)
    {
        var ink = new BirdFootMesh();
        var pose = bird.Pose;
        var grip = pose.GripToBody == default ? new Transform2D(0, RavenBirdArtHooks.Feet) : pose.GripToBody;
        // Remove only the display projection. This still runs the ordinary
        // full-body painter and its actual perched/flight occlusion passes.
        RavenBirdArtHooks.PaintBody(new RavenPen(ink).With(grip.AffineInverse()), pose);
        return ink;
    }

    internal PaintedFoot Read(int index = 0)
    {
        var upper = _upper[index];
        var lower = _lower[index];
        if (!_boneFills.Any(p => p.AsSpan().SequenceEqual(upper)) || !_boneFills.Any(p => p.AsSpan().SequenceEqual(lower)))
            throw new InvalidOperationException("The projected leg contours must correspond to solid painted bone ribbons");
        Vector2 hip = Middle(upper, 0), hock = Middle(upper, 3), ankle = Middle(lower, 4);
        if (hock.DistanceTo(Middle(lower, 0)) > .003f) throw new InvalidOperationException("The two painted bones are disconnected");
        var surface = Surface(index);
        if (Center(surface.Palm).DistanceTo(ankle) > 2)
            throw new InvalidOperationException("The painted palm must cover its own ankle");
        return new(hip, hock, ankle, Center(surface.Palm), surface.Tip, surface.Nail, surface);
    }

    internal readonly record struct FootSurface(Vector2[] Palm, Vector2[][] Digits, Vector2[][] Claws, Vector2[]? Forepad)
    {
        internal Vector2 Tip => DigitTip(Digits[2]);
        internal Vector2 Nail => Claws[2][12];

        internal bool Coincides(FootSurface other, float tolerance)
        {
            bool Close(Vector2[] a, Vector2[] b)
            {
                for (int i = 0; i < a.Length; i++) if (a[i].DistanceSquaredTo(b[i]) > tolerance * tolerance) return false;
                return true;
            }
            if (!Close(Palm, other.Palm)) return false;
            if ((Forepad is null) != (other.Forepad is null) || Forepad is not null && !Close(Forepad, other.Forepad!)) return false;
            for (int i = 0; i < 4; i++)
                if (!Close(Digits[i], other.Digits[i]) || !Close(Claws[i], other.Claws[i])) return false;
            return true;
        }
    }

    private FootSurface Surface(int id)
    {
        if (_palms.Count != _upper.Count || _digits.Count != 4 * _palms.Count || _hooks.Count != 4 * _palms.Count)
            throw new InvalidOperationException($"Expected three forward padded toes and a hallux per palm; got {_digits.Count} toes and {_hooks.Count} claws for {_palms.Count} palms");
        _forepads.TryGetValue(id, out var forepad);
        return new(_palms[id], _digits.GetRange(4 * id, 4).ToArray(), _hooks.GetRange(4 * id, 4).ToArray(), forepad);
    }

    private static Vector2 Middle(Vector2[] ribbon, int i) => (ribbon[i] + ribbon[^(i + 1)]) * .5f;
    // Curved toe ribbons have three samples per control vertex on each rim.
    internal static Vector2 DigitRoot(Vector2[] shape) => (shape[0] + shape[33]) * .5f;
    internal static Vector2 DigitTip(Vector2[] shape) => (shape[15] + shape[18]) * .5f;
    internal static Vector2 DigitJoint(Vector2[] shape, int i) => (shape[3 * i] + shape[33 - 3 * i]) * .5f;
    internal static Vector2 Center(Vector2[] shape) => shape.Aggregate(Vector2.Zero, (a, b) => a + b) / shape.Length;
    internal static float Area(Vector2[] shape)
    {
        float twice = 0;
        for (int i = 1; i < shape.Length - 1; i++) twice += (shape[i] - shape[0]).Cross(shape[i + 1] - shape[0]);
        return Math.Abs(twice) * .5f;
    }
    internal static float Span(Vector2[] points, Vector2 dir) => points.Max(p => p.Dot(dir)) - points.Min(p => p.Dot(dir));
}
