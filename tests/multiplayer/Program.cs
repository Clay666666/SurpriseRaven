using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Random;
using SurpriseRaven.Hooks.Raven;
using static SurpriseRaven.Hooks.Raven.RavenSharedActionKind;

internal static class Program
{
    private static int _checks;
    internal static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        _checks++;
    }

    private static void Main()
    {
        // The game module initializer asks Sentry.Godot to attach to an existing native
        // bridge. This dotnet process has no engine, including when launched from an editor.
        Environment.SetEnvironmentVariable("SENTRY_GODOT_LIB_PATH", null);
        RunCases();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunCases()
    {
        for (int count = 2; count <= 4; count++) {
            ContestedDragAndLoot(count);
            BonusDraft(count);
            NativeFight(count);
        }
        Reconnect();
        Endings();
        ContributorKeepsReward();
        OnlyEligibleVoters();
        Singleplayer();
        CrystalSphereCases.Run();
        SharedEventCases.Run();
        NetworkCases.Run();
        CampLayoutCases.Run();
        PetVisualCases.Run();
        CampCharacterCases.Run();
        BirdVisualCases.Run();
        BirdContactCases.Run();
        BirdOfferingGazeCases.Run();
        PropVisualCases.Run();
        SharedPresentationCases.Run();
        SinglePresentationCases.Run();
        Console.WriteLine($"Passed {_checks} offline checks with {typeof(Player).Assembly.Location}");
        Console.WriteLine("RAVEN_OFFLINE_ASSEMBLIES=" + System.Text.Json.JsonSerializer.Serialize(new {
            mod = Loaded(typeof(RavenState).Assembly), game = Loaded(typeof(Player).Assembly), checks = _checks
        }));
    }

    private static object Loaded(System.Reflection.Assembly assembly)
    {
        using var file = File.OpenRead(assembly.Location);
        return new { path = file.Name, sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file)) };
    }

    private static void ContestedDragAndLoot(int count)
    {
        var f = new LampFixture(count);
        var sameFrame = f.Action(BeginDrag, 0, "RELIC.STAKE_2");
        Check(f.Drag(1) && !f.Send(2, sameFrame) && f.Draws == 0, "One drag grant, no draw at start");
        Check(!f.Act(2, CancelDrag) && f.Act(1, CancelDrag), "Only owner releases drag");
        Check(f.Drag(2) && !f.Submit(1) && f.Submit(2), "Second player takes released lock");
        f.Acknowledge();
        Check(f.Replicas.All(players => players[2].Count == 0), "All inventories removed second player's stake");
        Check(!f.Act(1, Claim, 0) && f.Act(2, Release) && !f.Act(2, Want), "Owner alone can claim or cede, cannot compete");
        foreach (var id in f.Players.Where(id => id != 2)) Check(f.Act(id, Want), "Teammate vote");
        Check(f.State.Winner == 1 && f.Fights == (count == 2 ? 0 : 1), "One winner and the correct number of fights");
        f.Acknowledge();
        Check(f.Replicas.All(players => players[1].Count == 2 && players.Values.Sum(list => list.Count) == count),
            "Every replica gives precisely one reward to the winner");
        Check(f.State.Round == 1 && f.State.Lights == 3 && f.Drag(1), "Next round shared and lights advance once");
        Check(!f.Send(2, sameFrame), "Stale prior round rejected");
    }

    private static void BonusDraft(int count)
    {
        var f = new LampFixture(count) { Outcome = RavenOutcome.Bonus };
        var originals = f.Replicas.Select(players => players[1].Single()).ToArray();
        Check(f.Drag(1) && f.Submit(1) && f.State.Command is null, "Bonus retains original without command");
        var restored = RavenSharedWireHooks.Decode<RavenSharedState>(RavenSharedWireHooks.Encode(f.State));
        Check(restored.Owner == 1 && restored.Offer?.Candidates.Count == 3
            && restored.Offer.Candidates[1].Id?.Entry == "B", "Wire round trip keeps owner and original candidate order");
        Check(f.Act(1, Release) && f.Act(2, Want), "Teammate enters bonus draft");
        foreach (ulong id in f.Players.Skip(2)) Check(f.Act(id, Pass), "Other players pass");
        Check(f.State.Winner == 2 && f.State.Phase == RavenSharedPhase.WinnerChoice, "Winner alone gets draft");
        Check(!f.Act(1, Claim, 1) && !f.Act(2, Claim, 0) && f.Act(2, Claim, 1), "Recipient eligibility enforced");
        Check(!f.Act(2, Claim, 2), "Second choice rejected");
        f.Acknowledge();
        for (int i = 0; i < count; i++) {
            Check(ReferenceEquals(f.Replicas[i][1].Single(), originals[i]), "Original retains identity");
            Check(f.Replicas[i][2].Last().Id?.Entry == "B" && f.Replicas[i][2].Count == 2, "One bonus delivered");
        }
    }

    private static void Reconnect()
    {
        var f = new LampFixture(3);
        Check(f.Drag(1), "Acquire lock");
        f.Tick(500, 2, 3);
        Check(f.State.Phase == RavenSharedPhase.Open && f.Replicas[0][1].Count == 1, "Pre-drop disconnect releases");
        Check(f.Drag(1) && f.Submit(1), "Reconnected contributor can drop");
        f.Acknowledge();
        f.Tick(1_000, 2, 3);
        f.Tick(10_000, 2, 3);
        Check(f.State.PriorityDeadlineUtcMs == 31_000, "Disconnect deadline is not extended by polling");
        f.Tick(30_999, 1, 2, 3);
        Check(f.State.PriorityDeadlineUtcMs is null && f.State.Phase == RavenSharedPhase.Priority, "Timely return preserves exclusive claim");
        f.Tick(40_000, 2, 3);
        f.Tick(70_000, 2, 3);
        f.Tick(70_001, 1, 2, 3);
        Check(f.State.Phase == RavenSharedPhase.Public && !f.Act(1, Claim, 0) && !f.Act(1, Want), "Expiry is irrevocable");
        Check(f.Act(2, Pass) && f.Act(3, Pass) && f.State.Round == 1, "All pass discards new reward");
    }

    private static void Endings()
    {
        var f = new LampFixture(2) { Outcome = RavenOutcome.Keep };
        Check(f.Act(2, Skip) && f.Drag(1) && f.Submit(1) && f.Act(1, Claim, 0), "Keep without inventory commands");
        Check(!f.Drag(2) && f.Act(1, Skip) && f.State.Phase == RavenSharedPhase.Idle, "Skip lasts the entire scene");
        Check(RavenSharedRulesHooks.OpenNext(f.State, "room") && f.State.Lights == 4 && f.State.OpportunityId == 2,
            "Second pickup opens its own scene");
        f.Outcome = RavenOutcome.Swallow;
        Check(f.Drag(2) && f.Submit(2), "New scene resets skips");
        f.Acknowledge();
        Check(f.State.Phase == RavenSharedPhase.Idle && f.State.Queue.Count == 0, "Swallow ends scene");
    }

    private static void ContributorKeepsReward()
    {
        var f = new LampFixture(3);
        Check(f.Drag(2) && f.Submit(2), "Contributor commits their stake");
        f.Acknowledge();
        var claim = f.Action(Claim, 0);
        Check(!f.Send(1, claim) && f.Send(2, claim), "The contributor alone can claim during priority");
        Check(f.State.Command is { Effect: RavenSharedEffect.Obtain, PlayerId: 2, Sequence: 2 }
            && !f.Send(2, claim) && !f.Act(2, Release), "A duplicate click cannot issue another grant");
        f.Acknowledge();
        Check(f.State.Phase == RavenSharedPhase.Open && !f.Send(2, claim) && f.Fights == 0, "Priority pickup completes without a fight");
        Check(f.Replicas.All(players => players[2].Select(r => r.Id?.Entry).SequenceEqual(["NEW"])
            && players[1].Single().Id?.Entry == "STAKE_1" && players[3].Single().Id?.Entry == "STAKE_3"),
            "Each replica delivers the replacement once to the contributor and preserves teammates' inventories");
    }

    private static void OnlyEligibleVoters()
    {
        var f = new LampFixture(4);
        f.Ineligible.UnionWith([2, 4]);
        Check(f.Drag(1) && f.Submit(1), "Eligible owner can offer");
        f.Acknowledge();
        Check(f.Act(1, Release) && f.State.Eligible.SequenceEqual([3UL])
            && !f.Act(2, Want) && !f.Act(4, Pass), "Ineligible spectators cannot register or vote");
        Check(f.Act(3, Want) && f.State.Command is { Effect: RavenSharedEffect.Obtain, PlayerId: 3 }
            && f.Fights == 0, "Sole eligible request resolves without waiting for spectators");
        f.Acknowledge();

        var none = new LampFixture(2);
        none.Ineligible.Add(2);
        Check(none.Drag(1) && none.Submit(1), "Offer produced even when teammate is ineligible");
        none.Acknowledge();
        Check(none.Act(1, Release) && none.State.Phase == RavenSharedPhase.Open && none.State.Round == 1
            && none.State.Command is null && none.State.CommandSequence == 1, "No eligible recipient discards the reward without a vote");
    }

    private static void NativeFight(int count)
    {
        var players = Enumerable.Range(0, count)
            .Select(_ => (Player)RuntimeHelpers.GetUninitializedObject(typeof(Player))).ToList();
        var relic = (Strawberry)RuntimeHelpers.GetUninitializedObject(typeof(Strawberry));
        var result = RavenSharedFightHooks.Roll(players, relic, 0, new Rng(42u));
        Check(players.Contains(result.player!) && result.fight!.rounds.Count > 0
            && result.fight.rounds.All(round => round.moves.Count == count), "Native chest resolves the actual game overload");
    }

    private static void Singleplayer()
    {
        Check(RavenRulesHooks.GrantsOpportunity(RelicRarity.Uncommon) && !RavenRulesHooks.GrantsOpportunity(RelicRarity.Common),
            "Single-player rarity gates");
        var state = new RavenState();
        RavenSessionHooks.Enqueue(state, 3, "room");
        state.BonusCandidates.Add(LampFixture.Relic("LEGACY"));
        Check(RavenSessionHooks.MigrateLegacy(state) && state.Pending!.RoundAlreadyApplied
            && state.Pending.Candidates.Single().Id?.Entry == "LEGACY", "Old single-player bonus save migration");
        var relic = (RelicModel)RuntimeHelpers.GetUninitializedObject(typeof(Strawberry));
        int observed = 0, completed = 0;
        var scope = new RavenAcquisitionHooks.AcquisitionScope(() => completed++);
        var result = RavenAcquisitionHooks.ObserveObtain(Task.FromResult(relic), _ => observed++, scope).GetAwaiter().GetResult();
        scope.Complete();
        Check(ReferenceEquals(result, relic) && observed == 1 && completed == 1, "Single-player pickup exactly once");
    }
}
