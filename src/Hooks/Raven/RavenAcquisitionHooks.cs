using HarmonyLib;
using MegaCrit.Sts2.Core.Commands;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;
using System.Runtime.CompilerServices;

namespace SurpriseRaven.Hooks.Raven;

// Only this overload is patched: Obtain<T> delegates to it in the local game API.
[HarmonyPatch(typeof(RelicCmd), nameof(RelicCmd.Obtain),
    new[] { typeof(RelicModel), typeof(Player), typeof(int) })]
internal static class RavenAcquisitionHooks
{
    private sealed class AcquisitionCount { internal int Pending; }
    private static readonly ConditionalWeakTable<IRunState, AcquisitionCount> SharedCounts = new();
    internal static bool HasPendingSharedAcquisition =>
        RunManager.Instance.DebugOnlyGetState() is { } run && SharedCounts.TryGetValue(run, out var count)
        && Volatile.Read(ref count.Pending) > 0;

    internal sealed class AcquisitionScope
    {
        private int _finished;
        private readonly Action _finish;

        internal bool IsDirectNeowAncient { get; }
        internal bool Shared { get; init; }
        internal bool Suppressed { get; init; }
        internal long Generation { get; } = RavenServiceHooks.Generation;

        internal AcquisitionScope(Action? finish = null, bool isDirectNeowAncient = false)
        {
            _finish = finish ?? RavenServiceHooks.AcquisitionFinished;
            IsDirectNeowAncient = isDirectNeowAncient;
        }

        internal void Complete()
        {
            if (Interlocked.Exchange(ref _finished, 1) == 0)
                _finish();
        }
    }

    [HarmonyPrefix]
    private static bool RavenObtainPrefix(Player player, RelicModel relic, out AcquisitionScope? __state,
        ref Task<RelicModel> __result)
    {
        if (RavenSharedNetworkHooks.IsMultiplayer && ReferenceEquals(RunManager.Instance.DebugOnlyGetState(), player.RunState))
        {
            var count = SharedCounts.GetValue(player.RunState, static _ => new AcquisitionCount());
            bool observe = !RavenSharedNetworkHooks.SuppressAcquisitions;
            bool neowGift = observe && RavenAcquisitionSourceHooks.CaptureSharedNeowAncient(player, relic);
            Interlocked.Increment(ref count.Pending);
            __state = new AcquisitionScope(() => Interlocked.Decrement(ref count.Pending), neowGift)
                { Shared = true, Suppressed = !observe };
            return true;
        }
        bool live = RavenServiceHooks.BindLivePlayer(player);
        if (live && !RavenNativeRelicOfferHooks.CanClaimNative(player, relic, includePurchases: false))
        {
            __state = null;
            __result = Task.FromResult(player.Relics.FirstOrDefault(held => held.Id == relic.Id) ?? relic);
            Logger.Log($"[Raven] Native acquisition rejected before insertion and pickup effects: {relic.Id}.");
            return false;
        }
        bool neow = live && RavenAcquisitionSourceHooks.CaptureDirectNeowAncient(player, relic);
        __state = new AcquisitionScope(live ? RavenServiceHooks.BeginObservedAcquisition() : static () => { },
            neow);
        return true;
    }

    [HarmonyPostfix]
    private static void RavenObtainPostfix(Player player, AcquisitionScope? __state,
        ref Task<RelicModel> __result)
    {
        if (__state is null) return;
        __result = ObserveObtain(__result,
            obtained =>
            {
                if (__state.Shared) RavenSharedNetworkHooks.ObserveObtain(player, obtained, __state.IsDirectNeowAncient);
                else RavenServiceHooks.OnObtained(player, obtained, __state.IsDirectNeowAncient);
            }, __state);
    }

    internal static async Task<RelicModel> ObserveObtain(
        Task<RelicModel> original, Action<RelicModel> notify, AcquisitionScope scope)
    {
        try
        {
            // Keep the game's synchronization context and original failure semantics.
            var obtained = await original;
            try
            {
                if (!scope.Suppressed && (scope.Shared || scope.Generation == RavenServiceHooks.Generation)) notify(obtained);
            }
            catch (Exception error)
            {
                // A Mod notification must not turn a successful original award into a failure.
                Logger.Log($"[Raven] Acquisition notification failed: {error}");
            }
            return obtained;
        }
        finally
        {
            scope.Complete();
        }
    }

    [HarmonyFinalizer]
    private static Exception? RavenObtainFinalizer(Exception? __exception,
        AcquisitionScope? __state)
    {
        // Original synchronous exceptions skip Postfix, hence need their own balance.
        if (__exception is not null) __state?.Complete();
        return __exception;
    }
}
