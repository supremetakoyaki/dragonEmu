using DragonEmu.Domain;
using DragonEmu.Game.Furniture;
using DragonEmu.Game.Rooms;

namespace DragonEmu.Protocol.Messages.Incoming.UserDefinedRoomEvents;

internal readonly record struct WiredSave(int ItemId, IReadOnlyList<int> Ints, string Text, IReadOnlyList<int> Furni, int Delay)
{
    private const int MaxInts = 8;
    private const int MaxFurni = 20;

    public static WiredSave Read(ClientPacket packet, bool withDelay)
    {
        int itemId = packet.PopInt32();
        IReadOnlyList<int> ints = packet.PopInt32List(MaxInts);
        string text = packet.PopString();
        IReadOnlyList<int> furni = packet.PopInt32List(MaxFurni);
        int delay = withDelay ? packet.PopInt32() : 0;
        return new WiredSave(itemId, ints, text, furni, delay);
    }

    public async ValueTask HandleAsync(IGameSession session, IRoomManager roomManager, WiredService wired, WiredKind kind, CancellationToken cancellationToken)
    {
        if (WiredRoom.TryGet(session, roomManager, out UserAccount account, out Room room))
        {
            await wired.SaveAsync(session, account, room, kind, ItemId, Ints, Text ?? string.Empty, Furni ?? [], Delay, cancellationToken);
        }
    }
}
