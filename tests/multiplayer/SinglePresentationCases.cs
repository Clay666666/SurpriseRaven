using System.Text.Json;
using SurpriseRaven.Hooks.Raven;

internal static class SinglePresentationCases
{
    internal static void Run()
    {
        ResumePendingBonus();
        SwapLead();
        foreach (int fps in new[] { 30, 60, 144 })
        foreach (bool swallow in new[] { false, true })
        foreach (bool gainsLight in new[] { false, true })
        foreach (bool swap in new[] { false, true })
            CheckTimeline(fps, swallow, gainsLight, swap);
    }

    private static void ResumePendingBonus()
    {
        var state = new RavenState();
        RavenSessionHooks.Enqueue(state, 3, "room");
        var pending = new RavenPendingRound {
            SettlementVersion = RavenTransactionHooks.CurrentVersion, Outcome = RavenOutcome.Bonus,
            StakeSnapshot = LampFixture.Relic("STAKE"), NextLights = 4,
            Candidates = [LampFixture.Relic("A"), LampFixture.Relic("B"), LampFixture.Relic("C")]
        };
        static Task MustKeepOriginal() => throw new InvalidOperationException("Bonus original was removed again");
        Program.Check(RavenTransactionHooks.CommitAsync(state, pending, MustKeepOriginal, () => { }).GetAwaiter().GetResult(),
            "Single-player original and bonus candidates commit as a pending result");

        // Round-trip only the Mod state, independently of the engine's full save attachment.
        var restored = JsonSerializer.Deserialize<RavenState>(JsonSerializer.Serialize(state))!;
        var offer = restored.Pending!;
        Program.Check(RavenTransactionHooks.IsReady(offer) && offer.OriginalState == RavenOriginalState.Pending
            && offer.Candidates.Select(r => r.Id?.Entry).SequenceEqual(["A","B","C"])
            && restored.Round == 0 && restored.Lights == 3 && offer.NextLights == 4,
            "Restored pending bonus keeps its original, ordered candidates and earned light");
        Program.Check(RavenTransactionHooks.CollectOriginal(restored, offer, true, () => { }) == RavenClaimResult.Claimed,
            "Original group can be collected on the restored pending round");
        restored = JsonSerializer.Deserialize<RavenState>(JsonSerializer.Serialize(restored))!;
        offer = restored.Pending!;
        Program.Check(offer.OriginalState == RavenOriginalState.Returned && offer.Candidates.Count == 3
            && RavenTransactionHooks.CollectOriginal(restored, offer, true, () => { }) == RavenClaimResult.Rejected,
            "Reload between the two bonus groups cannot grant the original twice");
        var obtained = new List<int>();
        Task Obtain(int index) { obtained.Add(index); return Task.CompletedTask; }
        var result = RavenTransactionHooks.CollectAsync(restored, offer, 1, _ => true, Obtain, () => { }).GetAwaiter().GetResult();
        var repeat = RavenTransactionHooks.CollectAsync(restored, offer, 1, _ => true, Obtain, () => { }).GetAwaiter().GetResult();
        Program.Check(result == RavenClaimResult.Claimed && repeat == RavenClaimResult.Rejected
            && obtained.SequenceEqual([1]) && restored.Pending is null && restored.Round == 1 && restored.Lights == 4,
            "Remaining candidate is delivered once and advances the restored lights and round once");
    }

    private static void SwapLead()
    {
        var events = new List<string>();
        Action? finished = null;
        RavenAudioHooks.PlaySwapReward((name, callback) => { events.Add(name); finished = callback; return true; });
        Program.Check(events.SequenceEqual(["reward.swap"]) && finished is not null, "Available swap lead defers its result clip");
        finished!();
        Program.Check(events.SequenceEqual(["reward.swap", "result.swap"]), "Completing the lead requests its result clip");
        events.Clear();
        RavenAudioHooks.PlaySwapReward((name, _) => { events.Add(name); return name != "reward.swap"; });
        Program.Check(events.SequenceEqual(["reward.swap", "result.swap"]), "Unavailable swap lead directly requests its fallback clip once");
    }
    private static void CheckTimeline(int fps, bool swallow, bool gainsLight, bool swap)
    {
        var timing = new RavenTimings { SwapSoundLead = 0.2 };
        var timeline = new RavenTimeline(timing, swallow, gainsLight, swap);
        var fired = new List<RavenCue>();
        while (!timeline.Finished) fired.AddRange(timeline.Advance(1.0 / fps));
        Program.Check(fired.Count(c => c == RavenCue.Ignite) == (!swallow && gainsLight ? 1 : 0)
            && fired.Count(c => c == RavenCue.SwapSound) == (!swallow && swap ? 1 : 0)
            && fired.Count(c => c == RavenCue.Extinguish) == (swallow ? 1 : 0)
            && fired.Count(c => c == RavenCue.SwallowVoice) == (swallow ? 1 : 0),
            "Only earned light, displayed swap and swallow schedule their respective presentation cues once");
        Program.Check(timeline.Advance(0).Count == 0 && timeline.Advance(1).Count == 0
            && (swallow ? !fired.Contains(RavenCue.Drop) && !fired.Contains(RavenCue.Reveal)
                : fired.IndexOf(RavenCue.Drop) < fired.IndexOf(RavenCue.Reveal)),
            "Repeated ticks after finish cannot replay sound cues or a swallowed delivery");
        if (!swallow && swap)
            Program.Check(Math.Abs(timeline.TimeOf(RavenCue.Drop) - timeline.TimeOf(RavenCue.SwapSound) - 0.2) < 1e-6,
                "Swap sound leads the displayed release by its configured interval");
    }
}
