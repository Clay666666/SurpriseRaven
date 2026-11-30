using Godot;
using MegaCrit.Sts2.Core.Entities.Players;
using MegaCrit.Sts2.Core.Models;
using MegaCrit.Sts2.Core.Runs;

namespace SurpriseRaven.Hooks.Raven;

// Seats are indexed by the run roster, including temporarily disconnected players.
internal sealed partial class RavenCampPartyHooks : Node2D
{
    private readonly IRunState _run;
    private readonly RavenCampSeatVisualHooks?[] _seats = new RavenCampSeatVisualHooks?[4];
    private static readonly int[] DrawOrder = [2, 3, 0, 1];
    private SceneTree? _tree;
    private bool _scheduled;

    internal RavenCampPartyHooks(IRunState run)
    {
        _run = run;
        Name = "RavenCampParty";
        TreeEntered += Attach;
        TreeExiting += Detach;
    }

    private void Attach()
    {
        _tree = GetTree();
        RavenSharedNetworkHooks.Changed += RequestRefresh;
        foreach (var seat in _seats)
            if (seat is not null) Subscribe(seat.Player);
        RequestRefresh();
    }

    private void Detach()
    {
        RavenSharedNetworkHooks.Changed -= RequestRefresh;
        if (_scheduled && _tree is not null) _tree.ProcessFrame -= RefreshWhenReady;
        _scheduled = false;
        _tree = null;
        foreach (var seat in _seats)
            if (seat is not null) Unsubscribe(seat.Player);
    }

    private void RequestRefresh()
    {
        if (_tree is null || _scheduled) return;
        _scheduled = true;
        _tree.ProcessFrame += RefreshWhenReady;
    }

    private void InventoryChanged(RelicModel _) => RequestRefresh();

    private void Subscribe(Player player)
    {
        player.RelicObtained += InventoryChanged;
        player.RelicRemoved += InventoryChanged;
    }

    private void Unsubscribe(Player player)
    {
        player.RelicObtained -= InventoryChanged;
        player.RelicRemoved -= InventoryChanged;
    }

    private void RefreshWhenReady()
    {
        // AfterObtained initializes saved appearances. Never take a snapshot halfway through it.
        if (_tree is null || RavenAcquisitionHooks.HasPendingSharedAcquisition) return;
        _tree.ProcessFrame -= RefreshWhenReady;
        _scheduled = false;
        int count = Math.Min(_seats.Length, _run.Players.Count);
        for (int slot = 0; slot < _seats.Length; slot++)
        {
            var player = slot < count ? _run.Players[slot] : null;
            var seat = _seats[slot];
            if (!ReferenceEquals(seat?.Player, player))
            {
                if (seat is not null)
                {
                    Unsubscribe(seat.Player);
                    RemoveChild(seat);
                    seat.QueueFree();
                }
                _seats[slot] = seat = null;
                if (player is not null)
                {
                    _seats[slot] = seat = new RavenCampSeatVisualHooks(player, slot, count);
                    AddChild(seat);
                    Subscribe(player);
                }
            }
            seat?.SyncPets(count);
        }

        // Keep all character/pet art behind the altar, even in the front row.
        int drawIndex = 0;
        foreach (var slot in DrawOrder)
        {
            if (_seats[slot] is not { } seat) continue;
            if (seat.GetIndex() != drawIndex) MoveChild(seat, drawIndex);
            drawIndex++;
        }
    }
}
