using DragonEmu.Domain;
using DragonEmu.Game.Furniture;
using DragonEmu.Game.Rooms;

namespace DragonEmu.Protocol.Messages.Incoming.UserDefinedRoomEvents;

public sealed class ApplySnapshotMessageComposer : IMessageComposer
{
    private readonly IRoomManager _roomManager;
    private readonly WiredService _wired;
    private int _itemId;

    public ApplySnapshotMessageComposer(IRoomManager roomManager, WiredService wired)
    {
        _roomManager = roomManager;
        _wired = wired;
    }

    public void Parse(ClientPacket packet)
    {
        _itemId = packet.PopInt32();
    }

    public async ValueTask HandleAsync(IGameSession session, CancellationToken cancellationToken)
    {
        if (WiredRoom.TryGet(session, _roomManager, out UserAccount account, out Room room))
        {
            await _wired.ApplySnapshotAsync(account, room, _itemId, cancellationToken);
        }
    }
}
