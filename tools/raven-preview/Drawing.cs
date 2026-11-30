using System.Globalization;
using Godot;
using SurpriseRaven.Hooks.Raven;

namespace RavenPreview;

// Store identical vector operations once. Browser Path2D uses the same design-space vertices.
internal sealed class Drawing : IRavenPainter
{
    internal List<object[]> Shapes { get; } = [];
    private readonly Dictionary<string, int> _ids = [];
    private readonly List<int> _layer = [];

    internal int[] Layer(Action<RavenPen> paint)
    {
        _layer.Clear();
        paint(new RavenPen(this));
        return _layer.ToArray();
    }

    internal static float N(float v) => MathF.Round(v, 2);
    internal static float[] Point(Vector2 p) => [N(p.X), N(p.Y)];
    private static string Number(float n) => n.ToString("0.##", CultureInfo.InvariantCulture);
    private static string Css(Color c) => "#" + c.ToHtml();
    private static string PathOf(Vector2[] p, bool closed) =>
        "M" + string.Join(" ", p.Select(v => Number(v.X) + "," + Number(v.Y))) + (closed ? "Z" : "");

    public void Fill(Vector2[] p, Color c)
    {
        if (RavenPen.Drawable(p)) Add(PathOf(p, true), Css(c), 0);
    }
    public void Stroke(Vector2[] p, Color c, float width, bool closed)
    {
        if (p.Length >= 2) Add(PathOf(p, closed), Css(c), N(width));
    }
    public void Shade(Vector2[] p, Color[] colors)
    {
        if (!RavenPen.Drawable(p)) return;
        // A ramp and each triangle of a light fan have one colour axis. Fit its screen-space
        // slope from the vertices, which also handles asymmetric and mirrored polygons.
        int axis = Enumerable.Range(0, 4).MaxBy(k => colors.Max(c => c[k]) - colors.Min(c => c[k]));
        var lo = colors.MinBy(c => c[axis]);
        var hi = colors.MaxBy(c => c[axis]);
        if (hi[axis] - lo[axis] < .002f) { Fill(p, lo); return; }
        Vector2 mean = p.Aggregate(Vector2.Zero, (sum, v) => sum + v) / p.Length;
        float average = colors.Average(c => c[axis]);
        float xx = 0, xy = 0, yy = 0, xc = 0, yc = 0;
        for (int i = 0; i < p.Length; i++)
        {
            Vector2 v = p[i] - mean;
            float delta = colors[i][axis] - average;
            xx += v.X*v.X; xy += v.X*v.Y; yy += v.Y*v.Y;
            xc += v.X*delta; yc += v.Y*delta;
        }
        float det = xx*yy - xy*xy;
        if (Math.Abs(det) < 1e-8f) { Fill(p, lo); return; }
        Vector2 slope = new((yy*xc-xy*yc)/det, (xx*yc-xy*xc)/det);
        if (slope.LengthSquared() < 1e-12f) { Fill(p, lo); return; }
        Vector2 unit = slope / slope.LengthSquared();
        var a = mean + unit * (lo[axis]-average);
        var b = mean + unit * (hi[axis]-average);
        Add(PathOf(p,true), Css(lo), 0, Css(hi), N(a.X), N(a.Y), N(b.X), N(b.Y));
    }
    private void Add(params object[] values)
    {
        string key = string.Join('|', values);
        if (!_ids.TryGetValue(key, out int id))
        {
            id = Shapes.Count;
            _ids.Add(key, id);
            Shapes.Add(values);
        }
        _layer.Add(id);
    }
}
