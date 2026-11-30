#if !BEFORE
using Godot;
using SurpriseRaven.Hooks.Raven;
using static RavenPreview.Drawing;

namespace RavenPreview;

internal sealed record BirdFrame(int[] art, float[] matrix, float alpha, string action);
internal sealed record ItemFrame(int kind, float[] at, float[] scale, float alpha);

internal sealed class Clips(Drawing draw, RavenTimings timings)
{
    internal const int Fps = 20;
    private const int Steps = 3;
    private const double Dt = 1d / (Fps * Steps);

    private BirdFrame Bird(RavenBirdMotion bird) => new(
        bird.Visible ? draw.Layer(p => RavenBirdArtHooks.Paint(p, bird.Pose, bird.PupilOffset)) : [],
        [.. Point(bird.Transform.X), .. Point(bird.Transform.Y), .. Point(bird.Transform.Origin)],
        N(bird.Alpha), bird.IdleAction.ToString());

    private static RavenBirdMotion NewBird(bool reduced = false) => new(RavenLayout.Perch, 7919) { ReducedMotion = reduced };

    internal BirdFrame[] Idle()
    {
        var bird = NewBird();
        var frames = new List<BirdFrame>();
        var seen = new HashSet<RavenIdleAction>();
        do
        {
            for (int k = 0; k < Steps; k++) bird.Update(Dt);
            if (bird.IdleAction != RavenIdleAction.None) seen.Add(bird.IdleAction);
            frames.Add(Bird(bird));
        } while (frames.Count < Fps*90 && (seen.Count < 3 || bird.IdleAction != RavenIdleAction.None));
        return frames.ToArray();
    }

    // Equilibrium poses for steering a standalone file without loading an engine.
    internal object LookGrid()
    {
        int[] xs = [-900, -480, -240, -120, -48, 0, 48, 120, 240, 480, 900];
        int[] ys = [-650, -260, -130, -65, -24, 0, 24, 65, 130, 260, 650];
        var poses = new List<BirdFrame>();
        foreach (int y in ys)
        foreach (int x in xs)
        {
            var bird = NewBird();
            Vector2 pointer = RavenLayout.Perch + new Vector2(x, y);
            for (int i = 0; i < 54; i++) bird.Update(Dt, pointer);
            poses.Add(Bird(bird));
        }
        return new { xs, ys, poses };
    }

    internal BirdFrame[] Turn()
    {
        var bird = NewBird();
        var frames = new List<BirdFrame>();
        var pointer = RavenLayout.Perch + new Vector2(400, 0);
        for (int i = 0; i < Fps*3; i++)
        {
            for (int k = 0; k < Steps; k++) bird.Update(Dt, pointer);
            if (bird.Turning) frames.Add(Bird(bird));
            else if (frames.Count > 0) { frames.Add(Bird(bird)); break; }
        }
        if (frames.Count < 3) throw new InvalidOperationException("Could not capture a perch turn.");
        return frames.ToArray();
    }

    internal object[] Round(bool bonus, bool swallow, bool reduced = false)
    {
        var bird = NewBird(reduced);
        var timeline = new RavenTimeline(timings, swallow, !swallow);
        var frames = new List<object>();
        var candles = Enumerable.Range(0, 10).Select(i => RavenCandleLight.Steady(RavenCandleLightHooks.IsLit(i, 3))).ToArray();
        int lights = 3, carry = 0;
        bool stake = true;
        double drop = -1, extinguish = -1;
        Vector2 release = default;
        float heldWidth = 56;
        const float holderWidth = 120;
        string cueName = "";
        for (int tick = 0; tick*Dt < timeline.TimeOf(RavenCue.Finish) + .7; tick++)
        {
            double t = tick * Dt;
            if (tick > 0) bird.Update(Dt);
            foreach (var cue in timeline.Advance(tick == 0 ? 0 : Dt))
            {
                cueName = cue.ToString();
                RavenBirdCuesHooks.Apply(bird, cue, timings);
                switch (cue)
                {
                    case RavenCue.Grab: stake = false; carry = 1; break;
                    case RavenCue.Gone: carry = 0; break;
                    case RavenCue.ReturnStart: carry = bonus ? 1 : 2; break;
                    case RavenCue.Drop:
                        carry = 0; drop = t; release = bird.CarryPosition; heldWidth = 56 * bird.Depth;
                        break;
                    case RavenCue.Ignite: lights = 4; break;
                    case RavenCue.Extinguish: lights = -1; extinguish = t; break;
                }
            }
            for (int i = 0; i < candles.Length; i++)
                candles[i] = candles[i].Advance(lights >= 0 && RavenCandleLightHooks.IsLit(i, lights), Dt);
            if (tick % Steps != 0) continue;
            var items = new List<ItemFrame>();
            if (stake)
            {
                float u = Math.Clamp((float)(t / timings.OfferFly), 0, 1);
                var at = new Vector2(590, 142).Lerp(RavenRewardDeliveryHooks.OfferingCenter, 1-(1-u)*(1-u));
                float size = N(Mathf.Lerp(1f, .64f, u));
                items.Add(new(1, Point(at), [size,size], 1));
            }
            if (carry != 0 && bird.Visible && !reduced)
                items.Add(new(carry, Point(bird.CarryPosition), Point(Vector2.One * (56f/96 * bird.Depth)), N(bird.Alpha)));
            if (drop >= 0)
            {
                for (int i = 0; i < (bonus ? 4 : 1); i++)
                {
                    double duration = reduced ? Math.Min(.30, timings.DropFall) : timings.DropFall;
                    var pose = RavenRewardDeliveryHooks.Sample(release, bonus ? RavenLayout.Slots[i] : RavenLayout.Altar,
                        (float)((t-drop)/duration), i, reduced, i == 0 ? heldWidth/holderWidth : .52f);
                    items.Add(new(bonus && i == 0 ? 1 : 2+i, Point(pose.Center), Point(pose.Scale * (holderWidth/96)), N(pose.Opacity)));
                }
            }
            var light = candles.Select((c, i) =>
            {
                var smoke = extinguish >= 0 && RavenCandleLightHooks.IsLit(i, 3)
                    ? RavenCandleLightHooks.Smoke(t-extinguish, i, reduced) : default;
                return new[] { N(c.Flame), N(c.Heat), N(smoke.Opacity), N((float)smoke.Frame), N(smoke.Scale.X), N(smoke.Scale.Y) };
            }).ToArray();
            frames.Add(new { bird = Bird(bird), items, light, cue = cueName, t = N((float)t) });
        }
        return frames.ToArray();
    }
}
#endif
