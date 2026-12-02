using Godot;
using SurpriseRaven.Hooks.Raven;
using static Program;

internal static class PropVisualCases
{
    internal static void Run()
    {
        CheckAltar();
        foreach (var viewport in new Vector2[] { new(1280,720), new(1920,1080), new(1680,1050),
            new(1920,1200), new(1920,1440), new(1440,1080), new(2560,1080) })
        {
            var ground = RavenLayout.Ground(viewport);
            Check(ground.Position.X == 0 && ground.End.IsEqualApprox(viewport)
                && Mathf.IsEqualApprox(ground.Size.Y, viewport.Y / 3),
                $"Stone covers both lower corners and the bottom third at {viewport}");
            var sky = RavenLayout.Sky(viewport);
            Vector2 atlas = new(2048, 768);
            var crop = RavenLayout.StarfieldCrop(atlas, sky.Size);
            Check(sky.Position == Vector2.Zero && sky.Size.X == viewport.X && sky.End.Y == ground.Position.Y
                && Mathf.IsEqualApprox(2 * crop.GetCenter().X, atlas.X) && Mathf.IsEqualApprox(crop.End.Y, atlas.Y)
                && Mathf.IsEqualApprox(crop.Size.Aspect(), sky.Size.Aspect())
                && (Mathf.IsEqualApprox(crop.Size.X, atlas.X) || Mathf.IsEqualApprox(crop.Size.Y, atlas.Y)),
                $"Sky covers the upper band without distortion, centred horizontally and aligned to the horizon at {viewport}");
        }
        foreach (int fps in new[] { 30, 60, 144 }) CheckLight(fps);
        foreach (int count in new[] { 0, 3, 6 })
        {
            var lit = Enumerable.Range(0, RavenLayout.Candles.Length)
                .Where(i => RavenCandleLightHooks.IsLit(i, count));
            Check(lit.SequenceEqual(Enumerable.Range(0, count).Concat([6, 7, 8, 9])),
                "The progress lights precede the same four permanent lights");
        }
        var reflection = new PaintCounts();
        RavenCandleLightHooks.GroundReflection(new RavenPen(reflection), 6, 0);
        Check(reflection.Ops == 0, "Extinguished brass stands leave cool stone in front of the altar");
        RavenCandleLightHooks.GroundReflection(new RavenPen(reflection), 6, 1);
        Check(reflection.Shades > 0, "Brass lamps spill warm light onto the foreground stones");
        reflection = new PaintCounts();
        RavenCandleLightHooks.StoneReflection(new RavenPen(reflection), 0);
        Check(reflection.Ops == 0, "Dark pillars cast no warm reflection on a cold stone step");
        RavenCandleLightHooks.StoneReflection(new RavenPen(reflection), 1);
        Check(reflection.Shades > 0 && reflection.Strokes == 0
            && RavenCandleLightHooks.ReflectedIntensity(-6, 5) > RavenCandleLightHooks.ReflectedIntensity(-58, 5)
            && RavenCandleLightHooks.ReflectedIntensity(-6, 16) > RavenCandleLightHooks.ReflectedIntensity(-6, 26)
            && RavenCandleLightHooks.ReflectedIntensity(-110, 18) == 0,
            "A lit pillar casts a local warm patch that falls off across the step and down its riser");
    }

    private static void CheckLight(int fps)
    {
        var state = RavenCandleLight.Steady(false);
        double dt = 1.0 / fps;
        state = state.Advance(true, dt);
        Check(state.Flame > state.Heat && state.Heat > 0, "Flame precedes the warm wax");
        for (int i = 0; i < fps; i++) state = state.Advance(true, dt);
        Check(state == RavenCandleLight.Steady(true), "The wax reaches the steady lit state");
        for (int i = 0; i < fps / 5; i++) state = state.Advance(false, dt);
        Check(state.Flame == 0 && state.Heat > 0, "The extinguished wick and rim retain a short afterglow");
        for (int i = 0; i < fps; i++) state = state.Advance(false, dt);
        Check(state == default, "Heat reaches zero after extinction");
        Check(RavenCandleArtHooks.Flicker(dt, 1, true) == RavenCandleArtHooks.Flicker(1, 1, true)
            && RavenCandleArtHooks.FlameFrame(dt, 1, true) == RavenCandleArtHooks.FlameFrame(1, 1, true),
            "Reduced motion holds flame phase and luminance steady");
        var quiet = RavenCandleLightHooks.Smoke(0.22, 1, true);
        var normal = RavenCandleLightHooks.Smoke(0.62, 1, false);
        Check(quiet.Opacity > 0 && quiet.Opacity < normal.Opacity && quiet.Scale.Y < normal.Scale.Y
            && RavenCandleLightHooks.Smoke(RavenCandleLightHooks.SmokeLife(1, true), 1, true).Opacity == 0,
            "Reduced smoke stays short, faint and ends at its own cutoff");
    }

    private static void CheckAltar()
    {
        var radius = RavenSacrificeArtHooks.Radius;
        foreach (var scale in new[] { Vector2.One, new Vector2(0.62f, 0.51f), new Vector2(1.3f, 0.79f) })
        {
            var toViewport = new Transform2D(0, scale, 0, new(234, 643));
            foreach (var edge in RavenSacrificeArtHooks.Boundary(Vector2.Zero, radius))
            {
                Vector2 inside = toViewport.AffineInverse() * (toViewport * (edge * 0.99f));
                Vector2 outside = toViewport.AffineInverse() * (toViewport * (edge * 1.01f));
                if (!RavenSacrificeArtHooks.Contains(inside, radius) || RavenSacrificeArtHooks.Contains(outside, radius))
                    throw new InvalidOperationException("The engraved outer ring and drop boundary diverged");
            }
            Check(RavenSacrificeArtHooks.Contains(Vector2.Zero, radius) && !RavenSacrificeArtHooks.Contains(radius, radius),
                "The altar accepts its center and rejects the rectangular corner under page scaling");
        }
        int Count(bool available, bool hot, float accepted)
        {
            var trace = new PaintCounts();
            RavenSacrificeArtHooks.Paint(new RavenPen(trace), radius, available, hot, accepted);
            return trace.Ops;
        }
        int closed = Count(false, false, 0), ready = Count(true, false, 0), hot = Count(true, true, 0);
        Check(closed > 0 && ready > closed && hot > ready && Count(false, true, 0) == closed,
            "The engraving remains visible and only an available ring reacts to drag hover");
        Check(Count(false, false, 1) > closed, "An accepted offering remains visible after input closes");
    }

    private sealed class PaintCounts : IRavenPainter
    {
        public int Ops, Shades, Strokes;
        public void Fill(Vector2[] points, Color color) => Ops++;
        public void Shade(Vector2[] points, Color[] colors) { Ops++; Shades++; }
        public void Stroke(Vector2[] points, Color color, float width, bool closed) { Ops++; Strokes++; }
    }
}
