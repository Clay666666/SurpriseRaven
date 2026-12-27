using Godot;
using SurpriseRaven.Hooks.Raven;

internal static class RewardDeliveryCases
{
    internal static void Run()
    {
        var timings = new RavenTimings();
        var timeline = new RavenTimeline(timings, false, true);
        double drop = timeline.TimeOf(RavenCue.Drop), reveal = timeline.TimeOf(RavenCue.Reveal);
        var release = RavenRewardDeliveryHooks.OfferingCenter - new Vector2(15, 70);
        foreach (float width in new[] { 120f, 136f })
        foreach (float depth in new[] { 0.92f, 1f, 1.08f })
        {
            float heldWidth = 56 * depth;
            var handoff = RavenRewardDeliveryHooks.Sample(release, RavenLayout.Altar, 0, 0, false, heldWidth / width);
            Program.Check(handoff.Center == release && handoff.Opacity == 1 && Mathf.IsEqualApprox(width * handoff.Scale.X, heldWidth),
                "The first visible reward takes over the exact held sprite width in native and fallback holders");
        }
        var homes = RavenLayout.Slots.Prepend(RavenRewardEntryHooks.Home(1, 0, false, false)).ToArray();
        foreach (int hz in new[] { 30, 60, 144 })
        for (int i = 0; i < homes.Length; i++)
        {
            int order = Math.Max(0, i - 1);
            Vector2 home = homes[i];
            var first = RavenRewardDeliveryHooks.Sample(release, home, 0, order, false);
            var last = RavenRewardDeliveryHooks.Sample(release, home, (float)((reveal - drop) / timings.DropFall), order, false);
            Program.Check(first.Center == release && first.Opacity == (order == 0 ? 1 : 0),
                "Only the held item is initially visible at the carry point");
            Program.Check(last.Center.IsEqualApprox(home) && last.Scale.IsEqualApprox(Vector2.One) && last.Opacity == 1,
                "Every entry has settled in its own slot by reveal");
            float previousY = first.Center.Y;
            for (double elapsed = 0; elapsed < timings.DropFall; elapsed += 1.0 / hz)
            {
                float progress = (float)(elapsed / timings.DropFall);
                var pose = RavenRewardDeliveryHooks.Sample(release, home, progress, order, false);
                Program.Check(pose.Center.Y >= previousY && pose.Center.Y <= home.Y && pose.Scale.Y > 0.4f,
                    "Release remains above the stone without a bouncing or inverted pickup");
                var reduced = RavenRewardDeliveryHooks.Sample(release, home, progress, order, true);
                Program.Check(reduced.Center == home && reduced.Scale == Vector2.One && reduced.Opacity == progress,
                    "Reduced-motion rewards fade at their final positions");
                previousY = pose.Center.Y;
            }
        }
    }
}
