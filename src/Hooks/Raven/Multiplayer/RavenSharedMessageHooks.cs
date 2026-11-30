using System.Text.Json;
using MegaCrit.Sts2.Core.Logging;
using MegaCrit.Sts2.Core.Multiplayer.Serialization;
using MegaCrit.Sts2.Core.Multiplayer.Transport;

namespace SurpriseRaven.Hooks.Raven;

internal enum RavenSharedPacket { Hello, Snapshot, Action, Answer, Ready, Applied, PickupFence }

// The game discovers INetMessage implementations in loaded gameplay mods.
internal struct RavenSharedMessageHooks : INetMessage
{
    internal RavenSharedPacket Kind;
    internal string Epoch, Token, Body;
    internal long Serial;
    internal bool Flag;

    public bool ShouldBroadcast => false;
    public bool ShouldBuffer => true;
    public NetTransferMode Mode => NetTransferMode.Reliable;
    public LogLevel LogLevel => LogLevel.Debug;

    public void Serialize(PacketWriter writer)
    {
        writer.WriteByte((byte)Kind);
        writer.WriteString(Epoch ?? "");
        writer.WriteString(Token ?? "");
        writer.WriteLong(Serial);
        writer.WriteBool(Flag);
        writer.WriteString(Body ?? "");
    }

    public void Deserialize(PacketReader reader)
    {
        Kind = (RavenSharedPacket)reader.ReadByte();
        Epoch = reader.ReadString();
        Token = reader.ReadString();
        Serial = reader.ReadLong();
        Flag = reader.ReadBool();
        Body = reader.ReadString();
    }
}

internal sealed record RavenSharedSnapshot(RavenSharedState State, Dictionary<ulong,long> Pickups,
    List<RavenSharedCommand> Missed, Dictionary<long,string> CompletedFingerprints, long ConfirmedPickup);

internal static class RavenSharedWireHooks
{
    private static readonly JsonSerializerOptions Options = new() { IncludeFields = true };
    internal static string Encode<T>(T value) => JsonSerializer.Serialize(value, Options);
    internal static T Decode<T>(string body) => JsonSerializer.Deserialize<T>(body, Options)
        ?? throw new JsonException("Empty shared lamp packet.");
}
