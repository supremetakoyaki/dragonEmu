using DragonEmu.Domain;
using DragonEmu.Persistence;
using DragonEmu.Protocol.Messages.Outgoing.Notifications;

namespace DragonEmu.Protocol.Messages.Incoming.Users;

public sealed class GetMOTDMessageComposer : IMessageComposer
{
    private readonly IMessageOfTheDayRepository _messages;

    public GetMOTDMessageComposer(IMessageOfTheDayRepository messages)
    {
        _messages = messages;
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

        IReadOnlyList<LocalizedText> messages = await _messages.GetActiveAsync(DateTime.UtcNow, cancellationToken);
        session.Send(new MOTDNotificationEvent(messages.Select(message => message.For(session.Language)).ToList()).Compose());
    }
}
