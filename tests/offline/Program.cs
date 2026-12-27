using System.Runtime.CompilerServices;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Entities.Relics;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Relics;
using MegaCrit.Sts2.Core.Saves.Runs;
using SurpriseRaven.Hooks.Raven;

internal static class Program
{
    private static int _checks;
    internal static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
        _checks++;
    }

    private static void Main()
    {
        // The game module initializer asks Sentry.Godot to attach to an existing native
        // bridge. This dotnet process has no engine, including when launched from an editor.
        Environment.SetEnvironmentVariable("SENTRY_GODOT_LIB_PATH", null);
        RunCases();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void RunCases()
    {
        ModeCases.Run();
        Singleplayer();
        CrystalSphereCases.Run();
        BirdVisualCases.Run();
        BirdContactCases.Run();
        BirdOfferingGazeCases.Run();
        PropVisualCases.Run();
        StageLayoutCases.Run();
        RewardDeliveryCases.Run();
        SinglePresentationCases.Run();
        Console.WriteLine($"Passed {_checks} offline checks with {typeof(Player).Assembly.Location}");
        Console.WriteLine("RAVEN_OFFLINE_ASSEMBLIES=" + System.Text.Json.JsonSerializer.Serialize(new {
            mod = Loaded(typeof(RavenState).Assembly), game = Loaded(typeof(Player).Assembly), checks = _checks
        }));
    }

    private static object Loaded(System.Reflection.Assembly assembly)
    {
        using var file = File.OpenRead(assembly.Location);
        return new { path = file.Name, sha256 = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(file)) };
    }

    internal static SerializableRelic Relic(string entry) => new() { Id = new ModelId("RELIC", entry), FloorAddedToDeck = 1 };

    private static void Singleplayer()
    {
        Check(RavenRulesHooks.GrantsOpportunity(RelicRarity.Uncommon) && !RavenRulesHooks.GrantsOpportunity(RelicRarity.Common),
            "Single-player rarity gates");
        var state = new RavenState();
        RavenSessionHooks.Enqueue(state, 3, "room");
        state.BonusCandidates.Add(Relic("LEGACY"));
        Check(RavenSessionHooks.MigrateLegacy(state) && state.Pending!.RoundAlreadyApplied
            && state.Pending.Candidates.Single().Id?.Entry == "LEGACY", "Old single-player bonus save migration");
        var relic = (RelicModel)RuntimeHelpers.GetUninitializedObject(typeof(Strawberry));
        int observed = 0, completed = 0;
        var scope = new RavenAcquisitionHooks.AcquisitionScope(() => completed++);
        var result = RavenAcquisitionHooks.ObserveObtain(Task.FromResult(relic), _ => observed++, scope).GetAwaiter().GetResult();
        scope.Complete();
        Check(ReferenceEquals(result, relic) && observed == 1 && completed == 1, "Single-player pickup exactly once");
    }
}
