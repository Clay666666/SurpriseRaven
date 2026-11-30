using Godot;
using SurpriseRaven.Hooks.Raven;

internal static class SharedPresentationCases
{
    internal static void Run()
    {
        Delivery();
        WatchedAndRestored();
        Swallowed();
    }

    private static void Delivery()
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

    private static void WatchedAndRestored()
    {
        var f = new LampFixture(3) { Outcome = RavenOutcome.Bonus };
        var viewer = new RavenSharedPresentationHooks();
        Program.Check(viewer.Observe(f.State) == new RavenSharedViewChange(true, true, RavenSharedOfferView.None),
            "A new shared scene starts with the bird entering");
        Program.Check(f.Drag(1) && viewer.Observe(f.State).Offer == RavenSharedOfferView.None && f.Submit(1),
            "A drag grant does not release the offering");
        Program.Check(viewer.Observe(f.State).Offer == RavenSharedOfferView.Fly && f.State.CandidateIndices[2].SequenceEqual([1, 2]),
            "Watching peers start one flight from the accepted result and retain individual eligibility");
        Program.Check(viewer.Observe(f.State).Offer == RavenSharedOfferView.None, "A duplicate offer preserves the flight");
        var restored = new RavenSharedPresentationHooks();
        Program.Check(restored.Observe(f.State) == new RavenSharedViewChange(true, false, RavenSharedOfferView.Restore),
            "Rejoining a settled bonus restores the owner and three slots without an intro or a drop");
        Program.Check(f.Act(1, RavenSharedActionKind.Release) && viewer.Observe(f.State).Offer == RavenSharedOfferView.None
            && restored.Observe(f.State).Offer == RavenSharedOfferView.None,
            "Changing to public voting does not replay the delivery");
    }

    private static void Swallowed()
    {
        var f = new LampFixture(2) { Outcome = RavenOutcome.Swallow };
        var watching = new RavenSharedPresentationHooks();
        var coalesced = new RavenSharedPresentationHooks();
        watching.Observe(f.State);
        coalesced.Observe(f.State);
        Program.Check(f.Drag(2) && f.Submit(2) && watching.Observe(f.State).Offer == RavenSharedOfferView.Fly,
            "Seeing the pending removal starts one swallow flight");
        f.Acknowledge();
        Program.Check(f.State.Offer is null && watching.Observe(f.State).Offer == RavenSharedOfferView.None
            && coalesced.Observe(f.State).Offer == RavenSharedOfferView.Fly
            && coalesced.Observe(f.State).Offer == RavenSharedOfferView.None,
            "Coalesced acknowledgements present one swallow with no invented return or repeat");
        Program.Check(new RavenSharedPresentationHooks().Observe(f.State).Offer == RavenSharedOfferView.Restore,
            "Joining after a swallow does not replay the terminal animation");
    }
}
