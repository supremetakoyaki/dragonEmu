namespace DragonEmu.Protocol.Messages.Outgoing.UserDefinedRoomEvents;

public sealed class WiredFurniActionMessageEvent : IMessageEvent
{
    private readonly WiredDefinition _definition;
    private readonly int _code;
    private readonly IReadOnlyList<int> _conflictingTriggers;

    public WiredFurniActionMessageEvent(WiredDefinition definition, int code, IReadOnlyList<int> conflictingTriggers)
    {
        _definition = definition;
        _code = code;
        _conflictingTriggers = conflictingTriggers;
    }

    public ServerPacket Compose()
    {
        var packet = new ServerPacket(OutgoingOpcodes.UserDefinedRoomEvents.WiredFurniActionEvent);
        _definition.AppendTo(packet);
        packet.AppendInt32(_code);
        packet.AppendInt32(_definition.Settings.Delay);
        packet.AppendInt32(_conflictingTriggers.Count);
        foreach (int furnidataId in _conflictingTriggers)
        {
            packet.AppendInt32(furnidataId);
        }

        return packet;
    }
}
