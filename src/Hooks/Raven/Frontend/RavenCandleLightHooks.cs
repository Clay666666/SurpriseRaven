using Godot;
using static SurpriseRaven.Hooks.Raven.RavenStyleHooks;

namespace SurpriseRaven.Hooks.Raven;

internal readonly record struct RavenCandleLight(float Flame, float Heat)
{
    internal static RavenCandleLight Steady(bool lit) => lit ? new(1, 1) : default;

    internal RavenCandleLight Advance(bool lit, double delta)
    {
        float dt = (float)delta, target = lit ? 1 : 0;
        return new(Mathf.MoveToward(Flame, target, dt * (lit ? 4 : 9)),
            Mathf.MoveToward(Heat, target, dt * (lit ? 2.1f : 1.35f)));
    }
}

internal readonly record struct RavenCandleSmoke(Vector2 Scale, double Frame, float Opacity);

internal static class RavenCandleLightHooks
{
    internal static bool IsLit(int index, int progress) => index >= 6 || index < progress;

    private static readonly (float X, float Y, float Width, float Depth)[] WornStone =
    [
        (-73,19,53,4), (-21,14,50,5), (46,23,48,5), (92,30,32,3),
        (-104,38,35,4), (-44,34,53,7), (12,40,59,7), (57,48,38,4),
        (-60,59,33,4), (-14,56,51,5), (24,68,46,3), (-100,76,27,2)
    ];
    private static readonly Vector2[][][] Glints = [CutStone(43), CutStone(71)];

    private static Vector2[][] CutStone(int seed)
    {
        var variation = new Random(seed);
        var result = new List<Vector2[]>();
        foreach (var (x, y, width, depth) in WornStone)
        for (int i = 0; i < 9; i++)
        {
            float u = variation.NextSingle() - 0.5f, v = variation.NextSingle() - 0.5f;
            Vector2 at = new(x + u * width * 1.8f, y + v * depth * 1.7f);
            Vector2 edge = new(1.8f + variation.NextSingle() * 7, -1.4f + variation.NextSingle() * 2);
            result.Add([at - edge * 0.6f, at + edge, at + new Vector2(1.1f, 0.8f + variation.NextSingle())]);
        }
        return [.. result];
    }

    // The broad wash reaches nearby slabs. Narrow broken reflections catch the rough stone
    // facing the wick. Both passes sit behind the stairs, brass feet and engraved ring.
    internal static void GroundReflection(RavenPen pen, int candle, float strength)
    {
        if (strength <= 0.004f) return;
        Vector2 origin = RavenLayout.Candles[candle].Base;
        var p = pen.With(new Transform2D(0, new Vector2(origin.X < 960 ? 1 : -1, 1), 0, origin));
        var amber = new Color(0.95f, 0.63f, 0.32f);
        p.Glow(new(-9, 28), new(310, 93), new Color(amber, 0.32f * strength), 48);
        p.Glow(new(-2, 42), new(174, 52), new Color(amber, 0.12f * strength), 36);
        foreach (var (x, y, width, depth) in WornStone)
            p.Glow(new(x, y), new(width, depth), new Color(amber, 0.09f * strength), 12);
        foreach (var glint in Glints[candle - 6])
            p.Shade(glint, [new Color(amber, 0), new Color(amber, 0.13f * strength), new Color(amber, 0.025f * strength)]);
    }

    internal static double SmokeLife(int index, bool reduced) => reduced ? 0.48 : 2.5 + 0.5 * (index * 7 % 11) / 10.0;

    internal static RavenCandleSmoke Smoke(double age, int index, bool reduced)
    {
        float t = Mathf.Clamp((float)(age / SmokeLife(index, reduced)), 0, 1);
        float grow = Mathf.Clamp(t / 0.45f, 0, 1);
        float opacity = Mathf.SmoothStep(0f, 0.12f, t) * (1f - Mathf.SmoothStep(0.48f, 1f, t));
        return reduced
            ? new(new(0.37f, 0.30f), 4, 0.32f * opacity)
            : new(new(0.35f + 0.65f * grow, 0.1f + 0.9f * grow), age * 30, opacity);
    }

    private static readonly float[] AcrossStep = [-112, -86, -60, -39, -22, -7, 5, 16, 23];
    private static readonly float[] DownStep = [-5, -1, 2, 5, 8.5f, 10.2f, 11.6f, 16, 22, 28, 34];

    // A broad pool catches the shallow tread. The bevel interrupts it; weaker bounced light
    // reaches the vertical stone below. The outside edge is clipped at the end of the step.
    internal static float ReflectedIntensity(float x, float y)
    {
        float dx = (x + 6) / (x < -6 ? 107f : 29f);
        float dy = (y - 4) / 30f;
        float falloff = Math.Max(0, 1 - dx * dx - dy * dy);
        float face = y < 10.3f ? 0.58f : y < 12 ? 0.17f : 0.43f;
        return face * falloff * falloff * Mathf.SmoothStep(-5, 3, y);
    }

    internal static void StoneReflection(RavenPen p, float strength)
    {
        if (strength <= 0.004f) return;
        var amber = Warm.Lerp(new Color(0.82f, 0.40f, 0.18f), 0.5f);
        for (int row = 1; row < DownStep.Length; row++)
        for (int col = 1; col < AcrossStep.Length; col++)
        {
            float left = AcrossStep[col - 1], right = AcrossStep[col];
            float top = DownStep[row - 1], bottom = DownStep[row];
            Vector2 a = new(left, top), b = new(right, top), c = new(right, bottom), d = new(left, bottom);
            Color ca = Sample(a), cb = Sample(b), cc = Sample(c), cd = Sample(d);
            if (Math.Max(Math.Max(ca.A, cb.A), Math.Max(cc.A, cd.A)) < 0.004f) continue;
            p.Shade([a, b, c], [ca, cb, cc]);
            p.Shade([a, c, d], [ca, cc, cd]);
        }
        Color Sample(Vector2 at) => new(amber, strength * ReflectedIntensity(at.X, at.Y));
    }
}
