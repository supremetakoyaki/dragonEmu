using DragonEmu.Domain;
using DragonEmu.Game.Fuses;
using DragonEmu.Game.Rooms;
using DragonEmu.Persistence;
using DragonEmu.Protocol.Messages.Outgoing.Navigator;

namespace DragonEmu.Protocol.Messages.Incoming.Navigator;

public sealed class ToggleStaffPickMessageComposer : IMessageComposer
{
    private readonly IPrivateRoomRepository _privateRooms;
    private readonly IRoomManager _roomManager;
    private readonly FuseService _fuses;
    private readonly StaffPickService _staffPicks;

    private int _roomId;
    private bool _picked;

    public ToggleStaffPickMessageComposer(
        IPrivateRoomRepository privateRooms, IRoomManager roomManager, FuseService fuses, StaffPickService staffPicks)
    {
        _privateRooms = privateRooms;
        _roomManager = roomManager;
        _fuses = fuses;
        _staffPicks = staffPicks;
    }

    public void Parse(ClientPacket packet)
    {
        _roomId = packet.PopInt32();
        _picked = packet.PopBoolean();
    }

    public async ValueTask HandleAsync(IGameSession session, CancellationToken cancellationToken)
    {
        if (session.AuthenticatedUser is not { } account
            || !await _fuses.HoldsAsync(account, StaffPickService.PickFuse, cancellationToken: cancellationToken)
            || await _privateRooms.GetByIdAsync(_roomId, cancellationToken) is not { } room)
        {
            return;
        }

        bool picked = await _staffPicks.SetPickedAsync(room, !_picked, account.Id, cancellationToken);
        session.Send(new GetGuestRoomResultEvent(false, room, _roomManager.GetLiveUserCount(_roomId), false, picked).Compose());
    }
}
