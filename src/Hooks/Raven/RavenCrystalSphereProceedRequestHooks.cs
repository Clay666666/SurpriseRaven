using MegaCrit.Sts2.Core.Nodes.Events.Custom.CrystalSphere;
using MegaCrit.Sts2.Core.Nodes.Screens.Overlays;

namespace SurpriseRaven.Hooks.Raven;

internal sealed class RavenCrystalSphereProceedRequest
{
    private sealed record Request(NCrystalSphereScreen Screen, object Run, string Room, Action? Proceed);
    private Request? _request;

    internal bool IsPending => _request?.Proceed is not null;
    internal bool Matches(NCrystalSphereScreen screen, object run, string room) =>
        _request is { } request && ReferenceEquals(request.Screen, screen)
        && ReferenceEquals(request.Run, run) && request.Room == room;

    internal bool TryDefer(NCrystalSphereScreen screen, object run, string room, Action proceed)
    {
        if (Matches(screen, run, room)) return false;
        _request = new(screen, run, room, proceed);
        return true;
    }

    internal bool TryResume(object? run, string? room, Func<NCrystalSphereScreen, bool> isLive,
        IOverlayScreen? top, bool canResume)
    {
        if (_request is not { } request) return false;
        if (!ReferenceEquals(request.Run, run) || request.Room != room || !isLive(request.Screen))
        {
            Reset();
            return false;
        }
        if (!canResume || !ReferenceEquals(top, request.Screen) || request.Proceed is not { } proceed) return false;
        // A native callback can synchronously invoke another patched method. Consume first.
        _request = request with { Proceed = null };
        proceed();
        return true;
    }

    internal void Reset() => _request = null;
}
