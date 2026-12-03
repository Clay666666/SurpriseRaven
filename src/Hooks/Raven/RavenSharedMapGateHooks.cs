using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Runs;

namespace SurpriseRaven.Hooks.Raven;

// The host calls this only after every map vote has arrived, immediately before
// consuming its map RNG and queuing the authoritative move. Keep cancellations live.
[HarmonyPatch(typeof(MapSelectionSynchronizer), "MoveToMapCoord")]
internal static class RavenSharedMapGateHooks
{
    private static NMapScreen? _map;
    private static bool _fromTopBar;
    private static string? _mapRoom;
    private static NMapScreen? _lastOpened;
    private static bool _lastOpenedFromTopBar;
    private static MapSelectionSynchronizer? _advance;
    private static int _generation;
    private static string? _sourceRoom;
    internal static bool HasDeferredProceed => _map is not null && !_fromTopBar;
    internal static bool BlockTravel => RavenSharedNetworkHooks.BlocksMap
        || RavenSharedNetworkHooks.IsMultiplayer && RavenAcquisitionHooks.HasPendingSharedAcquisition;
    private static string? CurrentRoom => RunManager.Instance.DebugOnlyGetState()?.Players.FirstOrDefault() is { } player
        ? RavenServiceHooks.RoomKey(player) : null;

    internal static bool DeferMap(NMapScreen map, bool fromTopBar)
    {
        if (!BlockTravel)
        {
            if (RavenSharedNetworkHooks.IsMultiplayer && !map.IsOpen)
            {
                _lastOpened = map;
                _lastOpenedFromTopBar = fromTopBar;
            }
            return false;
        }
        _fromTopBar = ReferenceEquals(map, _map) ? _fromTopBar && fromTopBar : fromTopBar;
        _map = map;
        _mapRoom = CurrentRoom;
        return true;
    }

    [HarmonyPrefix]
    private static bool RavenSharedMapAdvancePrefix(MapSelectionSynchronizer __instance)
    {
        if (!BlockTravel) return true;
        _advance = __instance;
        _generation = __instance.MapGenerationCount;
        _sourceRoom = CurrentRoom;
        return false;
    }

    internal static void Tick()
    {
        if (BlockTravel)
        {
            if (NMapScreen.Instance is { IsOpen: true } open)
            {
                DeferMap(open, !ReferenceEquals(_lastOpened, open) || _lastOpenedFromTopBar);
                open.Close(false);
            }
            return;
        }
        if (RavenCrystalSphereProceedHooks.TryResume()) return;
        if (_advance is null && _map is null) return;
        if (RavenSharedNetworkHooks.LocalPlayer is not { } player) { Reset(); return; }
        if (_advance is { } advance)
        {
            _advance = null;
            if (ReferenceEquals(advance, RunManager.Instance.MapSelectionSynchronizer)
                && _sourceRoom == RavenServiceHooks.RoomKey(player)
                && _generation == advance.MapGenerationCount
                && player.RunState.Players.All(p => advance.GetVote(p)?.mapGenerationCount == _generation))
            {
                _map = null;
                AccessTools.Method(typeof(MapSelectionSynchronizer), "MoveToMapCoord").Invoke(advance, null);
                return;
            }
        }
        var map = _map;
        _map = null;
        if (map is not null && _mapRoom == CurrentRoom && GodotObject.IsInstanceValid(map) && ReferenceEquals(map, NMapScreen.Instance))
            map.Open(_fromTopBar);
    }

    internal static void DiscardMapOpen()
    {
        _map = null;
        _mapRoom = null;
        _lastOpened = null;
    }

    internal static void Reset()
    {
        DiscardMapOpen();
        _advance = null;
        _sourceRoom = null;
    }
}
