#if !BEFORE
using Godot;
using SurpriseRaven.Hooks.Raven;
using static RavenPreview.Drawing;

namespace RavenPreview;

internal sealed record BirdFrame(int[] body, int[] head, int[] pupil, int[] wing, float[] matrix, float shakeAngle, float hopHeight, float cheekShift,
    float[] headMatrix, float[] eyeOffset, float lid, float grip, float alpha, string action, bool gazeLocked);
internal sealed record ItemFrame(int kind, float[] at, float[] scale, float alpha, bool held = false);

internal sealed class Clips(Drawing draw, RavenTimings timings)
{
    internal const int Fps = 30;
    private const int Steps = 2;
    private const double Dt = 1d / (Fps * Steps);

    private static float[] Matrix(Transform2D t) => [t.X.X,t.X.Y,t.Y.X,t.Y.Y,t.Origin.X,t.Origin.Y];

    private BirdFrame Bird(RavenBirdMotion bird, bool recordGaze = false)
    {
        var pose = bird.Pose;
        float cheekShift = RavenBirdEyeHooks.CheekShift(pose.HeadShake);
        int[] body = [], head = [], pupil = [], wing = [];
        if (bird.Visible)
        {
            body = draw.Layer(p => RavenBirdArtHooks.PaintBody(p, pose));
            wing = draw.Layer(p => RavenBirdArtHooks.PaintNearWing(p, pose));
            var full = draw.Layer(p => RavenBirdArtHooks.PaintHead(p, pose, Vector2.Zero));
            var eye = draw.Layer(p => RavenBirdEyeHooks.Paint(p.At(Vector2.Right * cheekShift), pose.Blink, Vector2.Zero));
            if (!full.AsSpan(full.Length-eye.Length).SequenceEqual(eye))
                throw new InvalidOperationException("The exported head and open eye must use the same painted eye geometry.");
            // The aperture follows the head. The remaining eye shapes translate within it.
            pupil = eye[1..];
            head = full[..^pupil.Length];
        }
        return new(body, head, pupil, wing, Matrix(bird.Transform), bird.IdleShakeAngle, bird.HopHeight, cheekShift,
            Matrix(recordGaze || bird.GazeLocked ? bird.HeadWorld : bird.NaturalHeadWorld), Point(bird.PupilOffset),
            1 - .88f * pose.Blink, bird.GrabAnchorWeight, N(bird.Alpha), bird.IdleAction.ToString(), bird.GazeLocked);
    }

    private static RavenBirdMotion NewBird(bool reduced = false) => new(RavenLayout.Perch, 7919) { ReducedMotion = reduced };

    internal BirdFrame[] Idle()
    {
        var bird = NewBird();
        var frames = new List<BirdFrame>();
        var missing = Enum.GetValues<RavenIdleAction>().Where(action => action != RavenIdleAction.None).ToHashSet();
        int settledFrames = 0;
        do
        {
            for (int k = 0; k < Steps; k++) bird.Update(Dt);
            missing.Remove(bird.IdleAction);
            settledFrames = bird.IdleAction == RavenIdleAction.None ? settledFrames + 1 : 0;
            frames.Add(Bird(bird));
            if (frames.Count >= Fps * 240)
                throw new InvalidOperationException("The idle replay did not capture every gesture.");
        } while (missing.Count > 0 || settledFrames < Fps / 2);
        return frames.ToArray();
    }

    internal static BirdFrame[] Gesture(BirdFrame[] idle, RavenIdleAction gesture)
    {
        string action = gesture.ToString();
        int start = Array.FindIndex(idle, frame => frame.action == action);
        int settled = Array.FindIndex(idle, start, frame => frame.action != action);
        return idle[Math.Max(0, start - Fps / 3)..Math.Min(idle.Length, settled + Fps / 2)];
    }

    internal BirdFrame[] TurnReplay()
    {
        var bird = NewBird();
        var frames = new List<BirdFrame>();
        void Track(Vector2? pointer, int frameCount)
        {
            for (int i = 0; i < frameCount; i++)
            {
                for (int k = 0; k < Steps; k++) bird.Update(Dt, pointer);
                frames.Add(Bird(bird, recordGaze: true));
            }
        }
        Track(null, Fps / 3);
        int framesPerSide = Fps * 5 / 2;
        Track(RavenLayout.Perch + Vector2.Right * 400, framesPerSide);
        Track(RavenLayout.Perch + Vector2.Left * 400, framesPerSide);
        return frames.ToArray();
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
        bool releaseFramePending = false;
        double drop = -1, extinguish = -1;
        Vector2 release = default;
        float heldWidth = 56;
        const float holderWidth = 120;
        string cueName = "";
        for (int tick = 0; tick*Dt < timeline.TimeOf(RavenCue.Finish) + .7; tick++)
        {
            double t = tick * Dt;
            if (reduced || t + 1e-9 >= timings.OfferFly) timeline.StakeSettled();
            bird.SetOfferingGaze(timeline.GazeLocked || releaseFramePending);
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
                        timeline.RewardProduced();
                        releaseFramePending = true;
                        break;
                    case RavenCue.Ignite: lights = 4; break;
                    case RavenCue.Extinguish: lights = -1; extinguish = t; break;
                    case RavenCue.Finish when swallow: releaseFramePending = true; break;
                }
            }
            for (int i = 0; i < candles.Length; i++)
                candles[i] = candles[i].Advance(lights >= 0 && RavenCandleLightHooks.IsLit(i, lights), Dt);
            if (tick % Steps != 0) continue;
            var items = new List<ItemFrame>();
            if (stake)
            {
                float u = reduced || timings.OfferFly <= 0 ? 1 : Math.Clamp((float)(t / timings.OfferFly), 0, 1);
                var at = new Vector2(590, 142).Lerp(RavenRewardDeliveryHooks.OfferingCenter, 1-(1-u)*(1-u));
                float size = N(Mathf.Lerp(1f, .64f, u));
                items.Add(new(1, Point(at), [size,size], 1));
            }
            if (carry != 0 && bird.Visible && !reduced)
                items.Add(new(carry, Point(bird.CarryPosition), Point(Vector2.One * (56f/96 * bird.Depth)), N(bird.Alpha), held: true));
            if (drop >= 0)
            {
                for (int i = 0; i < (bonus ? 4 : 1); i++)
                {
                    double duration = reduced ? Math.Min(.30, timings.DropFall) : timings.DropFall;
                    var home = bonus ? RavenLayout.Slots[i] : RavenLayout.Altar;
                    float progress = (float)((t-drop)/duration);
                    var pose = RavenRewardDeliveryHooks.Sample(release, home, progress, i, reduced, i == 0 ? heldWidth/holderWidth : .52f);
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
            releaseFramePending = false;
        }
        return frames.ToArray();
    }
}
#endif
