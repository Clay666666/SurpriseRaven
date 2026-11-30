using Godot;

namespace SurpriseRaven.Hooks.Raven;

internal static class RavenCampCharacterFrameHooks
{
    internal static string? Animation(int act) => act switch
    {
        0 => "overgrowth_loop", 1 => "hive_loop", 2 => "glory_loop", _ => null
    };

    internal static Transform2D SeatBasis(Transform2D scene, int slot)
    {
        var baked = new Transform2D(scene.X, scene.Y, Vector2.Zero);
        return slot % 2 == 1 ? baked * Transform2D.FlipX : baked;
    }

    internal static bool HasBounds(Rect2 box) => box.HasArea() && box.Position.IsFinite() && box.End.IsFinite();

    internal static Transform2D Fit(Rect2 body, Rect2? companion, Vector2 bounds, out float lift)
    {
        var foot = new Vector2(body.GetCenter().X, body.End.Y);
        var all = body;
        lift = 0f;
        if (companion is { } pet)
        {
            lift = Math.Max(0f, pet.End.Y - foot.Y);
            pet.Position -= new Vector2(0, lift);
            all = all.Merge(pet);
        }
        float width = 2f * Math.Max(foot.X - all.Position.X, all.End.X - foot.X);
        float scale = Math.Min(bounds.X / width, bounds.Y / all.Size.Y);
        return new Transform2D(Vector2.Right * scale, Vector2.Down * scale, -foot * scale);
    }
}
