using System.Reflection;
using System.Runtime.CompilerServices;
using Godot;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Models.Characters;
using MegaCrit.Sts2.Core.Models.Relics;
using SurpriseRaven.Hooks.Raven;
using static Program;

internal static class PetVisualCases
{
    internal static void Run()
    {
        var owner = NewPlayer<Ironclad>(11, "IRONCLAD", out var inventory);
        var chick = NewModel<Byrdpip>("BYRDPIP");
        Set(typeof(Byrdpip), chick, "_skin", "version2");
        var soldier = NewModel<PaelsLegion>("PAELS_LEGION");
        Set(typeof(PaelsLegion), soldier, "_skin", "horns");
        inventory.AddRange([NewModel<Strawberry>("STRAWBERRY"), chick, soldier, chick,
            NewModel<BoundPhylactery>("BOUND_PHYLACTERY"), NewModel<PhylacteryUnbound>("PHYLACTERY_UNBOUND")]);
        var pets = RavenCampPetHooks.List(owner);
        CheckAnimationContinuity(pets);
        Check(pets.Select(p => p.VisualId).SequenceEqual(["byrdpip", "paels_legion", "byrdpip", "osty"]),
            "Current inventory order and a single non-native Osty");
        Check(pets.All(p => p.OwnerId == 11) && pets[0].Skin == "version2" && pets[1].Skin == "horns"
            && pets[0].Copy == 0 && pets[2].Copy == 1, "Owner, saved appearance and duplicate keys");
        inventory.Remove(soldier);
        Check(RavenCampPetHooks.List(owner).SequenceEqual([pets[0], pets[2], pets[3]]),
            "Removing a different pet preserves all surviving visual keys");
        var restored = NewPlayer<Ironclad>(11, "IRONCLAD", out var again);
        var restoredChick = NewModel<Byrdpip>("BYRDPIP");
        Set(typeof(Byrdpip), restoredChick, "_skin", "version2");
        again.AddRange([restoredChick, restoredChick, NewModel<PhylacteryUnbound>("PHYLACTERY_UNBOUND")]);
        Check(RavenCampPetHooks.List(restored).SequenceEqual(RavenCampPetHooks.List(owner)),
            "Reconstructed relic instances match the same visual keys");
        var necro = NewPlayer<Necrobinder>(22, "NECROBINDER", out var necroItems);
        necroItems.AddRange(inventory);
        var native = RavenCampPetHooks.List(necro);
        Check(native.All(p => p.OwnerId == 22 && p.VisualId != "osty") && native[0] != pets[0],
            "Necrobinder's native companion is rendered once and teammates own distinct visuals");
        inventory.Clear();
        Check(RavenCampPetHooks.List(owner).Count == 0, "No pet is inferred from a deck, event history or combat state");
        CheckBeta(necro, necroItems);
        CheckBounds();
    }

    private static void CheckBeta(Player player, List<RelicModel> inventory)
    {
        var game = typeof(RelicModel).Assembly;
        var birdType = game.GetType("MegaCrit.Sts2.Core.Models.Relics.Byrdine");
        var wuppyType = game.GetType("MegaCrit.Sts2.Core.Models.Relics.Wuppy");
        Check((birdType is null) == (wuppyType is null), "Both beta-only relic types are optional on stable");
        if (birdType is null || wuppyType is null) return;
        inventory.Clear();
        var bird = (RelicModel)NewModel(birdType, "BYRDINE");
        Set(birdType, bird, "_hair", "hair/v3");
        var wuppy = (RelicModel)NewModel(wuppyType, "WUPPY");
        Set(wuppyType, wuppy, "_currentHp", 27);
        inventory.AddRange([bird, wuppy]);
        var pets = RavenCampPetHooks.List(player);
        Check(pets is [{ VisualId: "byrdine_monster", Skin: "hair/v3", EyeSkin: "eye/necro" }, { VisualId: "wuppy" }],
            "Beta saved hair, owner-specific eye skin and living Wuppy");
        Set(wuppyType, wuppy, "_currentHp", 0);
        Check(RavenCampPetHooks.List(player).SequenceEqual(pets), "A held Wuppy keeps its visual at zero HP");
        inventory.Remove(wuppy);
        Check(RavenCampPetHooks.List(player).SequenceEqual([pets[0]]), "Losing the relic removes only its visual");
        var other = NewPlayer<Ironclad>(33, "IRONCLAD", out var items);
        items.Add(bird);
        Check(RavenCampPetHooks.List(other).Single().EyeSkin == "eye/ironclad", "Byrdine eye skin follows its owner");
    }

    private static void CheckBounds()
    {
        // Native Wuppy has elevated, asymmetric vertical bounds; the other pets end at y=0.
        var source = new Rect2(-82, -195, 164, 123);
        foreach (bool flip in new[] { false, true })
        {
            var t = RavenCampPetHooks.Fit(source, new Vector2(100, 60), flip);
            var mapped = t * source;
            var foot = t * new Vector2(source.GetCenter().X, source.End.Y);
            Check(foot.IsZeroApprox() && mapped.Size.X <= 100.001f && Mathf.IsEqualApprox(mapped.Size.Y, 60)
                && Math.Sign(t.X.X) == (flip ? -1 : 1), "Both orientations fit and retain the same foot anchor");
        }
    }

    private static void CheckAnimationContinuity(IReadOnlyList<RavenCampPet> pets)
    {
        var views = new Dictionary<RavenCampPet, object>();
        var removed = new List<object>();
        int created = 0;
        object Create(RavenCampPet _) { created++; return new(); }
        void Sync(params RavenCampPet[] list) =>
            RavenCampSeatVisualHooks.ReconcilePets(list, views, Create, removed.Add);

        Sync(pets[0], pets[1]);
        var chick = views[pets[0]];
        var soldier = views[pets[1]];
        Sync(pets[1], pets[0], pets[2]);
        Check(ReferenceEquals(chick, views[pets[0]]) && ReferenceEquals(soldier, views[pets[1]]) && created == 3,
            "Adding or reordering companions keeps existing animated nodes");
        Sync(pets[1], pets[2]);
        Sync(pets[1], pets[2]);
        Check(removed.SequenceEqual([chick]) && ReferenceEquals(soldier, views[pets[1]]) && created == 3,
            "A removed relic retires just its own visual, repeated snapshots do not restart idle");
    }

    private static Player NewPlayer<T>(ulong id, string characterId, out List<RelicModel> inventory)
        where T : CharacterModel
    {
        var player = (Player)RuntimeHelpers.GetUninitializedObject(typeof(Player));
        Set(typeof(Player), player, "<NetId>k__BackingField", id);
        Set(typeof(Player), player, "<Character>k__BackingField", NewModel<T>(characterId));
        inventory = [];
        Set(typeof(Player), player, "_relics", inventory);
        return player;
    }

    private static T NewModel<T>(string entry) where T : AbstractModel => (T)NewModel(typeof(T), entry);

    private static AbstractModel NewModel(Type type, string entry)
    {
        var model = (AbstractModel)RuntimeHelpers.GetUninitializedObject(type);
        Set(typeof(AbstractModel), model, "<Id>k__BackingField",
            new ModelId(model is CharacterModel ? "CHARACTER" : "RELIC", entry));
        return model;
    }

    private static void Set(Type declaring, object instance, string name, object value) =>
        (declaring.GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)
            ?? throw new MissingFieldException(declaring.FullName, name)).SetValue(instance, value);
}
