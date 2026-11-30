namespace DragonEmu.Game.Settings;

public static class MessageKeys
{
    public const string NotInRoom = "not_in_room";
    public const string UserNotFound = "user_not_found";
    public const string UserNotOnline = "user_not_online";
    public const string ActionTooFast = "action_too_fast";
    public const string UsageAlert = "usage_alert";
    public const string UsageRoomalert = "usage_roomalert";
    public const string UsageBan = "usage_ban";
    public const string UsageSuperban = "usage_superban";
    public const string UsageMute = "usage_mute";
    public const string UsageUnmute = "usage_unmute";
    public const string UsageRoommute = "usage_roommute";
    public const string UsageKick = "usage_kick";
    public const string UsageSoftkick = "usage_softkick";
    public const string UsageGivebadge = "usage_givebadge";
    public const string UsageGiveCurrency = "usage_give_currency";
    public const string UsageFx = "usage_fx";
    public const string UsageHanditem = "usage_handitem";
    public const string UsageRollerSpeed = "usage_roller_speed";
    public const string UsageMotto = "usage_motto";
    public const string UsageStartVote = "usage_start_vote";
    public const string UsageTeleport = "usage_teleport";
    public const string AlertSent = "alert_sent";
    public const string BadgeAlreadyOwned = "badge_already_owned";
    public const string BadgeGiven = "badge_given";
    public const string CurrencyGiven = "currency_given";
    public const string PickallOwnerOnly = "pickall_owner_only";
    public const string RollerSpeedNoRights = "roller_speed_no_rights";
    public const string RollerSpeedCurrent = "roller_speed_current";
    public const string RollerIntervalOne = "roller_interval_one";
    public const string RollerIntervalMany = "roller_interval_many";
    public const string RollerSpeedSet = "roller_speed_set";
    public const string MottoTooFast = "motto_too_fast";
    public const string BotsReloaded = "bots_reloaded";
    public const string PublicRoomsReloaded = "public_rooms_reloaded";
    public const string KickNotAllowed = "kick_not_allowed";
    public const string SoftkickNotAllowed = "softkick_not_allowed";
    public const string KickNotHere = "kick_not_here";
    public const string KickCantBeKicked = "kick_cant_be_kicked";
    public const string TeleportStatusOn = "teleport_status_on";
    public const string TeleportStatusOff = "teleport_status_off";
    public const string TeleportOff = "teleport_off";
    public const string TeleportOn = "teleport_on";
    public const string TeleportBadHeight = "teleport_bad_height";
    public const string TeleportHeightAt = "teleport_height_at";
    public const string TeleportHeightAnywhere = "teleport_height_anywhere";
    public const string BanApplied = "ban_applied";
    public const string SuperbanApplied = "superban_applied";
    public const string BanLengthPermanent = "ban_length_permanent";
    public const string BanLengthFor = "ban_length_for";
    public const string MuteApplied = "mute_applied";
    public const string UnmuteApplied = "unmute_applied";
    public const string NotMuted = "not_muted";
    public const string RoomMuteApplied = "room_mute_applied";
    public const string RoomUnmuteApplied = "room_unmute_applied";
    public const string RoomNotMuted = "room_not_muted";
    public const string YouAreMuted = "you_are_muted";
    public const string RankRefusalLowerOnly = "rank_refusal_lower_only";
    public const string RankRefusalYourself = "rank_refusal_yourself";
    public const string RankRefusalSelf = "rank_refusal_self";
    public const string NoSuchUser = "no_such_user";
    public const string NoMessage = "no_message";
    public const string UserNotInRoom = "user_not_in_room";
    public const string ChooseBanLength = "choose_ban_length";
    public const string RoomNameInappropriate = "room_name_inappropriate";
    public const string LoggedInElsewhere = "logged_in_elsewhere";
    public const string MessengerTooFast = "messenger_too_fast";
    public const string MoodLightOnePerRoom = "mood_light_one_per_room";
    public const string FurniCommandTip = "furni_command_tip";
    public const string TradeNothingExchanged = "trade_nothing_exchanged";
    public const string PurchasesOffShutdown = "purchases_off_shutdown";
    public const string NameChangesUsed = "name_changes_used";
    public const string NameChangesUnlimited = "name_changes_unlimited";
    public const string NameChangeEveryHour = "name_change_every_hour";
    public const string NameChangeEveryDays = "name_change_every_days";
    public const string NameChangeSummary = "name_change_summary";
    public const string NameChangeWait = "name_change_wait";
    public const string DurationOneMinute = "duration_one_minute";
    public const string DurationMinutes = "duration_minutes";
    public const string DurationOneHour = "duration_one_hour";
    public const string DurationHours = "duration_hours";
    public const string DurationOneDay = "duration_one_day";
    public const string DurationDays = "duration_days";
    public const string VoteAlreadyGoing = "vote_already_going";
    public const string VoteJustEnded = "vote_just_ended";
    public const string VoteStartCooldown = "vote_start_cooldown";
    public const string VoteNone = "vote_none";
    public const string ShutdownConfirmPrompt = "shutdown_confirm_prompt";
    public const string ShutdownBadTime = "shutdown_bad_time";
    public const string ShutdownAlready = "shutdown_already";

    public const string ChatFlood = "chat_flood";

    public const string MarketplaceSearchPlaceholder = "marketplace_search_placeholder";

    public const string VerbBan = "verb_ban";
    public const string VerbMute = "verb_mute";
    public const string VerbKick = "verb_kick";
    public const string VerbCaution = "verb_caution";

    public const string CurrencyCredits = "currency_credits";
    public const string CurrencyPixels = "currency_pixels";
    public const string CurrencySnowflakes = "currency_snowflakes";

    public const string InfobusClosed = "infobus_closed";

    public const string PositionRotation = "position_rotation";
    public const string PositionRoomId = "position_room_id";
    public const string PositionRoomName = "position_room_name";
    public const string PositionRoomModel = "position_room_model";
    public const string InfoUsersOnline = "info_users_online";
    public const string InfoRoomsLoaded = "info_rooms_loaded";

    public static readonly IReadOnlyList<string> All =
        [.. typeof(MessageKeys).GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .Select(field => (string)field.GetRawConstantValue()!)];
}
