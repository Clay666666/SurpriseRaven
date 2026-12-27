using Godot;
using SurpriseRaven.Hooks.Raven;
using static BirdMarchCases;
using static Program;

// Measure the same polylines and inked chest rim used by the game, in world
// coordinates. Keep each leg's identity as the far and near layers swap.
internal sealed class BirdLegRigCases(int fps)
{
    private static readonly Dictionary<float, Vector2[]> Outlines = [];
    private readonly PaintedFoot?[] _previous = new PaintedFoot?[2];
    private readonly bool[] _planted = new bool[2];
    private float _lastHeight;

    internal void Observe(RavenBirdMotion bird)
    {
        var pose = bird.Pose;
        float turn = pose.PerchTurn;
        if (!Outlines.TryGetValue(turn, out var outline))
        {
            var paint = new Outline();
            RavenBirdTurnArtHooks.Paint(new RavenPen(paint), new RavenBirdPose { PerchTurn = turn });
            outline = Outlines[turn] = paint.Points ?? throw new InvalidOperationException("Inked chest outline missing");
        }
        foreach (bool near in new[] { false, true })
        {
            int id = near == (bird.Facing >= 0) ? 0 : 1;
            var leg = ReadFoot(bird, near);
            bool first = near == (turn < .5f);
            var socket = bird.Transform * RavenBirdLegRigHooks.Hip(turn, first);
            float reach = socket.DistanceTo(leg.Ankle);
            if (reach > 26.002f || reach < 2.499f || Math.Abs(leg.Hip.DistanceTo(leg.Hock) - 11.75f) > .0004f
                || Math.Abs(leg.Hock.DistanceTo(leg.Ankle) - 14.25f) > .0004f)
                throw new InvalidOperationException($"Unreachable ankle or stretched bones: {bird.IdleAction}, {turn:F3}, {near}, {reach:F4}");
            // A pivot can carry the partly concealed hip up under the feather
            // line as the joint extends. Side views keep the socket exactly.
            if (socket.DistanceTo(leg.Hip) > (turn is 0 or 1 ? .002f : 10.0f)
                || !TouchesChest(bird.Transform.AffineInverse() * leg.Hip, outline))
                throw new InvalidOperationException($"Hip left the inked breast: {bird.IdleAction}, {turn:F3}, {near}, {socket.DistanceTo(leg.Hip):F3}");
            float lift = pose.March.Active ? (near ? pose.March.NearKick : pose.March.FarKick)
                : (first ? pose.FootLift : pose.FarFootLift);
            bool planted = lift < .00001f && bird.HopHeight < .00001f;
            if (_previous[id] is { } last)
            {
                var hop = Vector2.Up * (bird.HopHeight - _lastHeight);
                if ((last.Hip + hop).DistanceTo(leg.Hip) > 300f / fps || (last.Hock + hop).DistanceTo(leg.Hock) > 500f / fps
                    || (last.Ankle + hop).DistanceTo(leg.Ankle) > 550f / fps)
                    throw new InvalidOperationException($"Leg popped: {bird.IdleAction}, {turn:F3}, {near} at {fps} fps — {last.Hip.DistanceTo(leg.Hip):F2}, {last.Hock.DistanceTo(leg.Hock):F2}, {last.Ankle.DistanceTo(leg.Ankle):F2}");
                if (planted && _planted[id] && !last.Surface.Coincides(leg.Surface, .035f))
                    throw new InvalidOperationException($"Planted claw moved: {bird.IdleAction}, turn {turn:F3}, {near}, toe {last.Toe.DistanceTo(leg.Toe):F3}, nail {last.Nail.DistanceTo(leg.Nail):F3}");
            }
            _previous[id] = leg;
            _planted[id] = planted;
        }
        _lastHeight = bird.HopHeight;
    }

    internal static void OtherGestures(int fps)
    {
        foreach (bool reduced in new[] { false, true })
        foreach (int side in new[] { -1, 1 })
        {
            var bird = new RavenBirdMotion(RavenLayout.Perch, 637);
            var audit = new BirdLegRigCases(fps);
            var pointer = bird.FootPivot + new Vector2(420 * side, -40);
            for (int i = 0; i < 3 * fps; i++) { bird.Update(1d / fps, pointer); audit.Observe(bird); }
            bird.ReducedMotion = reduced;
            bool shifted = false, hopped = false;
            for (int i = 0; i < 300 * fps; i++)
            {
                bird.Update(1d / fps, pointer);
                audit.Observe(bird);
                shifted |= bird.IdleAction == RavenIdleAction.ShiftFoot && bird.Pose.FootLift > .04f;
                hopped |= bird.HopHeight > 1;
                if (shifted && hopped && bird.IdleAction == RavenIdleAction.None) break;
            }
            Check(shifted && hopped, "Both legs retain their lengths and hip attachment throughout quiet foot changes and double hops");
        }
    }

    private static bool TouchesChest(Vector2 point, Vector2[] rim)
    {
        bool inside = false;
        for (int i = 0; i < rim.Length; i++)
        {
            var a = rim[i];
            var b = rim[(i + 1) % rim.Length];
            var edge = b - a;
            float u = Mathf.Clamp((point - a).Dot(edge) / Math.Max(.000001f, edge.LengthSquared()), 0, 1);
            if (point.DistanceSquaredTo(a + u * edge) <= 1.35f * 1.35f) return true;
            if ((a.Y > point.Y) != (b.Y > point.Y) && point.X < a.X + (point.Y - a.Y) * edge.X / edge.Y) inside = !inside;
        }
        return inside;
    }

    private sealed class Outline : IRavenPainter
    {
        internal Vector2[]? Points;
        public void Fill(Vector2[] points, Color color) { }
        public void Shade(Vector2[] points, Color[] colors) { }
        public void Stroke(Vector2[] points, Color color, float width, bool closed)
        {
            if (closed && points.Length == 48 && Math.Abs(width - 2.7f) < .001f) Points = points;
        }
    }
}
