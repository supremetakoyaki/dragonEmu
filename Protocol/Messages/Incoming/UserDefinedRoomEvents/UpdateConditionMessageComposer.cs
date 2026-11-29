using DragonEmu.Domain;
using DragonEmu.Game.Furniture;
using DragonEmu.Game.Rooms;

namespace DragonEmu.Protocol.Messages.Incoming.UserDefinedRoomEvents;

public sealed class UpdateConditionMessageComposer : IMessageComposer
{
    private readonly IRoomManager _roomManager;
    private readonly WiredService _wired;
    private WiredSave _save;

    public UpdateConditionMessageComposer(IRoomManager roomManager, WiredService wired)
    {
        _roomManager = roomManager;
        _wired = wired;
    }

    public void Parse(ClientPacket packet)
    {
        _save = WiredSave.Read(packet, withDelay: false);
    }

    public ValueTask HandleAsync(IGameSession session, CancellationToken cancellationToken) =>
        _save.HandleAsync(session, _roomManager, _wired, WiredKind.Condition, cancellationToken);
}
