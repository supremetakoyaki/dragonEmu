using System.Collections.Concurrent;
using DragonEmu.Domain;
using DragonEmu.Game.Furniture;
using DragonEmu.Game.Rooms;
using DragonEmu.Gateway;
using DragonEmu.Persistence;
using DragonEmu.Protocol.Messages;
using DragonEmu.Protocol.Messages.Outgoing.InventoryFurni;
using DragonEmu.Protocol.Messages.Outgoing.RoomEngine;
using DragonEmu.Protocol.Messages.Outgoing.RoomFurniture;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace DragonEmu.Game.Viral;

public sealed class ViralFurniService : IHostedService
{
    public const string BallClassname = "xmas10_surprise";
    public const string PackageClassname = "xmas10_present";

    public const int UnlockedStatus = 1;

    public static readonly TimeSpan ShowDelay = TimeSpan.FromMilliseconds(10 * 500);

    private readonly IViralFurniGiftRepository _gifts;
    private readonly IUserItemRepository _userItems;
    private readonly FurnitureDefinitionCache _furniture;
    private readonly TeleportPairGrantService _grants;
    private readonly IRoomManager _roomManager;
    private readonly RoomBroadcaster _broadcaster;
    private readonly ClientSessionManager _sessions;
    private readonly ILogger<ViralFurniService> _logger;

    private readonly ConcurrentDictionary<int, Pending> _pending = new();

    public ViralFurniService(
        IViralFurniGiftRepository gifts, IUserItemRepository userItems, FurnitureDefinitionCache furniture, TeleportPairGrantService grants,
        IRoomManager roomManager, RoomBroadcaster broadcaster, ClientSessionManager sessions, ILogger<ViralFurniService> logger)
    {
        _gifts = gifts;
        _userItems = userItems;
        _furniture = furniture;
        _grants = grants;
        _roomManager = roomManager;
        _broadcaster = broadcaster;
        _sessions = sessions;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _roomManager.RoomLoaded += Watch;
        foreach (Room room in _roomManager.LoadedRooms)
        {
            Watch(room);
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        _roomManager.RoomLoaded -= Watch;
        return Task.CompletedTask;
    }

    public async Task LoadAsync(int userId, CancellationToken cancellationToken = default)
    {
        if (await _gifts.GetNextForAsync(userId, DateTime.UtcNow, cancellationToken) is { } gift)
        {
            _pending[userId] = new Pending(gift.Id, Shown: false);
        }
        else
        {
            _pending.TryRemove(userId, out _);
        }
    }

    public async Task FoundAsync(IGameSession session, UserAccount account, CancellationToken cancellationToken = default)
    {
        if (!_pending.TryGetValue(account.Id, out Pending? pending) || !pending.Shown
            || !_pending.TryRemove(new KeyValuePair<int, Pending>(account.Id, pending)))
        {
            return;
        }

        if (_furniture.GetByClassname(PackageClassname) is not { } package)
        {
            _logger.LogWarning("Viral gift {GiftId}: there's no {Classname} furniture - no package for user {UserId}.", pending.GiftId, PackageClassname, account.Id);
            return;
        }

        if (await _gifts.ReceiveAsync(account.Id, pending.GiftId, DateTime.UtcNow, cancellationToken))
        {
            IReadOnlyList<int> created = await _grants.GrantAsync(account.Id, package, extraData: null, seen: false, count: 1, cancellationToken);
            await _gifts.SetPackageAsync(account.Id, pending.GiftId, created[0], cancellationToken);
            foreach (UserItem item in await _userItems.GetByIdsAsync([.. created], cancellationToken))
            {
                session.Send(new FurniListInsertEvent(item).Compose());
            }

            _logger.LogInformation("User {UserId} found viral gift {GiftId}: package {ItemId}.", account.Id, pending.GiftId, created[0]);
        }

        await LoadAsync(account.Id, cancellationToken);
    }

    public async Task StatusAsync(IGameSession session, UserAccount account, int itemId, CancellationToken cancellationToken = default)
    {
        if (session.CurrentRoomId is not { } roomId
            || await _userItems.GetByIdAsync(itemId, cancellationToken) is not { } item || item.RoomRef != roomId || item.UserId != account.Id
            || await _gifts.GetUnopenedPackageAsync(itemId, cancellationToken) is null)
        {
            return;
        }

        session.Send(new ViralFurniStatusEvent(itemId, UnlockedStatus, shareId: string.Empty, firstClickUserName: string.Empty).Compose());
    }

    public async Task<bool> TryOpenAsync(IGameSession session, UserAccount account, Room room, UserItem item, CancellationToken cancellationToken = default)
    {
        if (await _gifts.GetUnopenedPackageAsync(item.Id, cancellationToken) is not { } package)
        {
            return false;
        }

        if (item.UserId != account.Id || package.UserId != account.Id
            || _furniture.GetById(package.FurniDefinitionId) is not { } contents
            || !await _gifts.OpenAsync(item.Id, DateTime.UtcNow, cancellationToken))
        {
            return true;
        }

        if (item.WallPosition is null)
        {
            room.RemoveFloorItem(item.Id);
            _broadcaster.Broadcast(room, new ObjectRemoveMessageEvent(item.Id).Compose());
        }
        else
        {
            room.RemoveWallItem(item.Id);
            _broadcaster.Broadcast(room, new ItemRemoveMessageEvent(item.Id).Compose());
        }

        await _userItems.DeleteAsync(item.Id, item.UserId, cancellationToken);

        IReadOnlyList<int> created = await _grants.GrantAsync(account.Id, contents, extraData: null, seen: false, count: 1, cancellationToken);
        foreach (UserItem newItem in await _userItems.GetByIdsAsync([.. created], cancellationToken))
        {
            session.Send(new FurniListInsertEvent(newItem).Compose());
        }

        _logger.LogInformation("User {UserId} opened viral gift {GiftId}: {Classname} ({Count} item(s)).",
            account.Id, package.GiftId, contents.Classname, created.Count);
        return true;
    }

    private void Watch(Room room)
    {
        room.UserEntered -= OnUserEntered;
        room.UserEntered += OnUserEntered;
    }

    private void OnUserEntered(Room room, RoomActor actor)
    {
        if (_pending.ContainsKey(actor.AccountId))
        {
            _ = ShowLaterAsync(room.Data.Id, actor.AccountId, actor.SessionId);
        }
    }

    private async Task ShowLaterAsync(int roomId, int userId, long sessionId)
    {
        try
        {
            await Task.Delay(ShowDelay);
            if (!_sessions.TryGet(sessionId, out ClientSession? session) || session!.AuthenticatedUser?.Id != userId
                || session.CurrentRoomId != roomId || !_pending.TryGetValue(userId, out Pending? pending)
                || _furniture.GetByClassname(BallClassname) is not { } ball)
            {
                return;
            }

            _pending.TryUpdate(userId, pending with { Shown = true }, pending);
            session.EnqueueSend(new ViralTeaserActiveMessageEvent(ball.RefFurnidata).Compose());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Showing the viral gift's ball in room {RoomId} to user {UserId} failed.", roomId, userId);
        }
    }

    private sealed record Pending(int GiftId, bool Shown);
}
