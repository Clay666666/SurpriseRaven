using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using MegaCrit.Sts2.Core.Multiplayer.Game;
using SurpriseRaven.Hooks.Raven;
using static Program;

internal static class ModeCases
{
    internal static void Run()
    {
        foreach (var mode in Enum.GetValues<NetGameType>()) CheckMode(mode);
        CheckMode(null);
        CheckMode((NetGameType)int.MaxValue);
        CheckAssembly();
    }

    private static void CheckMode(NetGameType? mode)
    {
        bool allowed = RavenServiceHooks.AllowsLamp(mode);
        bool solo = mode == NetGameType.Singleplayer;
        Check(allowed == solo, $"Lamp activation for {mode?.ToString() ?? "no service"}");
        foreach (bool pending in new[] { false, true })
        foreach (bool panel in new[] { false, true })
        {
            Check(RavenMapGateHooks.ShouldDefer(allowed, pending, panel, false) == (solo && (pending || panel)),
                $"Map gate for {mode}, pending={pending}, panel={panel}");
            Check(!RavenMapGateHooks.ShouldDefer(allowed, pending, panel, true),
                $"Replaying a deferred map must never start a second deferral for {mode}");
        }
    }

    private static void CheckAssembly()
    {
        // Inspect the exact DLL under test without resolving the engine's optional dependencies.
        using var stream = File.OpenRead(typeof(RavenState).Assembly.Location);
        using var image = new PEReader(stream);
        var metadata = image.GetMetadataReader();
        var types = metadata.TypeDefinitions.Select(h => metadata.GetString(metadata.GetTypeDefinition(h).Name));
        Check(!types.Any(name => name.StartsWith("RavenShared", StringComparison.Ordinal)
            || name.StartsWith("IRavenShared", StringComparison.Ordinal)),
            "The solo assembly must omit the shared session, storage, panel and settlement types");
        var references = metadata.TypeReferences.Select(h => metadata.GetTypeReference(h));
        Check(!references.Any(type => metadata.GetString(type.Name) == "INetMessage"
            && metadata.GetString(type.Namespace) == "MegaCrit.Sts2.Core.Multiplayer.Serialization"),
            "The game must not discover any multiplayer message defined by the solo mod");
        var members = metadata.MemberReferences.Select(h => metadata.GetString(metadata.GetMemberReference(h).Name));
        Check(!members.Any(name => name is "RegisterMessageHandler" or "UnregisterMessageHandler"),
            "The solo assembly must not register multiplayer message handlers");
    }
}
