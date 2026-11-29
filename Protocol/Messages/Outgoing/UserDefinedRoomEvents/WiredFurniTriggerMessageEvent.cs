namespace DragonEmu.Protocol.Messages.Outgoing.UserDefinedRoomEvents;

public sealed class WiredFurniTriggerMessageEvent : IMessageEvent
{
    private readonly WiredDefinition _definition;
    private readonly int _code;
    private readonly IReadOnlyList<int> _conflictingEffects;

    public WiredFurniTriggerMessageEvent(WiredDefinition definition, int code, IReadOnlyList<int> conflictingEffects)
    {
        _definition = definition;
        _code = code;
        _conflictingEffects = conflictingEffects;
    }

    public ServerPacket Compose()
    {
        var packet = new ServerPacket(OutgoingOpcodes.UserDefinedRoomEvents.WiredFurniTriggerEvent);
        _definition.AppendTo(packet);
        packet.AppendInt32(_code);
        packet.AppendInt32(_conflictingEffects.Count);
        foreach (int furnidataId in _conflictingEffects)
        {
            packet.AppendInt32(furnidataId);
        }

        return packet;
    }
}
