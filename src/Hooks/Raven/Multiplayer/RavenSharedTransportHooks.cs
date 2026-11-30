using MegaCrit.Sts2.Core.Multiplayer;

namespace SurpriseRaven.Hooks.Raven;

internal sealed partial class RavenSharedSession
{
    internal sealed class Peer(string token, long applied)
    {
        internal string Token { get; } = token;
        internal long Applied = applied, ReadyRevision = -1;
        private long _lastRequest;
        private bool _lastAnswer;
        internal string ReadyRoom = "";
        internal long PendingPickup, ConfirmedPickup;

        internal bool? Answer(long serial, Func<bool> apply)
        {
            if (serial <= 0 || serial < _lastRequest) return null;
            if (serial == _lastRequest) return _lastAnswer;
            _lastRequest = serial;
            _lastAnswer = false;
            return _lastAnswer = apply();
        }
    }

    private readonly Dictionary<ulong, Peer> _peers = [];
    private readonly HashSet<string> _retiredTokens = [];
    private readonly Dictionary<long, string> _requests = [];
    private long _requestSerial, _nextHello;

    private void TryHello()
    {
        if (Environment.TickCount64 < _nextHello) return;
        _nextHello = Environment.TickCount64 + 1000;
        Send(RavenSharedPacket.Hello, Save.Applied);
    }

    private void Send(RavenSharedPacket kind, long serial = 0, bool flag = false, string body = "")
        => Net.SendMessage(new RavenSharedMessageHooks
        { Kind = kind, Token = _token, Epoch = _epoch, Serial = serial, Flag = flag, Body = body });

    private void SendTo(ulong id, RavenSharedPacket kind, long serial, string body = "", bool flag = false)
        => Net.SendMessage(new RavenSharedMessageHooks
        { Kind = kind, Token = _peers[id].Token, Epoch = _epoch, Serial = serial, Flag = flag, Body = body }, id);

    private void Receive(RavenSharedMessageHooks message, ulong sender) => Dispatch(() =>
    {
        if (IsHost) ReceiveAsHost(message, sender);
        else if (Net is NetClientGameService client && client.HostNetId == sender && message.Token == _token)
        {
            if (message.Kind == RavenSharedPacket.Snapshot && (!Synchronized || _epoch == message.Epoch))
                ReceiveSnapshot(message);
            if (message.Kind == RavenSharedPacket.Answer && _epoch == message.Epoch
                && _requests.Remove(message.Serial, out var name)) RavenSharedNetworkHooks.Reply(name, message.Flag);
        }
    });

    private void ReceiveAsHost(RavenSharedMessageHooks message, ulong sender)
    {
        if (sender == Local.NetId || !Online.Contains(sender)) return;
        if (message.Kind == RavenSharedPacket.Hello)
        {
            if (message.Token.Length != 32 || _retiredTokens.Contains(message.Token)
                || message.Serial < 0 || message.Serial > Save.State.CommandSequence) return;
            if (!_peers.TryGetValue(sender, out var existing) || existing.Token != message.Token)
            {
                if (existing is not null) _retiredTokens.Add(existing.Token);
                _peers[sender] = new Peer(message.Token, message.Serial);
            }
            SnapshotTo(sender);
            return;
        }
        if (message.Epoch != _epoch || !_peers.TryGetValue(sender, out var peer) || message.Token != peer.Token) return;
        switch (message.Kind)
        {
            case RavenSharedPacket.Ready:
                peer.ReadyRevision = message.Flag ? message.Serial : -1;
                peer.ReadyRoom = message.Body;
                break;
            case RavenSharedPacket.Action:
                bool? answer = peer.Answer(message.Serial, () =>
                {
                    var action = RavenSharedWireHooks.Decode<RavenSharedAction>(message.Body);
                    return action.Revision >= 0 && Act(sender, action);
                });
                if (answer.HasValue) SendTo(sender, RavenSharedPacket.Answer, message.Serial, flag: answer.Value);
                break;
            case RavenSharedPacket.Applied:
                ReceiveApplied(peer, message.Serial, message.Flag);
                break;
            case RavenSharedPacket.PickupFence:
                peer.PendingPickup = Math.Max(peer.PendingPickup, message.Serial);
                break;
        }
    }

    internal void Request(string name, RavenSharedAction action) => Dispatch(() =>
    {
        if (IsHost) RavenSharedNetworkHooks.Reply(name, Act(Local.NetId, action));
        else
        {
            long id = ++_requestSerial;
            _requests.Add(id, name);
            Send(RavenSharedPacket.Action, id, body: RavenSharedWireHooks.Encode(action));
        }
    });

    private bool Act(ulong player, RavenSharedAction action)
    {
        bool changed = RavenSharedRulesHooks.Act(Save.State, player, action, Online, Now, RavenSharedInventoryHooks.Instance);
        if (changed)
        {
            Logger.Log($"[Raven MP] Player {player}: {action.Kind}, opportunity={action.OpportunityId}, round={action.Round}, index={action.Index}.");
            Publish();
        }
        return changed;
    }

    private (long Opportunity, int Round, RavenSharedPhase Phase, ulong? Owner, ulong? Winner)? _loggedPhase;
    private void Publish()
    {
        var state = Save.State;
        var phase = (state.OpportunityId, state.Round, state.Phase, state.Owner, state.Winner);
        if (_loggedPhase != phase)
        {
            _loggedPhase = phase;
            Logger.Log($"[Raven MP] {state.OpportunityId}/{state.Round} {state.Phase}, lights={state.Lights}, owner={state.Owner}, winner={state.Winner}, fight={state.LastFight}.");
        }
        if (Save.State.Command is { } command && (Save.History.Count == 0 || Save.History[^1].Sequence < command.Sequence))
        {
            Save.History.Add(command);
            Logger.Log($"[Raven MP] Inventory command {command.Sequence}: {command.Effect} {command.Relic.Id} for {command.PlayerId}.");
        }
        Persist();
        foreach (var id in _peers.Keys.ToArray()) SnapshotTo(id);
        RavenSharedNetworkHooks.Notify();
    }

    private void SnapshotTo(ulong id)
    {
        var missed = Save.History.Where(command => command.Sequence > _peers[id].Applied).ToList();
        var proofs = Save.CompletedFingerprints.Where(p => p.Key > _peers[id].Applied).ToDictionary();
        var snapshot = new RavenSharedSnapshot(Save.State, Save.Pickups, missed, proofs, _peers[id].ConfirmedPickup);
        SendTo(id, RavenSharedPacket.Snapshot, Save.State.Revision, RavenSharedWireHooks.Encode(snapshot));
    }

    private void ReceiveSnapshot(RavenSharedMessageHooks message)
    {
        if (Synchronized && message.Serial < Save.State.Revision) return;
        var snap = RavenSharedWireHooks.Decode<RavenSharedSnapshot>(message.Body);
        if (snap.State.Revision != message.Serial || message.Epoch.Length != 32) return;
        _epoch = message.Epoch;
        Save.State = snap.State;
        Save.Pickups = snap.Pickups;
        Save.History = snap.Missed;
        Save.CompletedFingerprints = snap.CompletedFingerprints;
        _pickupFence.Confirm(snap.ConfirmedPickup);
        Persist();
        RavenSharedNetworkHooks.Notify();
    }
}
