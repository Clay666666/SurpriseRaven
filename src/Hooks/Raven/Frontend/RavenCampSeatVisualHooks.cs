using Godot;
using MegaCrit.Sts2.Core.Entities.Players;

namespace SurpriseRaven.Hooks.Raven;

internal sealed partial class RavenCampSeatVisualHooks : Node2D
{
    private const float PetBaseSize = 100f;
    private readonly int _slot;
    private readonly bool _facesLeft;
    private readonly Dictionary<RavenCampPet, Node2D?> _pets = [];
    internal Player Player { get; }

    internal RavenCampSeatVisualHooks(Player player, int slot, int count)
    {
        Player = player;
        _slot = slot;
        Name = $"CampSeat{slot + 1}";
        var seat = RavenCampLayoutHooks.Seat(slot, count);
        _facesLeft = seat.FacesLeft;
        if (RavenCampCharacterHooks.Create(player, slot, seat.Bounds.Size) is { } character)
        {
            character.Position = seat.Foot;
            AddChild(character);
        }
    }

    internal void SyncPets(int count)
    {
        var wanted = RavenCampPetHooks.List(Player);
        ReconcilePets(wanted, _pets, CreatePet, RemovePet);
        for (int i = 0; i < wanted.Count; i++)
        {
            if (_pets[wanted[i]] is not { } model) continue;
            var seat = RavenCampLayoutHooks.Pet(_slot, count, i, wanted.Count);
            model.Position = seat.Foot;
            model.Scale = Vector2.One * (Math.Min(seat.Bounds.Size.X, seat.Bounds.Size.Y) / PetBaseSize);
        }
    }

    private Node2D? CreatePet(RavenCampPet key)
    {
        var model = RavenCampPetHooks.Create(key, Vector2.One * PetBaseSize, _facesLeft);
        if (model is not null) AddChild(model);
        return model;
    }

    private void RemovePet(Node2D? model)
    {
        if (model is null) return;
        RemoveChild(model);
        model.QueueFree();
    }

    // Reordering a pet or receiving the same inventory again must preserve its live animation.
    internal static void ReconcilePets<T>(IReadOnlyList<RavenCampPet> wanted, Dictionary<RavenCampPet, T> views,
        Func<RavenCampPet, T> create, Action<T> remove)
    {
        foreach (var key in views.Keys.Except(wanted).ToArray())
            if (views.Remove(key, out var old)) remove(old);
        foreach (var key in wanted)
            if (!views.ContainsKey(key)) views.Add(key, create(key));
    }
}
