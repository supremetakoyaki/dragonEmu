using DragonEmu.Domain;
using DragonEmu.Game.Achievements;
using DragonEmu.Game.Settings;
using DragonEmu.Persistence;
using Microsoft.Extensions.Logging;

namespace DragonEmu.Game.Rooms;

public sealed class StaffPickService
{
    public const string PickFuse = "select_staff_picked_rooms_in_client";

    public const string PickedRoomsAchievement = "ACH_Spr";

    private readonly PublicRoomCache _publicRooms;
    private readonly INavigatorPublicRoomRepository _listing;
    private readonly GameSettingsCache _gameSettings;
    private readonly AchievementService _achievements;
    private readonly ILogger<StaffPickService> _logger;

    private readonly SemaphoreSlim _turn = new(1, 1);

    public StaffPickService(
        PublicRoomCache publicRooms, INavigatorPublicRoomRepository listing, GameSettingsCache gameSettings, AchievementService achievements,
        ILogger<StaffPickService> logger)
    {
        _publicRooms = publicRooms;
        _listing = listing;
        _gameSettings = gameSettings;
        _achievements = achievements;
        _logger = logger;
    }

    public bool IsPicked(int roomId) =>
        _gameSettings.Current.NavigatorStaffPicksCategoryRef is int folder
        && _publicRooms.Rooms.Any(entry => entry.RoomId == roomId && entry.CategoryRef == folder && entry.Visible);

    public async Task<bool> SetPickedAsync(PrivateRoomSummary room, bool picked, int pickedBy, CancellationToken cancellationToken = default)
    {
        if (_gameSettings.Current.NavigatorStaffPicksCategoryRef is not int folder || room.OwnerId is not int ownerId)
        {
            return IsPicked(room.Id);
        }

        bool firstTime = false;
        await _turn.WaitAsync(cancellationToken);
        try
        {
            if (IsPicked(room.Id) == picked)
            {
                return picked;
            }

            if (picked)
            {
                firstTime = await _listing.PickAsync(room.Id, folder, cancellationToken);
            }
            else
            {
                await _listing.UnpickAsync(room.Id, folder, cancellationToken);
            }

            await _publicRooms.ReloadAsync(cancellationToken);
            _logger.LogInformation("User {UserId} {Change} room {RoomId} ({Label}) as a staff pick.",
                pickedBy, picked ? "picked" : "unpicked", room.Id, room.Label);
        }
        finally
        {
            _turn.Release();
        }

        if (firstTime)
        {
            await _achievements.IncrementAsync(ownerId, PickedRoomsAchievement, cancellationToken: cancellationToken);
        }

        return picked;
    }
}
