using DragonEmu.Domain;

namespace DragonEmu.Protocol.Messages.Outgoing.UserDefinedRoomEvents;

public sealed record WiredDefinition(int ItemId, int FurnidataId, WiredSettings Settings)
{
    public void AppendTo(ServerPacket packet)
    {
        packet.AppendInt32(WiredRules.FurniLimit);
        packet.AppendInt32(Settings.Furni.Count);
        foreach (int furniId in Settings.Furni)
        {
            packet.AppendInt32(furniId);
        }

        packet.AppendInt32(FurnidataId);
        packet.AppendInt32(ItemId);
        packet.AppendString(Settings.Text);
        packet.AppendInt32(Settings.Ints.Count);
        foreach (int value in Settings.Ints)
        {
            packet.AppendInt32(value);
        }
    }
}
