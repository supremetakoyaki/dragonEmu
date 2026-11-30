using DragonEmu.Domain;
using DragonEmu.Game.Rooms;
using DragonEmu.Persistence;
using DragonEmu.Protocol.Messages.Outgoing.Navigator;

namespace DragonEmu.Protocol.Messages.Incoming.Navigator;

public sealed class GetOfficialRoomsMessageComposer : IMessageComposer
{
    private readonly PublicRoomCache _publicRooms;
    private readonly IRoomManager _roomManager;
    private readonly IPrivateRoomRepository _privateRooms;

    public GetOfficialRoomsMessageComposer(PublicRoomCache publicRooms, IRoomManager roomManager, IPrivateRoomRepository privateRooms)
    {
        _privateRooms = privateRooms;
        _publicRooms = publicRooms;
        _roomManager = roomManager;
    }

    public void Parse(ClientPacket packet)
    {
    }

    public async ValueTask HandleAsync(IGameSession session, CancellationToken cancellationToken)
    {
        if (session.AuthenticatedUser is null)
        {
            return;
        }

        IReadOnlyList<NavigatorPublicRoom> rooms = _publicRooms.Rooms.Where(r => r.Visible).ToList();
        int[] guestRoomIds = rooms.Where(r => r.IsGuestRoom).Select(r => r.RoomId).Distinct().ToArray();
        IReadOnlyList<PrivateRoomSummary> guestRooms = await _privateRooms.GetByIdsAsync(guestRoomIds, cancellationToken);
        session.Send(new OfficialRoomsEvent(
            rooms, _publicRooms.Categories, _roomManager, session.Language, guestRooms.ToDictionary(room => room.Id)).Compose());
    }
}
