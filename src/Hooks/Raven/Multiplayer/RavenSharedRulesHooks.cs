namespace SurpriseRaven.Hooks.Raven;

internal static partial class RavenSharedRulesHooks
{
    internal static bool Enqueue(RavenSharedState state, string roomKey, int initialLights)
    {
        if (initialLights is < 0 or > 5 || string.IsNullOrEmpty(roomKey)) return false;
        state.Queue.Add(new(roomKey, initialLights));
        state.Revision++;
        return true;
    }

    internal static bool OpenNext(RavenSharedState state, string roomKey)
    {
        if (state.Phase != RavenSharedPhase.Idle || state.Queue.Count == 0) return false;
        int removed = state.Queue.RemoveAll(next => next.RoomKey != roomKey);
        if (removed > 0) state.Revision++;
        if (state.Queue.Count == 0) return removed > 0;
        var next = state.Queue[0];
        state.Queue.RemoveAt(0);
        state.OpportunityId++;
        state.RoomKey = roomKey;
        state.Lights = next.Lights;
        state.Round = 0;
        state.Skipped.Clear();
        state.LastOutcome = null;
        state.LastStakeTitle = state.LastFight = "";
        SetPhase(state, RavenSharedPhase.Open);
        return true;
    }

    internal static bool ReconcileRoom(RavenSharedState state, string currentRoom)
    {
        if (state.Phase is RavenSharedPhase.Idle or RavenSharedPhase.Faulted || state.RoomKey == currentRoom)
            return false;
        if (state.Command is not null)
        {
            // An inventory effect may already be present at this checkpoint. Keep its evidence.
            SetPhase(state, RavenSharedPhase.Faulted);
            return true;
        }
        EndScene(state);
        state.Queue.RemoveAll(next => next.RoomKey != currentRoom);
        return true;
    }

    internal static bool Act(RavenSharedState state, ulong actor, RavenSharedAction action,
        IReadOnlyCollection<ulong> online, long nowMs, IRavenSharedRuntime runtime)
    {
        if (action.OpportunityId != state.OpportunityId || action.Round != state.Round || !online.Contains(actor)
            || action.Revision >= 0 && (action.Revision < state.PhaseRevision || action.Revision > state.Revision)) return false;
        if (state.Phase == RavenSharedPhase.Priority && state.PriorityDeadlineUtcMs <= nowMs)
        {
            OpenVoting(state, online, runtime);
            return true;
        }
        switch (state.Phase, action.Kind)
        {
            case (RavenSharedPhase.Open, RavenSharedActionKind.BeginDrag):
                if (state.Skipped.Contains(actor) || IsBlocked(state, actor, action.RelicId)
                    || !runtime.CanDrag(actor, action.Index, action.RelicId)) return false;
                state.Owner = actor;
                state.StakeIndex = action.Index;
                state.StakeId = action.RelicId;
                SetPhase(state, RavenSharedPhase.Dragging);
                return true;
            case (RavenSharedPhase.Open, RavenSharedActionKind.Skip):
                if (state.Skipped.Contains(actor)) return false;
                state.Skipped.Add(actor);
                state.Revision++;
                if (online.All(state.Skipped.Contains)) EndScene(state);
                return true;
            case (RavenSharedPhase.Dragging, RavenSharedActionKind.CancelDrag) when actor == state.Owner:
                Unlock(state);
                return true;
            case (RavenSharedPhase.Dragging, RavenSharedActionKind.Submit) when actor == state.Owner:
                if (action.Index != state.StakeIndex || action.RelicId != state.StakeId) return false;
                return Commit(state, actor, online, runtime);
            case (RavenSharedPhase.Priority, RavenSharedActionKind.Release) when actor == state.Owner:
                OpenVoting(state, online, runtime);
                return true;
            case (RavenSharedPhase.Priority, RavenSharedActionKind.Claim) when actor == state.Owner:
            case (RavenSharedPhase.WinnerChoice, RavenSharedActionKind.Claim) when actor == state.Winner:
                return Claim(state, actor, action.Index, runtime);
            case (RavenSharedPhase.Public, RavenSharedActionKind.Want):
            case (RavenSharedPhase.Public, RavenSharedActionKind.Pass):
                return Vote(state, actor, action.Kind, online, runtime);
            default: return false;
        }
    }

    internal static bool IsBlocked(RavenSharedState state, ulong actor, string relicId) =>
        state.BlockedStakes.TryGetValue(actor, out var ids) && ids.Contains(relicId);

    private static void SetPhase(RavenSharedState state, RavenSharedPhase phase)
    {
        state.Phase = phase;
        state.PhaseRevision = ++state.Revision;
    }

    private static void Unlock(RavenSharedState state)
    {
        state.Owner = null;
        state.StakeId = "";
        state.StakeIndex = -1;
        SetPhase(state, RavenSharedPhase.Open);
    }

    private static void ClearRound(RavenSharedState state)
    {
        state.Owner = state.Winner = null;
        state.Offer = null;
        state.StakeId = "";
        state.StakeIndex = -1;
        state.PriorityDeadlineUtcMs = null;
        state.Eligible.Clear();
        state.Want.Clear();
        state.Passed.Clear();
        state.CandidateIndices.Clear();
    }

    private static void NextRound(RavenSharedState state)
    {
        state.Lights = state.Offer!.NextLights;
        state.Round++;
        ClearRound(state);
        SetPhase(state, RavenSharedPhase.Open);
    }

    private static void EndScene(RavenSharedState state)
    {
        ClearRound(state);
        state.Skipped.Clear();
        SetPhase(state, RavenSharedPhase.Idle);
    }
}
