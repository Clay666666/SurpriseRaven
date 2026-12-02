using Godot;

namespace SurpriseRaven.Hooks.Raven;

internal sealed partial class RavenBirdMotion
{
    // Seconds on the gesture clock. The interval between arcs is weight on the cap.
    private const float FirstLift = 0.08f, FirstLand = 0.29f, SecondLift = 0.35f, SecondLand = 0.53f;
    internal const float StretchLiftRadians = 0.74f;
    private float _hopRecoveryTime = -1, _hopRecoveryEnd;
    internal float HopHeight { get; private set; }

    private void InterruptHop()
    {
        if (IdleAction != RavenIdleAction.DoubleHopStretch) return;
        if (_pose.HeadStretch > 0) _pose.Beak = 0;
        _pose.HeadStretch = 0;
        if (HopHeight <= 0) return;
        _hopRecoveryTime = (float)_actionTime;
        _hopRecoveryEnd = _hopRecoveryTime < FirstLand ? SecondLift : 0.59f;
    }

    private void ClearHop()
    {
        _hopRecoveryTime = -1;
        HopHeight = _pose.HeadStretch = 0;
    }

    private (float Bend, float Tuck) UpdateHop(float dt)
    {
        float t;
        if (IdleAction == RavenIdleAction.DoubleHopStretch) t = (float)_actionTime;
        else if (_hopRecoveryTime >= 0)
        {
            t = Math.Min(_hopRecoveryTime + dt, _hopRecoveryEnd);
            _hopRecoveryTime = t < _hopRecoveryEnd ? t : -1;
        }
        else
        {
            HopHeight = _pose.HeadStretch = 0;
            return default;
        }

        static float Arc(float time, float lift, float land)
        {
            float u = Mathf.Clamp((time - lift) / (land - lift), 0, 1);
            return 4 * u * (1 - u);
        }
        static float Bend(float time, float start, float bottom, float end) =>
            Mathf.SmoothStep(start, bottom, time) * (1 - Mathf.SmoothStep(bottom, end, time));

        float one = Arc(t, FirstLift, FirstLand), two = Arc(t, SecondLift, SecondLand);
        float motion = ReducedMotion ? 0.18f : 1;
        HopHeight = (34 * one + 27 * two) * (ReducedMotion ? 0.13f : 1);
        float bend = Bend(t, 0, 0.05f, FirstLift) + Bend(t, FirstLand, 0.32f, SecondLift)
            + Bend(t, SecondLand, 0.56f, 0.59f);
        if (IdleAction == RavenIdleAction.DoubleHopStretch)
        {
            _pose.HeadStretch = Mathf.SmoothStep(0.59f, 0.69f, t) * (1 - Mathf.SmoothStep(1.03f, 1.14f, t)) * motion;
            float gape = Mathf.SmoothStep(0.63f, 0.70f, t) * (1 - Mathf.SmoothStep(1.02f, 1.11f, t));
            _pose.Beak = Math.Max(_pose.Beak, gape * (ReducedMotion ? 0.40f : 1));
        }
        return (6.5f * bend * motion, 0.65f * (one + two) * motion);
    }
}
