using MegaCrit.Sts2.Core.Runs;
using STS2RitsuLib;
using STS2RitsuLib.RunData;

namespace SurpriseRaven.Hooks.Raven;

internal sealed class RavenSharedSave
{
    public RavenSharedState State { get; set; } = new();
    public Dictionary<ulong, long> Pickups { get; set; } = [];
    // Native rejoin captures the host's inventories and this cursor together.
    public long Applied { get; set; }
    public long Started { get; set; }
    public string Before { get; set; } = "";
    public List<RavenSharedCommand> History { get; set; } = [];
    public Dictionary<long,string> CompletedFingerprints { get; set; } = [];
}

internal static class RavenSharedStorageHooks
{
    private static RunSavedData<RavenSharedSave>? _slot;
    internal static void Initialize() => _slot ??= RitsuLibFramework.GetRunSavedDataStore(ModEntry.ModId)
        .Register("shared_lamp_v1", () => new RavenSharedSave(), new RunSavedDataOptions
        {
            SchemaVersion = 1, WritePolicy = RunSavedDataWritePolicy.WhenSet, SyncLobbyOnChange = false
        });
    internal static RavenSharedSave Get(RunState run) => _slot!.Get(run);
    internal static void Write(RunState run, RavenSharedSave save) => _slot!.Set(run, save);
}
