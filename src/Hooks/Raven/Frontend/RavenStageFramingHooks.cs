using Godot;
using static SurpriseRaven.Hooks.Raven.RavenStyleHooks;

namespace SurpriseRaven.Hooks.Raven;

internal static class RavenStageFramingHooks
{
    // Keep the title above the perched bird. Temporary flights use the whole sky.
    internal static Rect2 Perched => new(RavenLayout.Perch - new Vector2(120, 80), new Vector2(240, 130));

    internal static Transform2D Canvas(Vector2 size, float squash, float bannerHeight)
    {
        float scale = Mathf.Min(size.X / Design.X, size.Y * squash / Design.Y);
        float bannerLimit = (size.Y / 2 - bannerHeight - 4) * squash / (Design.Y / 2 - Perched.Position.Y);
        if (bannerLimit > 0) scale = Math.Min(scale, bannerLimit);
        var stretch = new Vector2(scale, scale / squash);
        return new(new Vector2(stretch.X, 0), new Vector2(0, stretch.Y), (size - Design * stretch) / 2);
    }

    // Fade before an outstretched wing reaches the header. Following the body
    // through the arc avoids flashing the title between successive wingbeats.
    internal static float HeaderOpacity(Rect2 header, Vector2 center, float birdAlpha)
    {
        var outside = (center - header.GetCenter()).Abs() - header.Size / 2;
        float distance = Math.Max(outside.X, outside.Y);
        float overlap = 1 - Mathf.SmoothStep(175, 405, distance);
        return 1 - overlap * Mathf.SmoothStep(0, 0.3f, birdAlpha);
    }
}
