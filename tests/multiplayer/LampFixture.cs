using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Saves.Runs;
using SurpriseRaven.Hooks.Raven;

internal sealed class LampFixture : IRavenSharedRuntime
{
    internal readonly ulong[] Players;
    internal readonly RavenSharedState State = new();
    internal RavenOutcome Outcome = RavenOutcome.Swap;
    internal HashSet<ulong> Ineligible { get; } = [];
    internal int Draws, Fights;
    internal long Clock;
    internal readonly List<Dictionary<ulong, List<SerializableRelic>>> Replicas = [];
    private readonly long[] _applied;

    internal LampFixture(int count)
    {
        Players = Enumerable.Range(1, count).Select(n => (ulong)n).ToArray();
        _applied = new long[count];
        foreach (var _ in Players)
            Replicas.Add(Players.ToDictionary(id => id, id => new List<SerializableRelic> { Relic($"STAKE_{id}") }));
        RavenSharedRulesHooks.Enqueue(State, "room", 2);
        RavenSharedRulesHooks.Enqueue(State, "room", 4);
        RavenSharedRulesHooks.OpenNext(State, "room");
    }

    internal static SerializableRelic Relic(string entry) => new() { Id = new ModelId("RELIC", entry), FloorAddedToDeck = 1 };
    public bool CanDrag(ulong actor, int index, string relicId) =>
        index >= 0 && Replicas[0][actor].ElementAtOrDefault(index)?.Id?.ToString() == relicId;

    public RavenPendingRound? Draw(RavenSharedState state, ulong actor, int index, string relicId)
    {
        if (!CanDrag(actor, index, relicId)) return null;
        Draws++;
        return new() {
            StakeSnapshot = Replicas[0][actor][index], StakeId = relicId, StakeIndex = index,
            StakeTitle = relicId, Outcome = Outcome, NextLights = Math.Min(6, state.Lights + 1),
            Candidates = Outcome switch {
                RavenOutcome.Bonus => [Relic("A"), Relic("B"), Relic("C")],
                RavenOutcome.Swallow or RavenOutcome.Keep => [],
                _ => [Relic("NEW")]
            }
        };
    }

    public List<int> Choices(ulong actor, RavenPendingRound offer) => Ineligible.Contains(actor) ? [] :
        Enumerable.Range(0, offer.Candidates.Count)
            .Where(index => !(actor == 2 && offer.Outcome == RavenOutcome.Bonus && index == 0)).ToList();

    public (ulong Winner, string Description) Fight(RavenSharedState state, IReadOnlyList<ulong> contenders)
    {
        Fights++;
        return (contenders.Min(), "fixture fight");
    }

    internal RavenSharedAction Action(RavenSharedActionKind kind, int index = -1, string relic = "") =>
        new(kind, State.OpportunityId, State.Round, index, relic, State.Revision);
    internal bool Send(ulong player, RavenSharedAction action) =>
        RavenSharedRulesHooks.Act(State, player, action, Players, Clock, this);
    internal bool Act(ulong player, RavenSharedActionKind kind, int index = -1) => Send(player, Action(kind, index));
    internal bool Drag(ulong player) => Send(player, Action(RavenSharedActionKind.BeginDrag, 0, $"RELIC.STAKE_{player}"));
    internal bool Submit(ulong player) => Send(player, Action(RavenSharedActionKind.Submit, 0, $"RELIC.STAKE_{player}"));
    internal void Tick(long ms, params ulong[] online)
    {
        Clock = ms;
        RavenSharedRulesHooks.Tick(State, online, ms, this);
    }

    internal void Acknowledge()
    {
        var command = State.Command ?? throw new Exception("Missing inventory command");
        for (int replica = 0; replica < Replicas.Count; replica++)
        {
            Apply(replica, command);
            Apply(replica, command);
        }
        Program.Check(RavenSharedRulesHooks.CompleteCommand(State, command.Sequence, true), "Current ACK advances");
        Program.Check(!RavenSharedRulesHooks.CompleteCommand(State, command.Sequence, true), "Duplicate ACK ignored");
    }

    private void Apply(int replica, RavenSharedCommand command)
    {
        if (command.Sequence <= _applied[replica]) return;
        Program.Check(command.Sequence == _applied[replica] + 1, "Ordered inventory commands");
        var inventory = Replicas[replica][command.PlayerId];
        if (command.Effect == RavenSharedEffect.Remove) {
            Program.Check(inventory[command.InventoryIndex].Id == command.Relic.Id, "Removes matching original");
            inventory.RemoveAt(command.InventoryIndex);
        }
        else inventory.Add(command.Relic);
        _applied[replica] = command.Sequence;
    }
}
