using Godot;
using HarmonyLib;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Nodes;
using MegaCrit.Sts2.Core.Nodes.CommonUi;
using MegaCrit.Sts2.Core.Nodes.Events.Custom.CrystalSphere;
using MegaCrit.Sts2.Core.Nodes.GodotExtensions;
using MegaCrit.Sts2.Core.Nodes.Screens.Capstones;
using MegaCrit.Sts2.Core.Nodes.Screens.Map;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using MegaCrit.Sts2.Core.Runs;
using System.Reflection;

namespace SurpriseRaven.Hooks.Raven;

[HarmonyPatch(typeof(NCrystalSphereScreen), "OnProceedButtonPressed", [typeof(NButton)])]
internal static class RavenCrystalSphereProceedHooks
{
    private static readonly RavenCrystalSphereProceedRequest Request = new();
    private static readonly MethodInfo Proceed = AccessTools.DeclaredMethod(
        typeof(NCrystalSphereScreen), "OnProceedButtonPressed", [typeof(NButton)]);
    private static bool _replaying;

    internal static bool ShouldDefer(bool settled, bool blocked, bool alreadyDeferred) =>
        settled && (blocked || alreadyDeferred);

    private static Player? LocalPlayer => RavenSharedNetworkHooks.IsMultiplayer
        ? RavenSharedNetworkHooks.LocalPlayer
        : RunManager.Instance.DebugOnlyGetState()?.Players.FirstOrDefault();

    private static bool BlocksProceed => RavenSharedNetworkHooks.IsMultiplayer
        ? RavenSharedMapGateHooks.BlockTravel
        : RavenServiceHooks.IsSingleplayer && (RavenServiceHooks.State.HasOpportunity || RavenOverlayHooks.HasOpenPanel
            || RavenServiceHooks.HasPendingAcquisition);

    [HarmonyPrefix]
    private static bool RavenDeferCrystalProceed(NCrystalSphereScreen __instance, NButton _)
    {
        if (_replaying || !RavenCrystalSphereHooks.IsSettled(__instance) || !IsLive(__instance)
            || LocalPlayer is not { } player) return true;
        if (RavenServiceHooks.IsSingleplayer) RavenServiceHooks.BindLivePlayer(player);
        var room = RavenServiceHooks.RoomKey(player);
        bool alreadyDeferred = Request.IsPending && Request.Matches(__instance, player.RunState, room);
        if (!ShouldDefer(true, BlocksProceed, alreadyDeferred)) return true;
        if (Request.TryDefer(__instance, player.RunState, room, () => Replay(__instance, _)))
            Logger.Log("[Raven] Deferred crystal sphere Proceed until lamp opportunities finish.");
        return false;
    }

    internal static bool TryResume()
    {
        if (!Request.IsPending) return false;
        var player = LocalPlayer;
        var stack = NOverlayStack.Instance;
        bool safe = player is not null && !BlocksProceed
            && !RunManager.Instance.IsCleaningUp && !RunManager.Instance.IsGameOver
            && (RavenSharedNetworkHooks.IsMultiplayer || RavenServiceHooks.CanInteract(player))
            && NGame.Instance?.Transition.InTransition != true
            && NModalContainer.Instance?.OpenModal is null && NCapstoneContainer.Instance?.InUse != true
            && NMapScreen.Instance?.IsOpen != true;
        bool resumed = Request.TryResume(player?.RunState, player is null ? null : RavenServiceHooks.RoomKey(player),
            IsLive, stack is { ScreenCount: > 0 } ? stack.Peek() : null, safe);
        return resumed || Request.IsPending;
    }

    private static bool IsLive(NCrystalSphereScreen screen) =>
        GodotObject.IsInstanceValid(screen) && !screen.IsQueuedForDeletion()
        && NOverlayStack.Instance is { } stack && ReferenceEquals(screen.GetParent(), stack);

    private static void Replay(NCrystalSphereScreen screen, NButton button)
    {
        RavenMapGateHooks.Reset();
        RavenSharedMapGateHooks.DiscardMapOpen();
        _replaying = true;
        try
        {
            Proceed.Invoke(screen, [button]);
            Logger.Log("[Raven] Deferred crystal sphere Proceed resumed.");
        }
        catch (Exception error)
        {
            Request.Reset();
            Logger.Log($"[Raven] Deferred crystal sphere Proceed failed: {error}");
        }
        finally { _replaying = false; }
    }

    internal static void Reset() => Request.Reset();
}
