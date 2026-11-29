namespace DragonEmu.Protocol.Messages.Outgoing.UserDefinedRoomEvents;

public sealed class WiredOpenMessageEvent : IMessageEvent
{
    private readonly int _itemId;

    public WiredOpenMessageEvent(int itemId)
    {
        _itemId = itemId;
    }

    public ServerPacket Compose()
    {
        var packet = new ServerPacket(OutgoingOpcodes.UserDefinedRoomEvents.OpenEvent);
        packet.AppendInt32(_itemId);
        return packet;
    }
}
