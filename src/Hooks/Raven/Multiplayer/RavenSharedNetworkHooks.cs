using Godot;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Runs;

namespace SurpriseRaven.Hooks.Raven;

internal static class RavenSharedNetworkHooks
{
    private static RavenSharedSession? _session;
    private static bool _initialized, _errorReported;
    internal static bool IsMultiplayer => !RavenRunLifetimeHooks.CleaningUp && RunManager.Instance.IsInProgress
        && RunManager.Instance.NetService?.Type is NetGameType.Host or NetGameType.Client;
    internal static bool SuppressAcquisitions => RavenSharedInventoryHooks.IsApplying;
    internal static Player? LocalPlayer => _session?.Local;
    internal static RavenSharedState? State => _session is { Synchronized: true } session ? session.Save.State : null;
    internal static bool BlocksMap => IsMultiplayer && _session?.BlocksMap == true;
    internal static event Action? Changed;
    internal static event Action<string, bool>? Answered;

    internal static void Initialize()
    {
        if (_initialized) return;
        RavenSharedStorageHooks.Initialize();
        if (Engine.GetMainLoop() is not SceneTree tree) throw new InvalidOperationException("No SceneTree.");
        tree.ProcessFrame += Tick;
        _initialized = true;
    }

    internal static void ObserveObtain(Player player, RelicModel relic, bool isDirectNeowAncient)
    {
        if (!IsMultiplayer || isDirectNeowAncient || SuppressAcquisitions || RavenRulesHooks.IsExcluded(relic)
            || !RavenRulesHooks.GrantsOpportunity(relic.Rarity)) return;
        var session = Bind();
        if (session is not null && ReferenceEquals(session.Run, player.RunState)
            && session.Run.Players.Any(p => ReferenceEquals(p, player))) session.Observe(player);
    }

    internal static void Request(string action, int index = -1, string relicId = "")
    {
        if (_session is not { Synchronized: true } session || !Actions.TryGetValue(action, out var kind))
        {
            Answered?.Invoke(action, false);
            return;
        }
        var state = session.Save.State;
        session.Request(action, new RavenSharedAction(kind, state.OpportunityId, state.Round, index, relicId, state.Revision));
    }

    private static readonly Dictionary<string, RavenSharedActionKind> Actions = new()
    {
        ["beginDrag"] = RavenSharedActionKind.BeginDrag, ["cancelDrag"] = RavenSharedActionKind.CancelDrag,
        ["submit"] = RavenSharedActionKind.Submit, ["claim"] = RavenSharedActionKind.Claim,
        ["releasePriority"] = RavenSharedActionKind.Release, ["skip"] = RavenSharedActionKind.Skip,
        ["voteWant"] = RavenSharedActionKind.Want, ["votePass"] = RavenSharedActionKind.Pass
    };

    internal static void Notify() => Changed?.Invoke();
    internal static void Reply(string action, bool accepted) => Answered?.Invoke(action, accepted);

    private static RavenSharedSession? Bind()
    {
        var manager = RunManager.Instance;
        var run = IsMultiplayer && !manager.IsCleaningUp && !manager.IsGameOver && manager.NetService.IsConnected
            ? manager.DebugOnlyGetState() : null;
        if (_session is not null && (!ReferenceEquals(_session.Run, run) || !ReferenceEquals(_session.Net, manager.NetService)))
        {
            _session.Dispose();
            _session = null;
            RavenSharedOverlayHooks.Reset();
        }
        if (_session is null && run is not null && manager.RunLobby is not null
            && run.Players.FirstOrDefault(p => p.NetId == manager.NetService.NetId) is { } local)
            _session = new RavenSharedSession(run, local, manager.NetService, manager.RunLobby);
        return _session;
    }

    private static void Tick()
    {
        try
        {
            if (Bind() is { } session)
            {
                session.Tick();
                RavenSharedOverlayHooks.Tick();
            }
            _errorReported = false;
        }
        catch (Exception error)
        {
            if (!_errorReported) Logger.Log($"[Raven MP] Session update failed: {error}");
            _errorReported = true;
        }
    }
}
