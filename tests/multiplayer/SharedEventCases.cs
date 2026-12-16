using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Events;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Events;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using MegaCrit.Sts2.Core.Nodes.Events.Custom.CrystalSphere;
using MegaCrit.Sts2.Core.Runs;
using SurpriseRaven.Hooks.Raven;
using static SurpriseRaven.Hooks.Raven.RavenSharedOverlayHooks;

internal static class SharedEventCases
{
    internal static void Run()
    {
        var peer = Bare<Player>();
        var local = Bare<Player>();
        var run = Bare<RunState>();
        Field<RunState>("_players").SetValue(run, new List<Player> { peer, local });
        var sync = Bare<EventSynchronizer>();
        Field<EventSynchronizer>("_playerCollection").SetValue(sync, run);
        var slots = CreateSlots(sync);
        bool Ready() => CanCoverEvent(sync, local, false, null);

        Program.Check(!CanCoverEvent(null, local, false, null) && !CanCoverEvent(sync, null, false, null),
            "An unbound synchronizer or local player cannot admit the lamp");
        Program.Check(!Ready(), "Wait until BeginEvent has populated the local slot");
        var first = Bare<Pael>();
        SetOwner(first, peer);
        SetFinished(first);
        AddSlot(slots, first);
        Program.Check(CanCoverEvent(sync, peer, false, null) && !Ready(),
            "A finished teammate does not release the local player's pending event");

        var current = Bare<Pael>();
        typeof(AbstractModel).GetProperty(nameof(AbstractModel.IsMutable))!.SetValue(current, true);
        AddSlot(slots, current);
        var options = (List<EventOption>)current.CurrentOptions;
        var proceed = Bare<EventOption>();
        typeof(EventOption).GetProperty(nameof(EventOption.IsProceed))!.SetValue(proceed, true);
        options.Add(proceed);
        Program.Check(!Ready(), "An ownerless event cannot admit the lamp");
        SetOwner(current, peer);
        Program.Check(!Ready(), "A stale slot belonging to another player cannot admit the lamp");
        SetOwner(current, local);
        Program.Check(Ready(), "Proceed alone admits the lamp");
        options.Add(Bare<EventOption>());
        Program.Check(!Ready(), "An outstanding event choice retains input alongside Proceed");
        options.Clear();
        Program.Check(!Ready(), "An empty unfinished event waits for its options");
        Program.Check(CanCoverEvent(sync, local, true, null), "A deferred Proceed preserves lamp entry");
        var sphere = Bare<NCrystalSphereScreen>();
        Program.Check(!CanCoverEvent(sync, local, false, sphere), "An unsettled sphere cannot bypass the event");
        RavenCrystalSphereHooks.MarkSettled(sphere);
        Program.Check(CanCoverEvent(sync, local, false, sphere), "A settled sphere releases the event gate");
        SetFinished(current);
        Program.Check(Ready(), "A finished event needs no options");
        slots.Clear();
        Program.Check(!Ready(), "A new room cannot reuse the previous event");
    }

    // Use the native GetEventForPlayer in both builds without starting a room or network service.
    // 111 stores event models directly, 115 wraps each in a PlayerEventState.
    private static IList CreateSlots(EventSynchronizer sync)
    {
        var field = typeof(EventSynchronizer).GetField("_events", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? Field<EventSynchronizer>("_playerEvents");
        var slots = (IList)Activator.CreateInstance(field.FieldType)!;
        field.SetValue(sync, slots);
        return slots;
    }

    private static void AddSlot(IList slots, EventModel model)
    {
        if (slots is List<EventModel> direct) { direct.Add(model); return; }
        var type = slots.GetType().GenericTypeArguments.Single();
        var slot = RuntimeHelpers.GetUninitializedObject(type);
        type.GetField("eventModel")!.SetValue(slot, model);
        slots.Add(slot);
    }

    private static void SetOwner(EventModel model, Player owner) =>
        typeof(EventModel).GetProperty(nameof(EventModel.Owner))!.SetValue(model, owner);

    private static void SetFinished(EventModel model) => Field<EventModel>("_isFinished").SetValue(model, true);

    private static FieldInfo Field<T>(string name) =>
        typeof(T).GetField(name, BindingFlags.Instance | BindingFlags.NonPublic) ?? throw new MissingFieldException(typeof(T).FullName, name);

    private static T Bare<T>() where T : class
    {
        var value = (T)RuntimeHelpers.GetUninitializedObject(typeof(T));
        GC.SuppressFinalize(value);
        return value;
    }
}
