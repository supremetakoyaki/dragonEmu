using DragonEmu.Game.Viral;

namespace DragonEmu.Protocol.Messages.Incoming.RoomFurniture;

public sealed class ViralFurniStatusMessageComposer : IMessageComposer
{
    private readonly ViralFurniService _viral;
    private int _itemId;

    public ViralFurniStatusMessageComposer(ViralFurniService viral)
    {
        _viral = viral;
    }

    public void Parse(ClientPacket packet)
    {
        _itemId = packet.PopInt32();
    }

    public async ValueTask HandleAsync(IGameSession session, CancellationToken cancellationToken)
    {
        if (session.AuthenticatedUser is { } account)
        {
            await _viral.StatusAsync(session, account, _itemId, cancellationToken);
        }
    }
}
