using MegaCrit.Sts2.Core.Saves.Runs;

namespace SurpriseRaven.Hooks.Raven;

internal enum RavenSharedPhase { Idle, Open, Dragging, Settling, Priority, Public, WinnerChoice, Faulted }
internal enum RavenSharedActionKind { BeginDrag, CancelDrag, Submit, Skip, Claim, Release, Want, Pass }
internal enum RavenSharedEffect { Remove, Obtain }

internal sealed record RavenSharedAction(RavenSharedActionKind Kind, long OpportunityId, int Round,
    int Index = -1, string RelicId = "", long Revision = -1);
internal sealed record RavenSharedOpportunity(string RoomKey, int Lights);
internal sealed record RavenSharedCommand(long Sequence, RavenSharedEffect Effect, ulong PlayerId,
    int InventoryIndex, SerializableRelic Relic);

internal sealed class RavenSharedState
{
    public long Revision { get; set; }
    public long PhaseRevision { get; set; }
    public long OpportunityId { get; set; }
    public long CommandSequence { get; set; }
    public int Round { get; set; }
    public int Lights { get; set; }
    public string RoomKey { get; set; } = "";
    public List<RavenSharedOpportunity> Queue { get; set; } = [];
    public RavenSharedPhase Phase { get; set; }
    public ulong? Owner { get; set; }
    public ulong? Winner { get; set; }
    public string StakeId { get; set; } = "";
    public int StakeIndex { get; set; } = -1;
    public RavenPendingRound? Offer { get; set; }
    public List<ulong> Skipped { get; set; } = [];
    public List<ulong> Eligible { get; set; } = [];
    public List<ulong> Want { get; set; } = [];
    public List<ulong> Passed { get; set; } = [];
    public Dictionary<ulong,List<int>> CandidateIndices { get; set; } = [];
    public Dictionary<ulong,HashSet<string>> BlockedStakes { get; set; } = [];
    public long? PriorityDeadlineUtcMs { get; set; }
    public RavenSharedCommand? Command { get; set; }
    public RavenOutcome? LastOutcome { get; set; }
    public string LastStakeTitle { get; set; } = "";
    public string LastFight { get; set; } = "";
}

// Only the authority uses this interface. Replicas execute numbered inventory commands.
internal interface IRavenSharedRuntime
{
    bool CanDrag(ulong actor, int index, string relicId);
    RavenPendingRound? Draw(RavenSharedState state, ulong actor, int index, string relicId);
    List<int> Choices(ulong actor, RavenPendingRound offer);
    (ulong Winner, string Description) Fight(RavenSharedState state, IReadOnlyList<ulong> contenders);
}
