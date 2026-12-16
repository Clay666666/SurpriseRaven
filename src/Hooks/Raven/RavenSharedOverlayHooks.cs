using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Runs;

namespace SurpriseRaven.Hooks.Raven;

internal static class RavenSharedOverlayHooks
{
    private static RavenSharedPanelHooks? _panel;
    private static readonly System.Reflection.FieldInfo TreasurePicking =
        AccessTools.Field(typeof(NTreasureRoom), "_isRelicCollectionOpen");

    internal static bool CanEnter()
    {
        if (_panel is not null || NRun.Instance is not { } run || NOverlayStack.Instance is not { } stack
            || NGame.Instance?.Transition.InTransition == true || NModalContainer.Instance?.OpenModal is not null
            || NMapScreen.Instance?.IsOpen == true || NCapstoneContainer.Instance?.InUse == true
            || run.MerchantRoom?.Inventory?.IsOpen == true
            || RunManager.Instance.TreasureRoomRelicSynchronizer?.CurrentRelics is not null
            || run.TreasureRoom is { } treasure && TreasurePicking.GetValue(treasure) is true) return false;
        bool deferred = RavenSharedMapGateHooks.HasDeferredProceed;
        return RavenOverlayHooks.CanCoverStack(stack, deferred)
            && (NEventRoom.Instance is null || CanCoverEvent(RunManager.Instance.EventSynchronizer,
                RavenSharedNetworkHooks.LocalPlayer, deferred, stack.Peek()));
    }

    internal static bool CanCoverEvent(EventSynchronizer? events, Player? local, bool deferred, IOverlayScreen? top)
    {
        if (local is null) return false;
        if (deferred || RavenCrystalSphereHooks.IsSettled(top)) return true;
        if (events is null) return false;

        EventModel? current;
        try { current = events.GetEventForPlayer(local); }
        // Both versions index a list that BeginEvent repopulates one player at a time.
        catch (ArgumentOutOfRangeException error) when (error.ParamName == "index") { return false; }

        if (current is null || !ReferenceEquals(current.Owner, local)) return false;
        if (current.IsFinished) return true;
        var options = current.CurrentOptions;
        return options.Count > 0 && options.All(option => option.IsProceed);
    }

    internal static void Tick()
    {
        var state = RavenSharedNetworkHooks.State;
        var local = RavenSharedNetworkHooks.LocalPlayer;
        if (_panel is not null && (!GodotObject.IsInstanceValid(_panel) || _panel.IsQueuedForDeletion()))
            _panel = null;
        if (local is null) { Reset(); return; }
        if (state is null) return;
        if (_panel is not null && state.Phase == RavenSharedPhase.Idle)
        {
            _panel.Sync();
            if (!_panel.PlayingSwallow || state.RoomKey != RavenServiceHooks.RoomKey(local)) Dismiss();
        }
        if (_panel is null || RavenSharedNetworkHooks.BlocksMap) RavenSharedMapGateHooks.Tick();
        if (state.Phase == RavenSharedPhase.Idle) return;
        if (_panel is null)
        {
            if (!CanEnter()) return;
            _panel = new RavenSharedPanelHooks(local);
            NOverlayStack.Instance!.Push(_panel);
        }
        _panel.Sync();
    }

    private static void Dismiss()
    {
        var panel = _panel;
        _panel = null;
        if (panel is null || !GodotObject.IsInstanceValid(panel) || panel.IsQueuedForDeletion()) return;
        if (panel.GetParent() is NOverlayStack stack) stack.Remove(panel);
        else panel.AfterOverlayClosed();
    }

    internal static void Reset()
    {
        RavenSharedMapGateHooks.Reset();
        Dismiss();
    }
}
