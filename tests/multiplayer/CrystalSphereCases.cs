using System.Reflection;
using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Nodes.Events.Custom.CrystalSphere;
using MegaCrit.Sts2.Core.Nodes.Screens;
using MegaCrit.Sts2.Core.Nodes.Screens.CardSelection;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;
using SurpriseRaven.Hooks.Raven;

internal static class CrystalSphereCases
{
    private const string Room = "1:29:crystal-sphere";

    internal static void Run()
    {
        var stack = Bare<NOverlayStack>();
        List<IOverlayScreen> overlays = [];
        Field(typeof(NOverlayStack), "_overlays").SetValue(stack, overlays);
        bool CanCover(bool deferred) => RavenOverlayHooks.CanCoverStack(stack, deferred);
        Program.Check(CanCover(false) && CanCover(true), "An empty overlay stack can host the lamp");

        var sphere = Bare<NCrystalSphereScreen>();
        overlays.Add(sphere);
        Program.Check(!CanCover(false) && !CanCover(true), "A live crystal board keeps its input after a map request");

        // CompleteMinigame awaits an OfferCustom reward set. Each card selection is another
        // native overlay above that set; IsFinished on the board is already true at this point.
        var rewards = Bare<NRewardsScreen>();
        overlays.Add(rewards);
        var lamp = new RavenState();
        RavenSessionHooks.Enqueue(lamp, 2, Room);
        for (int i = 0; i < 2; i++)
        {
            var card = Bare<NCardRewardSelectionScreen>();
            overlays.Add(card);
            Program.Check(ReferenceEquals(stack.Peek(), card) && !CanCover(false) && !CanCover(true),
                $"Native crystal card selection {i + 1} keeps focus while an opportunity waits");
            overlays.RemoveAt(overlays.Count - 1);
            Program.Check(ReferenceEquals(stack.Peek(), rewards) && !CanCover(false) && !CanCover(true),
                $"Returning from selection {i + 1} preserves the open crystal reward set");
        }
        overlays.RemoveAt(overlays.Count - 1);
        Program.Check(ReferenceEquals(stack.Peek(), sphere) && !CanCover(true) && lamp.PendingLights.Count == 1,
            "Returning from rewards preserves the opportunity until the finished callback");
        RavenCrystalSphereHooks.MarkSettled(sphere);
        RavenCrystalSphereHooks.MarkSettled(sphere);
        Program.Check(CanCover(false) && CanCover(true) && RavenCrystalSphereHooks.IsSettled(stack.Peek()),
            "A finished crystal board can host the lamp before or after Proceed");

        var anotherSphere = Bare<NCrystalSphereScreen>();
        overlays.Add(anotherSphere);
        Program.Check(!CanCover(false) && !CanCover(true) && !RavenCrystalSphereHooks.IsSettled(anotherSphere),
            "Another board never inherits the finished state");
        overlays.RemoveAt(overlays.Count - 1);
        CheckProceed(sphere);
        overlays.Clear();
        overlays.Add(rewards);
        Field(typeof(NRewardsScreen), "_isTerminal").SetValue(rewards, true);
        Program.Check(!CanCover(false) && CanCover(true), "Normal terminal rewards still allow the player's Proceed request");
        Field(typeof(NRewardsScreen), "<IsComplete>k__BackingField").SetValue(rewards, true);
        Program.Check(CanCover(false), "Normal fully claimed rewards allow automatic lamp entry");
    }

    private static void CheckProceed(NCrystalSphereScreen sphere)
    {
        var request = new RavenCrystalSphereProceedRequest();
        var run = new object();
        int calls = 0;
        void Proceed() => calls++;
        bool Live(NCrystalSphereScreen source) => ReferenceEquals(source, sphere);
        Program.Check(!RavenCrystalSphereProceedHooks.ShouldDefer(true, false, false)
            && !RavenCrystalSphereProceedHooks.ShouldDefer(false, true, false)
            && RavenCrystalSphereProceedHooks.ShouldDefer(true, true, false), "Only a settled board with lamp work defers new Proceed");
        Program.Check(request.TryDefer(sphere, run, Room, Proceed) && request.IsPending, "Capture native Proceed from the finished board");
        request.TryDefer(sphere, run, Room, Proceed);
        Program.Check(!request.TryResume(run, Room, Live, sphere, false) && request.IsPending && calls == 0,
            "Repeated manual or auto Proceed waits for the lamp to finish");
        Program.Check(!request.TryResume(run, Room, Live, Bare<NCardRewardSelectionScreen>(), true) && request.IsPending,
            "A covering choice overlay delays the original Proceed");
        Program.Check(request.TryResume(run, Room, Live, sphere, true) && !request.IsPending && calls == 1,
            "The original native Proceed runs once when the same board regains focus");
        request.TryDefer(sphere, run, Room, Proceed);
        request.TryResume(run, Room, Live, sphere, true);
        Program.Check(calls == 1 && !request.IsPending, "Post-replay automated clicks cannot issue a second Proceed");

        foreach (var stale in new[] { "run", "room", "screen" })
        {
            request.Reset();
            request.TryDefer(sphere, run, Room, Proceed);
            bool resumed = request.TryResume(stale == "run" ? new object() : run,
                stale == "room" ? "another room" : Room, _ => stale != "screen", sphere, true);
            Program.Check(!resumed && !request.IsPending && calls == 1, $"Discard stale {stale} without native navigation");
        }
    }

    // Godot nodes are opaque identities here. ScreenCount and Peek only read the game's
    // managed list; invoking Push/Remove would construct visuals and require the engine.
    private static T Bare<T>() where T : class
    {
        var value = (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
        GC.SuppressFinalize(value);
        return value;
    }

    private static FieldInfo Field(Type type, string name) =>
        type.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new MissingFieldException(type.FullName, name);
}
