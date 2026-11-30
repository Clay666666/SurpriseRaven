namespace SurpriseRaven.Hooks.Raven;

internal static partial class RavenSharedRulesHooks
{
    private static bool Commit(RavenSharedState state, ulong actor, IReadOnlyCollection<ulong> online,
        IRavenSharedRuntime runtime)
    {
        RavenPendingRound? offer;
        Dictionary<ulong, List<int>> choices;
        try
        {
            offer = runtime.Draw(state, actor, state.StakeIndex, state.StakeId);
            if (offer is null)
            {
                Unlock(state);
                return true;
            }
            // Another mod's relic predicates may throw. Finish all eligibility checks before
            // publishing any part of the round or issuing an inventory command.
            choices = online.Distinct().ToDictionary(id => id, id => runtime.Choices(id, offer));
        }
        catch (Exception error)
        {
            Logger.Log($"[Raven MP] Released uncommitted stake {state.StakeId}: {error}");
            Unlock(state);
            return true;
        }
        state.Offer = offer;
        state.LastStakeTitle = offer.StakeTitle;
        state.LastOutcome = offer.Outcome;
        state.LastFight = "";
        if (offer.Shortage is not null)
        {
            if (!state.BlockedStakes.TryGetValue(actor, out var ids)) state.BlockedStakes[actor] = ids = [];
            ids.Add(state.StakeId);
        }
        state.CandidateIndices = choices;
        if (RavenTransactionHooks.ConsumesStake(offer.Outcome))
        {
            state.Command = new(++state.CommandSequence, RavenSharedEffect.Remove, actor,
                state.StakeIndex, offer.StakeSnapshot!);
            SetPhase(state, RavenSharedPhase.Settling);
        }
        else
        {
            if (offer.Outcome == RavenOutcome.Bonus) offer.OriginalState = RavenOriginalState.Returned;
            SetPhase(state, RavenSharedPhase.Priority);
        }
        return true;
    }

    private static bool Claim(RavenSharedState state, ulong actor, int index, IRavenSharedRuntime runtime)
    {
        var offer = state.Offer!;
        if (offer.Outcome == RavenOutcome.Keep)
        {
            if (index != 0) return false;
            NextRound(state);
            return true;
        }
        if (index < 0 || index >= offer.Candidates.Count) return false;
        var choices = runtime.Choices(actor, offer);
        if (!choices.Contains(index))
        {
            if (state.CandidateIndices.TryGetValue(actor, out var old) && choices.SequenceEqual(old)) return false;
            state.CandidateIndices[actor] = choices;
            if (choices.Count == 0 && state.Phase == RavenSharedPhase.WinnerChoice) NextRound(state);
            else state.Revision++;
            return true;
        }
        int position = actor == state.Owner && RavenServiceHooks.IsReplacement(offer.Outcome) ? state.StakeIndex : -1;
        state.Winner = actor;
        state.Command = new(++state.CommandSequence, RavenSharedEffect.Obtain, actor, position, offer.Candidates[index]);
        SetPhase(state, RavenSharedPhase.Settling);
        return true;
    }

    // The transport calls this after all replicas have applied this exact sequence.
    internal static bool CompleteCommand(RavenSharedState state, long sequence, bool success)
    {
        if (state.Phase != RavenSharedPhase.Settling || state.Command is not { } command
            || command.Sequence != sequence) return false;
        if (!success)
        {
            SetPhase(state, RavenSharedPhase.Faulted);
            return true;
        }
        state.Command = null;
        if (command.Effect == RavenSharedEffect.Obtain) NextRound(state);
        else
        {
            state.Offer!.StakeConsumed = true;
            if (state.Offer.Outcome == RavenOutcome.Swallow) EndScene(state);
            else SetPhase(state, RavenSharedPhase.Priority);
        }
        return true;
    }
}
