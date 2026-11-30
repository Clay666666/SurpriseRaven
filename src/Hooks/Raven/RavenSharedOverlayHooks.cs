using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Rooms;
using MegaCrit.Sts2.Core.Nodes.Screens;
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
        if (NEventRoom.Instance is not null && !RavenSharedMapGateHooks.HasDeferredProceed)
        {
            var localEvent = RunManager.Instance.EventSynchronizer?.Events.FirstOrDefault(
                e => ReferenceEquals(e.Owner, RavenSharedNetworkHooks.LocalPlayer));
            if (localEvent is null || !localEvent.IsFinished && (localEvent.CurrentOptions.Count == 0
                || localEvent.CurrentOptions.Any(option => !option.IsProceed))) return false;
        }
        return stack.ScreenCount == 0
            || stack.Peek() is NRewardsScreen rewards && (rewards.IsComplete || RavenSharedMapGateHooks.HasDeferredProceed);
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
