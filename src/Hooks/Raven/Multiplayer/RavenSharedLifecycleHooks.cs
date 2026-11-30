using MegaCrit.Sts2.Core.Entities.Multiplayer;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Multiplayer.Game.Lobby;
using MegaCrit.Sts2.Core.Random;
using MegaCrit.Sts2.Core.Runs;

namespace SurpriseRaven.Hooks.Raven;

internal sealed partial class RavenSharedSession : IDisposable
{
    internal RunState Run { get; }
    internal Player Local { get; }
    internal INetGameService Net { get; }
    internal RavenSharedSave Save { get; }
    private readonly RunLobby _lobby;
    private readonly string _token = Guid.NewGuid().ToString("N");
    private string _epoch;
    private bool _disposed;
    private readonly RavenSharedPickupFenceHooks _pickupFence = new();
    private readonly Queue<Action> _operations = new();
    private bool _dispatching;
    private bool IsHost => Net.Type == NetGameType.Host;
    internal bool Synchronized => _epoch.Length != 0;
    private ulong[] Online => _lobby.Players.Select(p => p.id).Append(Local.NetId).Distinct().ToArray();
    private static long Now => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();

    internal RavenSharedSession(RunState run, Player local, INetGameService net, RunLobby lobby)
    {
        Run = run;
        Local = local;
        Net = net;
        _lobby = lobby;
        Save = RavenSharedStorageHooks.Get(run);
        _epoch = IsHost ? Guid.NewGuid().ToString("N") : "";
        // Pointer capture and the host's exact relic reference belong to the previous UI lifetime.
        if (IsHost && RavenSharedRecoveryHooks.ReleaseRestoredDrag(Save.State, RavenSharedInventoryHooks.Instance)) Persist();
        Net.RegisterMessageHandler<RavenSharedMessageHooks>(Receive);
        _lobby.RemotePlayerDisconnected += OnLeft;
        _lobby.PlayerRejoined += OnRejoined;
        Logger.Log($"[Raven MP] Bound {Net.Type} player {Local.NetId}, committed={Save.Applied}.");
    }

    internal bool BlocksMap => Save.State.Phase != RavenSharedPhase.Idle || Save.State.Queue.Count > 0
        || !IsHost && _pickupFence.Blocks(RavenServiceHooks.RoomKey(Local));

    internal void Observe(Player player) => Dispatch(() =>
    {
        if (!IsHost) { _pickupFence.Observe(RavenServiceHooks.RoomKey(player)); return; }
        long occurrence = Save.Pickups.GetValueOrDefault(player.NetId) + 1;
        Save.Pickups[player.NetId] = occurrence;
        var rng = new Rng(Run.Rng.Seed, FormattableString.Invariant($"SurpriseRaven.shared.initial.{player.NetId}.{occurrence}"));
        var lights = RavenGameplayOddsHooks.InitialLights(rng);
        RavenSharedRulesHooks.Enqueue(Save.State, RavenServiceHooks.RoomKey(player), lights);
        Logger.Log($"[Raven MP] Pickup {player.NetId}/{occurrence}, room={RavenServiceHooks.RoomKey(player)}, queued={Save.State.Queue.Count}.");
        Publish();
    });

    internal void Tick() => Dispatch(() =>
    {
        if (!Synchronized)
        {
            TryHello();
            return;
        }
        if (Run.BaseRoom is null || Net.IsGameLoading) return;
        if (IsHost && RavenSharedRulesHooks.ReconcileRoom(Save.State, RavenServiceHooks.RoomKey(Local))) Publish();
        UpdatePickupFences();
        UpdateReadiness();
        if (IsHost && RavenSharedRulesHooks.Tick(Save.State, Online, Now, RavenSharedInventoryHooks.Instance)) Publish();
        PumpCommands();
    });

    // Godot invokes callbacks on its main thread. Local UI callbacks and immediately completing
    // Tasks can re-enter a transition; queue them behind the current host decision.
    private void Dispatch(Action operation)
    {
        if (_disposed) return;
        _operations.Enqueue(operation);
        if (_dispatching) return;
        _dispatching = true;
        try
        {
            while (!_disposed && _operations.TryDequeue(out var next)) next();
        }
        finally { _dispatching = false; }
    }

    private void OnLeft(ulong peer) => Dispatch(() =>
    {
        if (_peers.Remove(peer, out var old)) _retiredTokens.Add(old.Token);
        if (!IsHost) return;
        if (RavenSharedRulesHooks.Tick(Save.State, Online, Now, RavenSharedInventoryHooks.Instance)) Publish();
        FinishIfAcknowledged();
    });

    private void OnRejoined(RunLobbyPlayer player) => Dispatch(() =>
    {
        if (IsHost && RavenSharedRulesHooks.Tick(Save.State, Online, Now, RavenSharedInventoryHooks.Instance)) Publish();
        // The returning client sends Hello after native inventories and the RitsuLib slot are restored.
    });

    private void Persist() => RavenSharedStorageHooks.Write(Run, Save);

    public void Dispose()
    {
        _disposed = true;
        Net.UnregisterMessageHandler<RavenSharedMessageHooks>(Receive);
        _lobby.RemotePlayerDisconnected -= OnLeft;
        _lobby.PlayerRejoined -= OnRejoined;
        _operations.Clear();
        foreach (var action in _requests.Values.ToArray()) RavenSharedNetworkHooks.Reply(action, false);
        _requests.Clear();
    }
}
