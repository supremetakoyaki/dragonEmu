namespace DragonEmu.Protocol.Messages.Outgoing.UserDefinedRoomEvents;

public sealed class WiredFurniConditionMessageEvent : IMessageEvent
{
    private readonly WiredDefinition _definition;
    private readonly int _code;

    public WiredFurniConditionMessageEvent(WiredDefinition definition, int code)
    {
        _definition = definition;
        _code = code;
    }

    public ServerPacket Compose()
    {
        var packet = new ServerPacket(OutgoingOpcodes.UserDefinedRoomEvents.WiredFurniConditionEvent);
        _definition.AppendTo(packet);
        packet.AppendInt32(_code);
        return packet;
    }
}
