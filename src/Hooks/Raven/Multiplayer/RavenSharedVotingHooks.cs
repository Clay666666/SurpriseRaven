namespace SurpriseRaven.Hooks.Raven;

internal static partial class RavenSharedRulesHooks
{
    internal static bool Tick(RavenSharedState state, IReadOnlyCollection<ulong> online, long nowMs,
        IRavenSharedRuntime runtime)
    {
        bool connected = state.Owner is { } owner && online.Contains(owner);
        switch (state.Phase)
        {
            case RavenSharedPhase.Dragging when !connected:
                Unlock(state);
                return true;
            case RavenSharedPhase.Open when online.Count > 0 && online.All(state.Skipped.Contains):
                EndScene(state);
                return true;
            case RavenSharedPhase.Priority:
            case RavenSharedPhase.Settling when state.Command?.Effect == RavenSharedEffect.Remove:
                if (state.PriorityDeadlineUtcMs is { } deadline && nowMs >= deadline)
                {
                    if (state.Phase == RavenSharedPhase.Settling) return false;
                    OpenVoting(state, online, runtime);
                    return true;
                }
                if (!connected && state.PriorityDeadlineUtcMs is null) state.PriorityDeadlineUtcMs = nowMs + 30_000;
                else if (connected && state.PriorityDeadlineUtcMs is not null) state.PriorityDeadlineUtcMs = null;
                else return false;
                state.Revision++;
                return true;
            case RavenSharedPhase.Public when state.Eligible.Any(id => !online.Contains(id)):
            case RavenSharedPhase.WinnerChoice when state.Winner is { } winner && !online.Contains(winner):
                state.Eligible.RemoveAll(id => !online.Contains(id));
                state.Want.RemoveAll(id => !online.Contains(id));
                state.Passed.RemoveAll(id => !online.Contains(id));
                state.Winner = null;
                SetPhase(state, RavenSharedPhase.Public);
                ResolveVote(state, runtime);
                return true;
            default: return false;
        }
    }

    private static void OpenVoting(RavenSharedState state, IReadOnlyCollection<ulong> online,
        IRavenSharedRuntime runtime)
    {
        state.PriorityDeadlineUtcMs = null;
        var offer = state.Offer!;
        if (offer.Outcome == RavenOutcome.Keep)
        {
            NextRound(state);
            return;
        }
        state.CandidateIndices.Clear();
        foreach (ulong id in online.Where(id => id != state.Owner && !state.Skipped.Contains(id)).Distinct())
        {
            var choices = runtime.Choices(id, offer);
            if (choices.Count == 0) continue;
            state.Eligible.Add(id);
            state.CandidateIndices[id] = choices;
        }
        SetPhase(state, RavenSharedPhase.Public);
        ResolveVote(state, runtime);
    }

    private static bool Vote(RavenSharedState state, ulong actor, RavenSharedActionKind kind,
        IReadOnlyCollection<ulong> online, IRavenSharedRuntime runtime)
    {
        if (!state.Eligible.Contains(actor) || state.Want.Contains(actor) || state.Passed.Contains(actor)) return false;
        state.Eligible.RemoveAll(id => !online.Contains(id));
        if (kind == RavenSharedActionKind.Want && runtime.Choices(actor, state.Offer!).Count > 0) state.Want.Add(actor);
        else state.Passed.Add(actor);
        state.Revision++;
        ResolveVote(state, runtime);
        return true;
    }

    private static void ResolveVote(RavenSharedState state, IRavenSharedRuntime runtime)
    {
        if (state.Eligible.Any(id => !state.Want.Contains(id) && !state.Passed.Contains(id))) return;
        var contenders = state.Eligible.Where(state.Want.Contains).Order().ToList();
        foreach (ulong id in contenders) state.CandidateIndices[id] = runtime.Choices(id, state.Offer!);
        contenders.RemoveAll(id => state.CandidateIndices[id].Count == 0);
        if (contenders.Count == 0)
        {
            NextRound(state);
            return;
        }
        ulong winner = contenders[0];
        if (contenders.Count > 1)
            (winner, state.LastFight) = runtime.Fight(state, contenders);
        state.Winner = winner;
        SetPhase(state, RavenSharedPhase.WinnerChoice);
        if (state.Offer!.Outcome != RavenOutcome.Bonus) Claim(state, winner, state.CandidateIndices[winner][0], runtime);
    }
}
