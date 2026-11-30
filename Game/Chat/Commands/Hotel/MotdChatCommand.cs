using DragonEmu.Gateway;
using DragonEmu.Protocol.Messages;
using DragonEmu.Protocol.Messages.Outgoing.Notifications;

namespace DragonEmu.Game.Chat.Commands;

public sealed class MotdChatCommand : IChatCommand
{
    private readonly ClientSessionManager _sessionManager;

    public MotdChatCommand(ClientSessionManager sessionManager)
    {
        _sessionManager = sessionManager;
    }

    public string Name => "motd";

    public string RequiredFuse => "fuse_administrator_access";

    public ValueTask ExecuteAsync(IGameSession session, string[] args, CancellationToken cancellationToken)
    {
        if (args.Length == 0)
        {
            return ValueTask.CompletedTask;
        }

        string message = string.Join(' ', args);
        _sessionManager.BroadcastToAll(new MOTDNotificationEvent([message]).Compose().ToArray());
        return ValueTask.CompletedTask;
    }
}
