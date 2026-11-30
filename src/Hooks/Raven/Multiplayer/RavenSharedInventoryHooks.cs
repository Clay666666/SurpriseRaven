using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.RelicPools;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;

namespace SurpriseRaven.Hooks.Raven;

internal sealed class RavenSharedInventoryHooks : IRavenSharedRuntime
{
    internal static RavenSharedInventoryHooks Instance { get; } = new();
    private static readonly AsyncLocal<int> Applying = new();
    private WeakReference<RelicModel>? _drag;
    internal static bool IsApplying => Applying.Value > 0;

    private static Player? FindPlayer(ulong id) =>
        RunManager.Instance.DebugOnlyGetState()?.Players.FirstOrDefault(player => player.NetId == id);

    public bool CanDrag(ulong actor, int index, string relicId)
    {
        var relic = FindPlayer(actor)?.Relics.ElementAtOrDefault(index);
        if (relic is null || relic.Id.ToString() != relicId || !RavenStakeEligibilityHooks.CanStake(relic)) return false;
        _drag = new(relic);
        return true;
    }

    public RavenPendingRound? Draw(RavenSharedState state, ulong actor, int index, string relicId)
    {
        var player = FindPlayer(actor);
        var relic = player?.Relics.ElementAtOrDefault(index);
        if (player is null || relic is null || _drag?.TryGetTarget(out var original) != true
            || !ReferenceEquals(original, relic) || relic.Id.ToString() != relicId || !RavenStakeEligibilityHooks.CanStake(relic))
            return null;
        _drag = null;
        var rng = RoundRng(player, state, "offer");
        var outcome = RavenRulesHooks.Roll(state.Lights, rng, relic.Rarity, out _);
        var offer = RavenServiceHooks.CreateOffer(player, relic, outcome, rng);
        offer.NextLights = outcome == RavenOutcome.Swallow ? state.Lights : RavenRulesHooks.NextLights(state.Lights, rng.NextInt(0, 100));
        return offer;
    }

    public List<int> Choices(ulong actor, RavenPendingRound offer)
    {
        var player = FindPlayer(actor);
        if (player is null || offer.Candidates.Count == 0) return [];
        var unlocked = (offer.Target == RelicRarity.Ancient
            ? RavenPoolHooks.UnlockedAncients(player).SelectMany(RavenPoolHooks.AncientRelics)
            : ModelDb.RelicPool<SharedRelicPool>().GetUnlockedRelics(player.UnlockState)
                .Concat(player.Character.RelicPool.GetUnlockedRelics(player.UnlockState))).Select(r => r.Id).ToHashSet();
        return Enumerable.Range(0, offer.Candidates.Count).Where(i => offer.Candidates[i].Id is { } id && unlocked.Contains(id)
            && RavenPoolHooks.CanClaim(player, RelicModel.FromSerializable(offer.Candidates[i]))).ToList();
    }

    public (ulong Winner, string Description) Fight(RavenSharedState state, IReadOnlyList<ulong> contenders)
    {
        var players = contenders.Select(id => FindPlayer(id) ?? throw new InvalidOperationException($"Missing player {id}.")).ToArray();
        var display = RelicModel.FromSerializable(state.Offer!.Candidates[0]);
        var result = RavenSharedFightHooks.Roll(players, display, 0, RoundRng(players[0], state, "fight"));
        var winner = result.player ?? throw new InvalidOperationException("Treasure fight ended without a winner.");
        return (winner.NetId, RavenSharedFightHooks.Describe(result));
    }

    private static Rng RoundRng(Player player, RavenSharedState state, string purpose) =>
        new(player.RunState.Rng.Seed, FormattableString.Invariant($"SurpriseRaven.shared.{state.OpportunityId}.{state.Round}.{purpose}"));

    internal static async Task ApplyAsync(RavenSharedCommand command, IRunState run)
    {
        var player = run.Players.Single(p => p.NetId == command.PlayerId);
        Applying.Value++;
        try
        {
            if (command.Effect == RavenSharedEffect.Remove)
            {
                var stake = player.Relics.ElementAtOrDefault(command.InventoryIndex);
                if (stake is null || stake.Id != command.Relic.Id || stake.HasBeenRemovedFromState)
                    throw new InvalidOperationException($"Stake diverged at command {command.Sequence}.");
                await RelicCmd.Remove(stake);
                return;
            }
            if (command.Effect != RavenSharedEffect.Obtain || player.Relics.Any(r => r.Id == command.Relic.Id))
                throw new InvalidOperationException($"Invalid shared reward command {command.Sequence}.");
            int position = Math.Clamp(command.InventoryIndex, -1, player.Relics.Count());
            await RelicCmd.Obtain(RelicModel.FromSerializable(command.Relic), player, position);
        }
        finally { Applying.Value--; }
    }
}
