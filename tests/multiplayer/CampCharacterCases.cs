using Godot;
using SurpriseRaven.Hooks.Raven;

internal static class CampCharacterCases
{
    internal static void Run()
    {
        Program.Check(Enumerable.Range(0, 3).Select(RavenCampCharacterFrameHooks.Animation)
            .SequenceEqual(new[] { "overgrowth_loop", "hive_loop", "glory_loop" })
            && RavenCampCharacterFrameHooks.Animation(3) == null, "Use the native camp track for each act");
        var scene = new Transform2D(new Vector2(-0.75f, 0), new Vector2(0, 0.8f), new Vector2(-2, 42));
        foreach (int slot in Enumerable.Range(0, 4))
        {
            var basis = RavenCampCharacterFrameHooks.SeatBasis(scene, slot);
            Program.Check(basis.X == (slot % 2 == 0 ? scene.X : -scene.X) && basis.Y == scene.Y
                && basis.Origin == Vector2.Zero, "Seat reflection keeps authored axes and drops the room offset");
        }

        var hero = new Rect2(-220, -430, 420, 665);
        var box = new Vector2(160, 124);
        foreach (var pet in new Rect2?[] { null, new(-470, 160, 320, 160), new(150, -520, 185, 200) })
        {
            var fit = RavenCampCharacterFrameHooks.Fit(hero, pet, box, out float lift);
            Program.Check((fit * new Vector2(hero.GetCenter().X, hero.End.Y)).IsZeroApprox(),
                "Hero sole stays at the seat origin, including its baked-hitbox fallback");
            Program.Check(Inside(fit * hero, box), "Whole camp body fits its assigned box");
            if (pet is not { } companion) continue;
            companion.Position -= new Vector2(0, lift);
            Program.Check(Inside(fit * companion, box) && companion.End.Y <= hero.End.Y,
                "Both front and rear Osty fit the same seat");
        }
        Program.Check(!RavenCampCharacterFrameHooks.HasBounds(default)
            && !RavenCampCharacterFrameHooks.HasBounds(new Rect2(float.NaN, 0, 2, 3)),
            "Empty and non-finite live measurements use the authored box");
    }

    private static bool Inside(Rect2 art, Vector2 box) =>
        art.Position.X >= -box.X / 2 - 0.01f && art.End.X <= box.X / 2 + 0.01f
        && art.Position.Y >= -box.Y - 0.01f && art.End.Y <= 0.01f;
}
