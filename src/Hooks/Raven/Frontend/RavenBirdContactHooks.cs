using Godot;

namespace SurpriseRaven.Hooks.Raven;

internal sealed partial class RavenBirdMotion
{
    private double _contactAt = -1;
    internal static Vector2 OfferingCenter => RavenLayout.Altar - new Vector2(0, 22);
    internal Vector2 BeakPosition => HeadWorld * RavenBirdMarchHeadHooks.BillTip(_pose);
    internal Vector2 CarryPosition => BeakPosition + new Vector2(0, 19 * Depth);

    // Follow the flight tangent, levelling as the bird brakes for the lamp.
    private static float Pitch(Vector2 velocity, float flare)
    {
        float noseUp = Mathf.Atan2(-velocity.Y, Mathf.Max(Mathf.Abs(velocity.X), 1));
        return Mathf.Clamp(noseUp * 0.5f, -0.5f, 0.42f) * Mathf.SmoothStep(0, 220, velocity.Length()) + 0.28f * flare;
    }

    private void UpdateContactPose()
    {
        _pose.TurnFront = 1 - Mathf.Abs(Facing);
        _pose.FootLift = _pose.FarFootLift = 0;
        _pose.Ruffle = _pose.Blink = 0;
        _pose.NeckOffset = Vector2.Zero;
        if (_contactAt < 0) return;

        float relative = (float)(_flightTime - _contactAt);
        float reach = Mathf.SmoothStep(-0.45f, -0.06f, relative) * (1 - Mathf.SmoothStep(0.02f, 0.32f, relative));
        // Dip the shoulders into the shallow pass so the neck and bill reach together.
        Rotation -= .14f * Facing * reach;
        _pose.Head -= (_landing ? 0.36f : 0.50f) * reach;
        _pose.NeckOffset = new Vector2(-7, 3) * reach;
        if (_landing)
        {
            float release = Mathf.SmoothStep(-0.09f, 0, relative) * (1 - Mathf.SmoothStep(0.05f, 0.25f, relative));
            _pose.Beak = Math.Max(_pose.Beak, 0.22f + 0.73f * release);
            if (relative > 0.25f) _pose.Beak = 0;
            return;
        }
        float open = Mathf.SmoothStep(-0.32f, -0.14f, relative) * (1 - Mathf.SmoothStep(-0.09f, 0, relative));
        _pose.Beak = Math.Max(_pose.Beak, open * 0.9f + 0.16f * reach);
        // The short neck extension stays seated in the breast. Steer the whole
        // bird through the grip so its bill, head and shoulders arrive together.
        float grip = Mathf.SmoothStep(-0.17f, -0.035f, relative) * (1 - Mathf.SmoothStep(0.04f, 0.20f, relative));
        if (grip > 0)
        {
            const float trim = 8f;
            Vector2 error = GrabTip - NaturalHeadWorld * RavenBirdArtHooks.BeakTip;
            // Ease into a bounded trim as the authored swoop crosses the offering.
            Position += error * (grip * trim / Mathf.Sqrt(trim * trim + error.LengthSquared()));
        }
    }
}
