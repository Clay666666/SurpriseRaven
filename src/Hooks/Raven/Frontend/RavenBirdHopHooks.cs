using Godot;

namespace SurpriseRaven.Hooks.Raven;

internal sealed partial class RavenBirdMotion
{
    // Seconds on the gesture clock. The interval between arcs is weight on the cap.
    private const float FirstLift = 0.18f, FirstLand = 0.54f, SecondLift = 0.73f, SecondLand = 1.05f;
    private float _hopRecoveryTime = -1, _hopRecoveryEnd;
    internal float HopHeight { get; private set; }
    internal float IdleShakeAngle => 0.14f * _pose.HeadShake * (Facing < 0 ? -1 : 1);

    private void InterruptHop()
    {
        if (IdleAction != RavenIdleAction.DoubleHopShake || HopHeight <= 0) return;
        _hopRecoveryTime = (float)_actionTime;
        _hopRecoveryEnd = _hopRecoveryTime < FirstLand ? SecondLift : SecondLand + 0.18f;
    }

    private void ClearHop()
    {
        _hopRecoveryTime = -1;
        HopHeight = _pose.HeadShake = 0;
    }

    private (float Bend, float Tuck) UpdateHop(float dt)
    {
        float t;
        if (IdleAction == RavenIdleAction.DoubleHopShake) t = (float)_actionTime;
        else if (_hopRecoveryTime >= 0)
        {
            t = Math.Min(_hopRecoveryTime + dt, _hopRecoveryEnd);
            _hopRecoveryTime = t < _hopRecoveryEnd ? t : -1;
        }
        else
        {
            HopHeight = _pose.HeadShake = 0;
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
        HopHeight = (24 * one + 19 * two) * motion;
        float bend = Bend(t, 0, 0.12f, FirstLift) + Bend(t, FirstLand, 0.61f, SecondLift)
            + Bend(t, SecondLand, 1.12f, 1.23f);
        float shake = Mathf.Clamp((t - 1.25f) / 0.72f, 0, 1);
        _pose.HeadShake = Mathf.Sin(shake * Mathf.Tau * 1.75f) * Mathf.SmoothStep(0, 0.12f, shake)
            * (1 - Mathf.SmoothStep(0.40f, 1, shake)) * motion;
        return (6.5f * bend * motion, 0.65f * (one + two) * motion);
    }
}
