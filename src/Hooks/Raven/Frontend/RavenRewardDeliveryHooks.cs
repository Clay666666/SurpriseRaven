using Godot;

namespace SurpriseRaven.Hooks.Raven;

internal readonly record struct RavenRewardPose(Vector2 Center, Vector2 Scale, float Opacity);

internal static class RavenRewardDeliveryHooks
{
    internal static Vector2 OfferingCenter => RavenBirdMotion.OfferingCenter;

    // All items settle within the time between Drop and Reveal, including the fourth bonus slot.
    internal static RavenRewardPose Sample(Vector2 from, Vector2 home, float progress, int order, bool reduced,
        float initialScale = 0.52f)
    {
        float t = Mathf.Clamp(progress, 0, 1);
        if (reduced) return new(home, Vector2.One, t);
        float delay = Math.Min(order, 3) * 0.08f;
        float local = Mathf.Clamp((t - delay) / (1 - delay), 0, 1);
        float fall = Math.Min(1, local / 0.84f);
        var center = new Vector2(Mathf.Lerp(from.X, home.X, Mathf.SmoothStep(0, 1, fall)),
            Mathf.Lerp(from.Y, home.Y, fall * (0.20f + 0.80f * fall)));
        float settle = Mathf.Clamp((local - 0.84f) / 0.16f, 0, 1);
        float compression = 4 * settle * (1 - settle);
        float size = Mathf.Lerp(initialScale, 1, fall);
        return new(center, new Vector2(size + 0.035f * compression, size - 0.055f * compression),
            order == 0 ? 1 : Mathf.Clamp(local / 0.2f, 0, 1));
    }
}
