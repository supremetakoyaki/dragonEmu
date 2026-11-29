using DragonEmu.Domain;
using DragonEmu.Game.Rooms;

namespace DragonEmu.Protocol.Messages.Incoming.UserDefinedRoomEvents;

internal static class WiredRoom
{
    public static bool TryGet(IGameSession session, IRoomManager roomManager, out UserAccount account, out Room room)
    {
        account = session.AuthenticatedUser!;
        room = null!;
        if (session.AuthenticatedUser is null || session.CurrentRoomId is not { } roomId || !roomManager.TryGetLoadedRoom(roomId, out Room? loaded))
        {
            return false;
        }

        room = loaded!;
        return true;
    }
}
