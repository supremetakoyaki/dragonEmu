using DragonEmu.Domain;
using DragonEmu.Game.Furniture;
using DragonEmu.Game.Rooms;

namespace DragonEmu.Protocol.Messages.Incoming.UserDefinedRoomEvents;

public sealed class UpdateActionMessageComposer : IMessageComposer
{
    private readonly IRoomManager _roomManager;
    private readonly WiredService _wired;
    private WiredSave _save;

    public UpdateActionMessageComposer(IRoomManager roomManager, WiredService wired)
    {
        _roomManager = roomManager;
        _wired = wired;
    }

    public void Parse(ClientPacket packet)
    {
        _save = WiredSave.Read(packet, withDelay: true);
    }

    public ValueTask HandleAsync(IGameSession session, CancellationToken cancellationToken) =>
        _save.HandleAsync(session, _roomManager, _wired, WiredKind.Effect, cancellationToken);
}
