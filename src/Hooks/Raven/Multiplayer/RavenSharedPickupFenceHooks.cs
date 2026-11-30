namespace SurpriseRaven.Hooks.Raven;

// A client may see native Obtain before or after the authoritative copy. Do not compare
// lifetime counters across processes: ask for the room snapshot after local delivery finishes.
internal sealed class RavenSharedPickupFenceHooks
{
    private long _observed, _sent, _confirmed;
    private string _room = "";

    internal void Observe(string room) { _room = room; _observed++; }
    internal bool Blocks(string room) => _observed > _confirmed && _room == room;
    internal long TakeRequest(string room)
    {
        if (!Blocks(room) || _sent == _observed) return 0;
        return _sent = _observed;
    }
    internal void Confirm(long serial)
    {
        if (serial > _confirmed && serial <= _sent) _confirmed = serial;
    }
}
