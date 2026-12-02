using Godot;

namespace SurpriseRaven.Hooks.Raven;

internal readonly record struct RavenBirdFoot(Transform2D Grip, Vector2 Hip, Vector2 Hock, Vector2 Ankle,
    Vector2 Pad, Vector2 Forward, Vector2 Across, float Length, float Open, float Tuck, bool Near)
{
    internal void PaintShank(RavenPen body) => RavenBirdFootArtHooks.Shank(body.With(Grip), this);
    internal void PaintPalm(RavenPen body) => RavenBirdFootArtHooks.Palm(body.With(Grip), this);
    internal void Paint(RavenPen body) { PaintShank(body); PaintPalm(body); }
}

internal static class RavenBirdFootArtHooks
{
    private const float PalmScale = 1.22f;
    private static readonly Color Ink = new("171722"), Skin = new("696772"), Silver = new("94a0b0"), Copper = new("bd8c69");
    private static readonly Color Light = Skin.Lerp(Silver, .61f), Warm = Skin.Lerp(Copper, .67f), Shadow = Skin.Darkened(.29f);
    private static readonly Vector2[] Heel =
        [new(-3.40f,-.60f),new(-2.15f,-2.05f),new(.40f,-2.45f),new(2.90f,-1.35f),
         new(3.45f,.25f),new(2.15f,1.58f),new(-.10f,2.15f),new(-2.64f,1.50f)];
    private static readonly Vector2[] OpenHeel =
        [new(-3.40f,-.60f),new(-2.35f,-1.65f),new(.25f,-2.45f),new(3.16f,-2.36f),
         new(3.45f,-.05f),new(3.10f,2.00f),new(0,2.15f),new(-2.75f,1.10f)];
    private static readonly Vector2[] Hook = RavenPen.Curve(
        [new(-1,-1.15f),new(1,-.96f),new(2.55f,.18f),new(2.87f,1.77f),new(1.80f,3.69f),
         new(1.53f,2.25f),new(.36f,1.73f),new(-.8f,.94f)], 3);
    // On a lifted foot the pad continues up to the first joint of each foretoe.
    // The two notches leave all three free digits distinct beyond their bases.
    private static readonly Vector2[] Forepad = RavenPen.Curve(
        [new(-2.40f,-1.1f),new(-.8f,-2.26f),new(1.7f,-2.42f),new(4.4f,-2.94f),
         new(6.12f,-3.21f),new(6.2f,-2.63f),new(4.52f,-1.26f),
         new(6.36f,-.91f),new(7.92f,-.60f),new(7.66f,.35f),new(4.57f,.95f),
         new(5.40f,2.14f),new(5.49f,2.77f),new(4.61f,2.80f),new(2.20f,1.89f),
         new(.1f,2.12f),new(-1.88f,1.45f),new(-2.77f,.16f)], 3);

    private static Color Tone(Color color, bool near) => near ? color : color.Darkened(.32f);

    private static Vector2[] Ribbon(Vector2[] spine, float[] radii)
    {
        var rim = new Vector2[2 * spine.Length];
        for (int i = 0; i < spine.Length; i++)
        {
            var axis = (spine[Math.Min(i + 1, spine.Length - 1)] - spine[Math.Max(0, i - 1)]).Normalized();
            var normal = new Vector2(-axis.Y, axis.X) * radii[i];
            rim[i] = spine[i] + normal;
            rim[^(i + 1)] = spine[i] - normal;
        }
        return rim;
    }

    internal static void Shank(RavenPen pen, in RavenBirdFoot leg)
    {
        var hip = leg.Hip; var hock = leg.Hock; var ankle = leg.Ankle;
        var shin = (ankle - hock).Normalized(); var across = new Vector2(-shin.Y, shin.X);
        var skin = Tone(Skin, leg.Near);
        var upper = Ribbon([hip, hip.Lerp(hock,.24f), hip.Lerp(hock,.70f), hock], [.12f,1.18f,1.68f,2.45f]);
        pen.Fill(upper, skin);
        pen.Stroke(upper, Ink, .85f, true);
        var lower = Ribbon([hock, hock.Lerp(ankle,.20f), hock.Lerp(ankle,.46f), hock.Lerp(ankle,.80f), ankle],
            [2.45f,2.2f,2.1f,1.87f,2.6f]);
        pen.Fill(lower, skin);
        pen.Stroke(lower, Ink, .94f, true);
        pen.Fill([hock + across * 1.9f, hock.Lerp(ankle,.29f) + across,
            ankle + across * .6f, ankle - across * 1.3f, hock - across], Tone(Shadow,leg.Near));
        for (int i = 0; i < 3; i++)
        {
            var p = hock.Lerp(ankle, (i + .55f) / 3.3f);
            Vector2 a = p - across * 1.6f, b = p + across * 1.5f + shin * .54f;
            pen.Stroke([a, a.Lerp(b,.53f) + shin * .43f, b], Tone(Light,leg.Near), .92f);
        }
        pen.Stroke([hock.Lerp(ankle,.57f) + across * 1.47f, ankle + across * 1.38f], Tone(Warm,leg.Near), .53f);
    }

    internal static void Palm(RavenPen pen, in RavenBirdFoot leg)
    {
        var foot = pen.With(new Transform2D(leg.Forward * (PalmScale * leg.Length),
            leg.Across * (PalmScale * (1 - .30f * leg.Tuck)), leg.Ankle));
        Digit(foot, leg, 9.10f, -3.55f, 1.02f);
        Digit(foot, leg, -6.90f, 3.05f, 1.10f);
        Digit(foot, leg, 12.05f, 0, 1.22f);
        Digit(foot, leg, 6.50f, 3.45f, 1.15f);
        var pad = new Vector2[Heel.Length];
        for (int i = 0; i < pad.Length; i++) pad[i] = Heel[i].Lerp(OpenHeel[i],leg.Open);
        foot.Ramp(RavenPen.Curve(pad,4), Tone(Light,leg.Near), Tone(Skin,leg.Near), new(-1,-2), new(2,1.3f));
        foot.Stroke([new(-3.05f,.8f), new(-2.15f,1.68f), new(-.4f,1.98f)], Tone(Warm,leg.Near), .75f);
        if (leg.Open > .02f)
        {
            var crease = foot.Faded(leg.Open);
            crease.Ramp(Forepad,Tone(Light,leg.Near),Tone(Skin,leg.Near),new(1,-2.3f),new(1,2.6f));
            crease.Stroke([new(3.36f,-1.09f),new(4.11f,-1.15f),new(4.83f,-1.39f)], Tone(Shadow,leg.Near), .26f);
            crease.Stroke([new(3.28f,.67f),new(4,.72f),new(4.74f,1.06f)], Tone(Shadow,leg.Near), .26f);
        }
    }

    private static void Digit(RavenPen foot, in RavenBirdFoot leg, float x, float y, float size)
    {
        float dir = Math.Sign(x), open = leg.Open, front = x > 0 ? open : 0;
        // Only the toe bases meet. The three ends keep independent spaces
        // and curved nails even when the pad and the first joints lie flat.
        var root = new Vector2(2.62f, y * .45f);
        var end = new Vector2(x, y * (x > 0 ? 1 + .13f * open : 1 - .52f * open));
        Vector2[] spine = [new Vector2(0,.1f).Lerp(root, front),
            new Vector2(x * .28f,y * .25f - .05f).Lerp(root.Lerp(end,.19f),front),
            new Vector2(x * .53f,y * .57f - .9f).Lerp(root.Lerp(end,.46f),front),
            new Vector2(x * .72f,y * .83f - .42f).Lerp(root.Lerp(end,.72f),front),
            new Vector2(x * .91f,y - .19f).Lerp(root.Lerp(end,.91f),front),end];
        var digit = RavenPen.Curve(Ribbon(spine,[1.55f*size,(1.74f-.30f*open)*size,1.36f*size,
            (1.52f-.29f*open)*size,(1.17f-.12f*open)*size,.82f*size]),3);
        foot.Ink(digit, Tone(Skin,leg.Near), .98f);
        var ball = spine[3];
        var knuckle = foot.Faded(1 - .80f * open);
        knuckle.Fill(RavenPen.Curve([ball+new Vector2(-1.13f*dir,-.89f), ball+new Vector2(.08f,-1.30f),
            ball+new Vector2(1.08f*dir,-.64f), ball+new Vector2(.45f*dir,.04f), ball+new Vector2(-.73f*dir,-.14f)],3),
            Tone(Light,leg.Near));
        var nail = foot.With(new Transform2D(0,new Vector2(dir,1 - .63f * open),0,end));
        nail.Fill(Hook, Ink);
        nail.Fill([new(-.52f,-.72f),new(1.18f,-.36f),new(2.06f,.47f),new(.22f,.05f)], Tone(Warm,leg.Near));
    }
}
