using System.Runtime.CompilerServices;
using HarmonyLib;
using MegaCrit.Sts2.Core.Nodes.Events.Custom.CrystalSphere;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;

namespace SurpriseRaven.Hooks.Raven;

// DivinationCount reaches zero before the native rewards are offered. Finished is
// delivered after the reward task returns, while this particular screen stays on the stack.
[HarmonyPatch(typeof(NCrystalSphereScreen), "OnMinigameFinished", new Type[] { })]
internal static class RavenCrystalSphereHooks
{
    private static readonly ConditionalWeakTable<NCrystalSphereScreen, object> SettledScreens = new();

    internal static bool IsSettled(IOverlayScreen? screen) =>
        screen is NCrystalSphereScreen crystal && SettledScreens.TryGetValue(crystal, out _);

    internal static bool IsUnsettled(IOverlayScreen screen) =>
        screen is NCrystalSphereScreen crystal && !SettledScreens.TryGetValue(crystal, out _);

    internal static void MarkSettled(NCrystalSphereScreen screen) => SettledScreens.GetOrCreateValue(screen);

    [HarmonyPostfix]
    private static void RavenCrystalSphereFinishedPostfix(NCrystalSphereScreen __instance)
    {
        if (!RavenServiceHooks.IsSingleplayer) return;
        MarkSettled(__instance);
        Logger.Log("[Raven] Crystal Sphere rewards settled; lamp may cover the terminal screen.");
    }
}
