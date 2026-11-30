using DragonEmu.Game.Viral;

namespace DragonEmu.Protocol.Messages.Incoming.RoomEngine;

public sealed class ViralTeaserFoundMessageComposer : IMessageComposer
{
    private readonly ViralFurniService _viral;

    public ViralTeaserFoundMessageComposer(ViralFurniService viral)
    {
        _viral = viral;
    }

    public void Parse(ClientPacket packet)
    {
    }

    public async ValueTask HandleAsync(IGameSession session, CancellationToken cancellationToken)
    {
        if (session.AuthenticatedUser is { } account)
        {
            await _viral.FoundAsync(session, account, cancellationToken);
        }
    }
}
