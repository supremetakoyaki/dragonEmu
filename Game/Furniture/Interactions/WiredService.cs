using System.Runtime.CompilerServices;
using DragonEmu.Domain;
using DragonEmu.Game.Chat;
using DragonEmu.Game.Rooms;
using DragonEmu.Gateway;
using DragonEmu.Persistence;
using DragonEmu.Protocol.Messages;
using DragonEmu.Protocol.Messages.Outgoing.RoomChat;
using DragonEmu.Protocol.Messages.Outgoing.RoomEngine;
using DragonEmu.Protocol.Messages.Outgoing.UserDefinedRoomEvents;
using Microsoft.Extensions.Logging;

namespace DragonEmu.Game.Furniture;

public sealed class WiredService
{
    private readonly RoomBroadcaster _broadcaster;
    private readonly IUserItemRepository _userItems;
    private readonly IWiredRepository _wired;
    private readonly RoomRightsService _rights;
    private readonly FurnitureStateService _furnitureState;
    private readonly GateService _gates;
    private readonly ClientSessionManager _sessions;
    private readonly ProfanityFilterCache _profanity;
    private readonly ILogger<WiredService> _logger;
    private readonly PerRoomLock _roomLock = new();

    private readonly ConditionalWeakTable<Room, StrongBox<int>> _backlog = new();

    public WiredService(RoomBroadcaster broadcaster, IUserItemRepository userItems, IWiredRepository wired, RoomRightsService rights,
        FurnitureStateService furnitureState, GateService gates, ClientSessionManager sessions, ProfanityFilterCache profanity, ILogger<WiredService> logger)
    {
        _broadcaster = broadcaster;
        _userItems = userItems;
        _wired = wired;
        _rights = rights;
        _furnitureState = furnitureState;
        _gates = gates;
        _sessions = sessions;
        _profanity = profanity;
        _logger = logger;
    }

    public async Task PlacedAsync(Room room, int itemId, string? state, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<int, WiredSettings> saved = await _wired.GetAsync([itemId], cancellationToken);
        room.AddWiredBox(itemId, saved.GetValueOrDefault(itemId) ?? WiredSettings.Empty, state);
    }

    public async Task UseBoxAsync(IGameSession session, UserAccount account, Room room, RoomFloorItem box, CancellationToken cancellationToken)
    {
        Show(room, room.ClickWired(box.Id));
        if (box.WiredKind != WiredKind.Addon && await _rights.CanToggleFurnitureAsync(account, room.Data, cancellationToken))
        {
            session.Send(new WiredOpenMessageEvent(box.Id).Compose());
        }
    }

    public async Task SendEditorAsync(IGameSession session, UserAccount account, Room room, int itemId, CancellationToken cancellationToken)
    {
        if (room.GetFloorItem(itemId) is not { WiredKind: { } kind and not WiredKind.Addon } item || room.WiredBoxOf(itemId) is not { } box
            || !await _rights.CanToggleFurnitureAsync(account, room.Data, cancellationToken))
        {
            return;
        }

        WiredSettings settings = box.Settings;
        await _roomLock.RunAsync(room, async () =>
        {
            settings = room.WiredBoxOf(itemId)?.Settings ?? settings;
            int[] here = settings.Furni.Where(id => room.GetFloorItem(id) is not null).ToArray();
            if (here.Length != settings.Furni.Count)
            {
                settings = settings with
                {
                    Furni = here,
                    Snapshot = settings.Snapshot.Where(entry => here.Contains(entry.Key)).ToDictionary(entry => entry.Key, entry => entry.Value),
                };
                room.SetWiredSettings(itemId, settings);
                await _wired.SaveAsync(itemId, settings, cancellationToken);
            }
        }, cancellationToken);

        var definition = new WiredDefinition(itemId, item.RefFurnidata, settings);
        IReadOnlyList<WiredBoxView> stack = room.WiredBoxesWith(itemId);
        IMessageEvent editor = kind switch
        {
            WiredKind.Trigger => new WiredFurniTriggerMessageEvent(definition, box.Code, WiredRules.HasUser((WiredTrigger)box.Code)
                ? []
                : FurnidataIds(room, stack.Where(other => other.Kind == WiredKind.Effect && WiredRules.NeedsUser((WiredEffect)other.Code)))),
            WiredKind.Effect => new WiredFurniActionMessageEvent(definition, box.Code, WiredRules.NeedsUser((WiredEffect)box.Code)
                ? FurnidataIds(room, stack.Where(other => other.Kind == WiredKind.Trigger && !WiredRules.HasUser((WiredTrigger)other.Code)))
                : []),
            _ => new WiredFurniConditionMessageEvent(definition, box.Code),
        };
        session.Send(editor.Compose());
    }

    private static List<int> FurnidataIds(Room room, IEnumerable<WiredBoxView> boxes) =>
        boxes.Select(other => room.GetFloorItem(other.ItemId)?.RefFurnidata ?? 0).Where(id => id > 0).Distinct().ToList();

    public async Task SaveAsync(IGameSession session, UserAccount account, Room room, WiredKind kind, int itemId, IReadOnlyList<int> ints, string text,
        IReadOnlyList<int> furni, int delay, CancellationToken cancellationToken)
    {
        if (room.WiredBoxOf(itemId) is not { } box || box.Kind != kind || !await _rights.CanToggleFurnitureAsync(account, room.Data, cancellationToken)
            || !room.TryEditWired(itemId))
        {
            return;
        }

        (string kept, int[] numbers, int[] picked, int keptDelay) =
            WiredRules.Clean(kind, box.Code, RoomTextSanitizer.Sanitize(text, WiredRules.MaxText * 4), ints, furni, delay);
        picked = picked.Where(id => id != itemId && room.GetFloorItem(id) is not null).ToArray();
        if (kind == WiredKind.Effect && box.Code == (int)WiredEffect.ShowMessage)
        {
            kept = _profanity.Filter(kept);
        }

        await _roomLock.RunAsync(room, async () =>
        {
            IReadOnlyDictionary<int, WiredSnapshot> snapshot = WiredRules.IsSnapshot(kind, box.Code)
                ? await SnapshotOfAsync(room, picked, cancellationToken)
                : new Dictionary<int, WiredSnapshot>();
            var settings = new WiredSettings(kept, numbers, picked, keptDelay, snapshot);
            await _wired.SaveAsync(itemId, settings, cancellationToken);
            room.SetWiredSettings(itemId, settings);
        }, cancellationToken);
    }

    public async Task ApplySnapshotAsync(UserAccount account, Room room, int itemId, CancellationToken cancellationToken)
    {
        if (room.WiredBoxOf(itemId) is not { } box || !WiredRules.IsSnapshot(box.Kind, box.Code)
            || !await _rights.CanToggleFurnitureAsync(account, room.Data, cancellationToken) || !room.TryEditWired(itemId))
        {
            return;
        }

        await _roomLock.RunAsync(room, () => MatchSnapshotAsync(room, box.Settings, cancellationToken), cancellationToken);
    }

    private async Task<IReadOnlyDictionary<int, WiredSnapshot>> SnapshotOfAsync(Room room, IReadOnlyCollection<int> furni, CancellationToken cancellationToken)
    {
        IReadOnlyDictionary<int, string?> states = await _userItems.GetExtraDataInRoomAsync(room.Id, furni, cancellationToken);
        var snapshot = new Dictionary<int, WiredSnapshot>();
        foreach (int furniId in furni)
        {
            if (room.GetFloorItem(furniId) is { } item)
            {
                snapshot[furniId] = new WiredSnapshot(WiredRules.StateOf(states.GetValueOrDefault(furniId)), item.X, item.Y, item.BaseZ, item.Rotation);
            }
        }

        return snapshot;
    }

    public async Task<bool> HearAsync(UserAccount account, Room room, RoomActor actor, string said, CancellationToken cancellationToken)
    {
        IReadOnlyList<(int TriggerId, bool RightsOnly)> triggers = room.WiredKeywordTriggers(said);
        if (triggers.Count == 0)
        {
            return false;
        }

        bool heard = false;
        bool? hasRights = null;
        foreach ((int triggerId, bool rightsOnly) in triggers)
        {
            if (rightsOnly)
            {
                hasRights ??= await _rights.CanToggleFurnitureAsync(account, room.Data, cancellationToken);
                if (!hasRights.Value)
                {
                    continue;
                }
            }

            heard = true;
            await RunSafelyAsync(room, new WiredFire(triggerId, actor.SessionId), cancellationToken);
        }

        return heard;
    }

    public async Task StateChangedAsync(Room room, RoomActor actor, RoomFloorItem item, CancellationToken cancellationToken)
    {
        foreach (int triggerId in room.WiredStateTriggersOn(item.Id))
        {
            await RunSafelyAsync(room, new WiredFire(triggerId, actor.SessionId), cancellationToken);
        }
    }

    private async Task RunSafelyAsync(Room room, WiredFire fire, CancellationToken cancellationToken)
    {
        try
        {
            await RunAsync(room, fire, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Running Wired trigger {TriggerId} in room {RoomId} failed.", fire.TriggerId, room.Id);
        }
    }

    public void HandleTick(Room room, WiredTickResult result)
    {
        foreach ((int itemId, WiredSettings settings) in result.Unsaved)
        {
            Background(_roomLock.RunAsync(room, () => _wired.SaveAsync(itemId, room.WiredBoxOf(itemId)?.Settings ?? settings), CancellationToken.None),
                "Saving a Wired box's settings failed.");
        }

        if (result.Fires.Count > 0 || result.Effects.Count > 0)
        {
            Background(RunTickAsync(room, result), "Running Wired failed.");
        }
    }

    private async Task RunTickAsync(Room room, WiredTickResult result)
    {
        foreach (WiredFire fire in result.Fires)
        {
            await RunAsync(room, fire, CancellationToken.None);
        }

        foreach (WiredDueEffect due in result.Effects)
        {
            await InTurnAsync(room, () => RunDueEffectAsync(room, due, CancellationToken.None), CancellationToken.None);
        }
    }

    private Task RunAsync(Room room, WiredFire fire, CancellationToken cancellationToken) =>
        InTurnAsync(room, () => RunStackAsync(room, fire, cancellationToken), cancellationToken);

    private async Task InTurnAsync(Room room, Func<Task> work, CancellationToken cancellationToken)
    {
        StrongBox<int> waiting = _backlog.GetValue(room, _ => new StrongBox<int>());
        if (Interlocked.Increment(ref waiting.Value) > WiredRules.MaxBacklog)
        {
            Interlocked.Decrement(ref waiting.Value);
            _logger.LogDebug("Room {RoomId}'s Wired is behind: a run was dropped.", room.Id);
            return;
        }

        try
        {
            await _roomLock.RunAsync(room, work, cancellationToken);
        }
        finally
        {
            Interlocked.Decrement(ref waiting.Value);
        }
    }

    private async Task RunStackAsync(Room room, WiredFire fire, CancellationToken cancellationToken)
    {
        if (room.WiredStackOf(fire.TriggerId) is not { Effects.Count: > 0 } stack)
        {
            return;
        }

        RoomActor? actor = fire.SessionId is { } sessionId && room.TryGetActor(sessionId, out RoomActor? found) ? found : null;
        if (WiredRules.HasUser((WiredTrigger)stack.Trigger.Code) && actor is null)
        {
            return;
        }

        if (stack.Conditions.Count > WiredRules.MaxConditionsPerStack)
        {
            return;
        }

        foreach (WiredBoxView condition in stack.Conditions)
        {
            if (!await HoldsAsync(room, condition, actor, cancellationToken))
            {
                return;
            }
        }

        List<WiredBoxView> effects = stack.Effects.Where(effect => actor is not null || !WiredRules.NeedsUser((WiredEffect)effect.Code)).ToList();
        effects = PickByAddons(room, stack, effects);
        if (effects.Count == 0)
        {
            return;
        }

        var lit = new List<int> { stack.Trigger.ItemId };
        lit.AddRange(stack.Conditions.Select(condition => condition.ItemId));
        lit.AddRange(stack.Addons.Select(addon => addon.ItemId));
        foreach (WiredBoxView effect in effects)
        {
            if (effect.Settings.Delay > 0 && WiredRules.HasDelay((WiredEffect)effect.Code))
            {
                room.ScheduleWiredEffect(effect.ItemId, actor?.SessionId, effect.Settings.Delay);
                continue;
            }

            await RunEffectAsync(room, effect, actor, cancellationToken);
            lit.Add(effect.ItemId);
        }

        Show(room, room.FlipWired(lit));
    }

    private static List<WiredBoxView> PickByAddons(Room room, WiredStack stack, List<WiredBoxView> effects)
    {
        if (effects.Count <= 1 || stack.Addons.Count == 0)
        {
            return effects;
        }

        if (stack.Addons.FirstOrDefault(addon => addon.Code == (int)WiredAddon.Unseen) is { ItemId: > 0 } unseen)
        {
            int? next = room.TakeUnseenEffect(unseen.ItemId, effects.Select(effect => effect.ItemId).ToList());
            return effects.Where(effect => effect.ItemId == next).ToList();
        }

        if (stack.Addons.Any(addon => addon.Code == (int)WiredAddon.Random))
        {
            return [effects[room.WiredRoll(effects.Count)]];
        }

        return effects;
    }

    private async Task RunDueEffectAsync(Room room, WiredDueEffect due, CancellationToken cancellationToken)
    {
        if (room.WiredBoxOf(due.EffectId) is not { Kind: WiredKind.Effect } effect)
        {
            return;
        }

        RoomActor? actor = due.SessionId is { } sessionId && room.TryGetActor(sessionId, out RoomActor? found) ? found : null;
        if (actor is null && WiredRules.NeedsUser((WiredEffect)effect.Code))
        {
            return;
        }

        await RunEffectAsync(room, effect, actor, cancellationToken);
        Show(room, room.FlipWired([effect.ItemId]));
    }

    private async Task<bool> HoldsAsync(Room room, WiredBoxView condition, RoomActor? actor, CancellationToken cancellationToken)
    {
        List<RoomFloorItem> furni = Placed(room, condition.Settings);
        switch ((WiredCondition)condition.Code)
        {
            case WiredCondition.MatchSnapshot:
                return await MatchesSnapshotAsync(room, condition.Settings, cancellationToken);

            case WiredCondition.FurnisHaveAvatars:
                return furni.All(item => room.ActorsOn(item.OccupiedTiles().ToHashSet()).Count > 0);

            case WiredCondition.TriggererOnFurni:
                if (actor is null)
                {
                    return false;
                }

                (int x, int y) = OnTile(actor);
                return furni.Any(item => item.OccupiedTiles().Contains((x, y)));

            case WiredCondition.TimeMoreThan:
                return room.WiredElapsedPulses() > WiredRules.TimeConditionPulses(condition.Settings.Int(0, 2));

            case WiredCondition.TimeLessThan:
                return room.WiredElapsedPulses() < WiredRules.TimeConditionPulses(condition.Settings.Int(0, 2));

            default:
                return true;
        }
    }

    private static (int X, int Y) OnTile(RoomActor actor)
    {
        lock (actor.Lock)
        {
            return (actor.X, actor.Y);
        }
    }

    private async Task<bool> MatchesSnapshotAsync(Room room, WiredSettings settings, CancellationToken cancellationToken)
    {
        (bool state, bool rotation, bool position) = SnapshotParts(settings);
        List<(RoomFloorItem Item, WiredSnapshot Stored)> furni = StoredFurni(room, settings);
        IReadOnlyDictionary<int, string?> states = state && furni.Count > 0
            ? await _userItems.GetExtraDataInRoomAsync(room.Id, furni.Select(entry => entry.Item.Id).ToList(), cancellationToken)
            : new Dictionary<int, string?>();
        return furni.All(entry =>
            (!state || WiredRules.StateOf(states.GetValueOrDefault(entry.Item.Id)) == entry.Stored.Data)
            && (!rotation || entry.Item.Rotation == entry.Stored.Rotation)
            && (!position || (entry.Item.X == entry.Stored.X && entry.Item.Y == entry.Stored.Y)));
    }

    private static (bool State, bool Rotation, bool Position) SnapshotParts(WiredSettings settings) =>
        (settings.Int(0) == 1, settings.Int(1) == 1, settings.Int(2) == 1);

    private static List<(RoomFloorItem Item, WiredSnapshot Stored)> StoredFurni(Room room, WiredSettings settings) =>
        settings.Furni
            .Where(settings.Snapshot.ContainsKey)
            .Select(id => (Item: room.GetFloorItem(id), Stored: settings.Snapshot[id]))
            .Where(entry => entry.Item is not null)
            .Select(entry => (entry.Item!, entry.Stored))
            .ToList();

    private static List<RoomFloorItem> Placed(Room room, WiredSettings settings) =>
        settings.Furni.Select(room.GetFloorItem).OfType<RoomFloorItem>().ToList();

    private async Task RunEffectAsync(Room room, WiredBoxView effect, RoomActor? actor, CancellationToken cancellationToken)
    {
        switch ((WiredEffect)effect.Code)
        {
            case WiredEffect.ToggleState:
                foreach (RoomFloorItem item in Placed(room, effect.Settings))
                {
                    await ToggleAsync(room, item, cancellationToken);
                }

                break;

            case WiredEffect.ResetTimers:
                room.ResetWiredTimers();
                break;

            case WiredEffect.MatchToSnapshot:
                await MatchSnapshotAsync(room, effect.Settings, cancellationToken);
                break;

            case WiredEffect.MoveRotate:
                foreach (RoomFloorItem item in Placed(room, effect.Settings))
                {
                    (int dx, int dy) = WiredRules.MoveStep(effect.Settings.Int(0), room.WiredRoll);
                    int rotation = WiredRules.Rotate(item.Rotation, effect.Settings.Int(1), room.WiredRoll);
                    if (dx != 0 || dy != 0 || rotation != item.Rotation)
                    {
                        await MoveFurniAsync(room, item, item.X + dx, item.Y + dy, rotation, cancellationToken);
                    }
                }

                break;

            case WiredEffect.GiveScore when actor is not null:
                GiveScore(room, effect, actor);
                break;

            case WiredEffect.ShowMessage when actor is not null && effect.Settings.Text.Length > 0:
                if (_sessions.TryGet(actor.SessionId, out ClientSession? session))
                {
                    session!.EnqueueSend(new WhisperMessageEvent(actor.VirtualId, effect.Settings.Text).Compose());
                }

                break;

            case WiredEffect.TeleportTo when actor is not null:
                List<RoomFloorItem> targets = Placed(room, effect.Settings);
                if (targets.Count > 0)
                {
                    room.StartWiredTeleport(actor, targets[room.WiredRoll(targets.Count)].Id);
                }

                break;
        }
    }

    private async Task ToggleAsync(Room room, RoomFloorItem item, CancellationToken cancellationToken)
    {
        switch (item.InteractionLogic)
        {
            case FurnitureInteractionLogic.Gate:
                await _gates.ToggleAsync(room, item, cancellationToken);
                break;

            case FurnitureInteractionLogic.ToggleMultiheight:
                await _furnitureState.ToggleMultiheightAsync(room, item, cancellationToken);
                break;

            case FurnitureInteractionLogic.Toggle or FurnitureInteractionLogic.PetNest when item.LogicClass == FurnitureLogicClass.Multistate:
            case FurnitureInteractionLogic.LeverSwitch:
                await _furnitureState.ToggleNextStateAsync(room, item, cancellationToken);
                break;

            case FurnitureInteractionLogic.Toggle when item.LogicClass == FurnitureLogicClass.RandomState:
                await FurnitureRollService.RollRandomStateAsync(room, item, _userItems, _broadcaster, cancellationToken);
                break;
        }
    }

    private async Task MatchSnapshotAsync(Room room, WiredSettings settings, CancellationToken cancellationToken)
    {
        (bool state, bool rotation, bool position) = SnapshotParts(settings);
        List<(RoomFloorItem Item, WiredSnapshot Stored)> furni = StoredFurni(room, settings);
        if (furni.Count == 0)
        {
            return;
        }

        IReadOnlyDictionary<int, string?> states = state
            ? await _userItems.GetExtraDataInRoomAsync(room.Id, furni.Select(entry => entry.Item.Id).ToList(), cancellationToken)
            : new Dictionary<int, string?>();
        foreach ((RoomFloorItem item, WiredSnapshot stored) in furni)
        {
            if (state && WiredRules.StateOf(states.GetValueOrDefault(item.Id)) != stored.Data)
            {
                await SetStateAsync(room, item, stored.Data, cancellationToken);
            }

            (int x, int y) = position ? (stored.X, stored.Y) : (item.X, item.Y);
            int turned = rotation ? stored.Rotation : item.Rotation;
            if (x != item.X || y != item.Y || turned != item.Rotation)
            {
                await MoveFurniAsync(room, item, x, y, turned, cancellationToken);
            }
        }
    }

    private async Task SetStateAsync(Room room, RoomFloorItem item, string data, CancellationToken cancellationToken)
    {
        if (!WiredRules.StateIsSettable(item.InteractionLogic, item.LogicClass) || room.IsRolling(item.Id)
            || (item.States is { Count: > 0 } states && !(int.TryParse(data, out int state) && states.Contains(state))))
        {
            return;
        }

        if (item.IsGate)
        {
            if (item.IsGateOpen != (data == "1"))
            {
                await _gates.ToggleAsync(room, item, cancellationToken);
            }

            return;
        }

        await _userItems.UpdateExtraDataAsync(item.Id, data, cancellationToken);
        _broadcaster.Broadcast(room, new ObjectDataUpdateMessageEvent(item.Id, data).Compose());
        if (item.Heights is not null && room.SetHeightState(item.Id, RoomFloorItem.ParseState(data)) is { Count: > 0 } sitters)
        {
            _broadcaster.Broadcast(room, new UserUpdateMessageEvent(sitters).Compose());
        }
    }

    private async Task<bool> MoveFurniAsync(Room room, RoomFloorItem item, int x, int y, int rotation, CancellationToken cancellationToken)
    {
        (int fromX, int fromY, double fromZ, int fromRotation) = (item.X, item.Y, item.Z, item.Rotation);
        HashSet<(int X, int Y)> tiles = item.OccupiedTiles().ToHashSet();
        double? moved;
        if (x == fromX && y == fromY)
        {
            moved = room.TryRotateFloorItemInPlace(item.Id, rotation);
        }
        else
        {
            if (item.OccupiedTilesAt(x, y, rotation).Any(tile => !room.Grid.CanHoldFurniture(tile.X, tile.Y)))
            {
                return false;
            }

            moved = room.TryMoveFloorItemOnStack(item.Id, x, y, rotation);
        }

        if (moved is not { } z)
        {
            return false;
        }

        if (!await _userItems.MoveOnFloorAsync(item.Id, room.Id, x, y, (decimal)z, rotation, cancellationToken))
        {
            room.MoveFloorItem(item.Id, fromX, fromY, fromZ, fromRotation);
            room.ConfirmFloorItem(item.Id);
            return false;
        }

        room.ConfirmFloorItem(item.Id);
        if (rotation == fromRotation)
        {
            _broadcaster.Broadcast(room, new SlideObjectBundleMessageEvent(
                new RollerSlide(RollerId: 0, (fromX, fromY), (x, y), [new SlidingItem(item.Id, fromZ, z)], Rider: null)).Compose());
        }
        else if (await _userItems.GetByIdAsync(item.Id, cancellationToken) is { } updated)
        {
            _broadcaster.Broadcast(room, new ObjectUpdateMessageEvent(updated).Compose());
        }

        tiles.UnionWith(item.OccupiedTiles());
        if (room.SettleOn(tiles) is { Count: > 0 } settled)
        {
            _broadcaster.Broadcast(room, new UserUpdateMessageEvent(settled).Compose());
        }

        return true;
    }

    private static void GiveScore(Room room, WiredBoxView effect, RoomActor actor)
    {
        GameTeam team;
        bool inFreeze;
        lock (actor.Lock)
        {
            (team, inFreeze) = (actor.Team, actor.InFreeze);
        }

        bool running = inFreeze ? room.FreezePhase == FreezePhase.Running : room.BanzaiPhase == BanzaiPhase.Running;
        if (team == GameTeam.None || !running || !room.TryCountWiredScore(effect.ItemId, effect.Settings.Int(1, 1)))
        {
            return;
        }

        int points = effect.Settings.Int(0, 1);
        _ = inFreeze ? room.AddFreezePoints(team, points) : room.AddBanzaiPoints(team, points);
    }

    private void Show(Room room, IReadOnlyList<(int Id, string Data)> flips)
    {
        if (ObjectsDataUpdateMessageEvent.ForChanges(flips) is { } update)
        {
            _broadcaster.Broadcast(room, update.Compose());
        }
    }

    private void Background(Task work, string failure) =>
        _ = work.ContinueWith(t => _logger.LogError(t.Exception, "{Failure}", failure), TaskContinuationOptions.OnlyOnFaulted);
}
