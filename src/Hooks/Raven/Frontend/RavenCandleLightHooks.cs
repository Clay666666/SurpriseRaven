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
    private static readonly float[] DownStep = [2, 5, 8.5f, 10.2f, 11.6f, 16, 22, 28, 34];

    // A broad pool catches the shallow tread. The bevel interrupts it; weaker bounced light
    // reaches the vertical stone below. The outside edge is clipped at the end of the step.
    internal static float ReflectedIntensity(float x, float y)
    {
        float dx = (x + 6) / (x < -6 ? 107f : 46f);
        float dy = (y - 4) / 30f;
        float falloff = Math.Max(0, 1 - dx * dx - dy * dy);
        float face = y < 10.3f ? 0.58f : y < 12 ? 0.17f : 0.43f;
        return face * falloff * falloff;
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
