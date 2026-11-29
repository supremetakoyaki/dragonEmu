using DragonEmu.Domain;
using DragonEmu.Game.Furniture;
using DragonEmu.Game.Pets;
using DragonEmu.Game.Quests;
using DragonEmu.Game.Rooms;

namespace DragonEmu.Protocol.Messages.Incoming.RoomEngine;

public sealed class UseFurnitureMessageComposer : IMessageComposer
{
    private readonly IRoomManager _roomManager;
    private readonly RoomTeleportService _teleports;
    private readonly FurnitureStateService _furnitureState;
    private readonly RoomRightsService _roomRights;
    private readonly VendingService _vending;
    private readonly TotemService _totems;
    private readonly GateService _gates;
    private readonly HockeyLightService _hockeyLights;
    private readonly PetService _pets;
    private readonly TraxService _trax;
    private readonly TraxEditorService _traxEditor;
    private readonly JukeboxService _jukebox;
    private readonly FootballService _football;
    private readonly BanzaiService _banzai;
    private readonly FreezeService _freeze;
    private readonly RoomMovementScheduler _scheduler;
    private readonly QuestService _questService;
    private readonly FireworkService _fireworks;
    private readonly WiredService _wired;
    private readonly FurnitureRollService _rolls;

    private int _itemId;
    private int _param;

    public UseFurnitureMessageComposer(
        IRoomManager roomManager, RoomTeleportService teleports, FurnitureStateService furnitureState, RoomRightsService roomRights,
        VendingService vending, TotemService totems, GateService gates, HockeyLightService hockeyLights, PetService pets, TraxService trax,
        TraxEditorService traxEditor, JukeboxService jukebox, FootballService football, BanzaiService banzai, RoomMovementScheduler scheduler,
        QuestService questService, FireworkService fireworks, FreezeService freeze, WiredService wired, FurnitureRollService rolls)
    {
        _rolls = rolls;
        _wired = wired;
        _freeze = freeze;
        _fireworks = fireworks;
        _questService = questService;
        _scheduler = scheduler;
        _banzai = banzai;
        _football = football;
        _trax = trax;
        _traxEditor = traxEditor;
        _jukebox = jukebox;
        _pets = pets;
        _hockeyLights = hockeyLights;
        _vending = vending;
        _totems = totems;
        _gates = gates;
        _roomManager = roomManager;
        _teleports = teleports;
        _furnitureState = furnitureState;
        _roomRights = roomRights;
    }

    public void Parse(ClientPacket packet)
    {
        _itemId = packet.PopInt32();
        _param = packet.PopInt32();
    }

    public async ValueTask HandleAsync(IGameSession session, CancellationToken cancellationToken)
    {
        if (session.AuthenticatedUser is not { } account || session.CurrentRoomId is not { } roomId)
        {
            return;
        }

        if (!_roomManager.TryGetLoadedRoom(roomId, out Room? room) || !room!.TryGetActor(session.Id, out RoomActor? actor))
        {
            return;
        }

        RoomFloorItem? item = room.GetFloorItem(_itemId);
        if (item is null)
        {
            return;
        }

        await _questService.CompleteIfActiveAsync(session, account.Id, item.Classname, cancellationToken);

        bool stateChanged = false;
        switch (item.InteractionLogic)
        {
            case FurnitureInteractionLogic.Teleport:
                await _teleports.TryUseAsync(room, actor!, item, cancellationToken);
                break;

            case FurnitureInteractionLogic.Vending:
                _vending.Use(room, actor!, item);
                break;

            case FurnitureInteractionLogic.Firework:
                await _fireworks.UseAsync(session, account.Id, room, item, _param, cancellationToken);
                break;

            case FurnitureInteractionLogic.Toggle when Room.IsSoundFurni(item.LogicClass):
                if (session.TraxClient && item.LogicClass == FurnitureLogicClass.Jukebox)
                {
                    await _jukebox.SelectAsync(session, account, room, item, cancellationToken);
                }
                else if (session.TraxClient && await _traxEditor.MayEditAsync(account, room, cancellationToken))
                {
                    await _traxEditor.SelectAsync(session, item, cancellationToken);
                }
                else if (await _roomRights.CanToggleFurnitureAsync(account, room.Data, cancellationToken))
                {
                    await _trax.ToggleAsync(room, item, cancellationToken);
                }

                break;

            case FurnitureInteractionLogic.Toggle when item.LogicClass == FurnitureLogicClass.RandomState:
                if (await _roomRights.CanToggleFurnitureAsync(account, room.Data, cancellationToken))
                {
                    stateChanged = await _rolls.UseRandomStateAsync(room, item, cancellationToken);
                }

                break;

            case FurnitureInteractionLogic.Toggle when item.LogicClass == FurnitureLogicClass.Multistate:
                if (await _roomRights.CanToggleFurnitureAsync(account, room.Data, cancellationToken))
                {
                    stateChanged = await _furnitureState.ToggleNextStateAsync(room, item, cancellationToken);
                }

                break;

            case FurnitureInteractionLogic.LeverSwitch:
                bool nextToLever;
                lock (actor!.Lock)
                {
                    nextToLever = item.IsNextTo(actor.X, actor.Y);
                }

                if (nextToLever)
                {
                    stateChanged = await _furnitureState.ToggleNextStateAsync(room, item, cancellationToken);
                }

                break;

            case FurnitureInteractionLogic.ToggleMultiheight:
                if (await _roomRights.CanToggleFurnitureAsync(account, room.Data, cancellationToken))
                {
                    stateChanged = await _furnitureState.ToggleMultiheightAsync(room, item, cancellationToken);
                }

                break;

            case FurnitureInteractionLogic.Gate:
                if (await _roomRights.CanToggleFurnitureAsync(account, room.Data, cancellationToken))
                {
                    stateChanged = await _gates.ToggleAsync(room, item, cancellationToken);
                }

                break;

            case FurnitureInteractionLogic.HockeyLight:
                if (await _roomRights.CanToggleFurnitureAsync(account, room.Data, cancellationToken))
                {
                    _hockeyLights.Use(room, actor!, item);
                }

                break;

            case FurnitureInteractionLogic.PetWater:
                if (await _roomRights.CanToggleFurnitureAsync(account, room.Data, cancellationToken))
                {
                    await _pets.RefillWaterAsync(room, item, cancellationToken);
                }

                break;

            case FurnitureInteractionLogic.PetNest when item.LogicClass == FurnitureLogicClass.Multistate:
                if (await _roomRights.CanToggleFurnitureAsync(account, room.Data, cancellationToken))
                {
                    stateChanged = await _furnitureState.ToggleNextStateAsync(room, item, cancellationToken);
                }

                break;

            case FurnitureInteractionLogic.FootballScoreCounter:
                if (await _roomRights.CanToggleFurnitureAsync(account, room.Data, cancellationToken))
                {
                    await _football.UseCounterAsync(room, item, _param, cancellationToken);
                }

                break;

            case FurnitureInteractionLogic.FootballCountdown:
                if (await _roomRights.CanToggleFurnitureAsync(account, room.Data, cancellationToken))
                {
                    await _football.UseClockAsync(room, item, _param, cancellationToken);
                    _scheduler.MarkActive(room);
                }

                break;

            case FurnitureInteractionLogic.Football or FurnitureInteractionLogic.BanzaiPuck:
                if (room.TryReturnBallFromGoal(item))
                {
                    _scheduler.MarkActive(room);
                }

                break;

            case FurnitureInteractionLogic.BanzaiApparatus:
                if (await _roomRights.CanToggleFurnitureAsync(account, room.Data, cancellationToken))
                {
                    await _banzai.UseApparatusAsync(room, item, cancellationToken);
                }

                break;

            case FurnitureInteractionLogic.BanzaiPyramid:
                break;

            case FurnitureInteractionLogic.BanzaiCountdown:
                if (await _roomRights.CanToggleFurnitureAsync(account, room.Data, cancellationToken))
                {
                    await _banzai.UseClockAsync(room, item, _param, cancellationToken);
                    _scheduler.MarkActive(room);
                }

                break;

            case FurnitureInteractionLogic.FreezeCounter:
                if (await _roomRights.CanToggleFurnitureAsync(account, room.Data, cancellationToken))
                {
                    await _freeze.UseClockAsync(room, item, _param, cancellationToken);
                    _scheduler.MarkActive(room);
                }

                break;

            case FurnitureInteractionLogic.FreezeTile or FurnitureInteractionLogic.FreezeBlock:
                if (_freeze.Throw(room, actor!, item))
                {
                    _scheduler.MarkActive(room);
                }

                break;

            case FurnitureInteractionLogic.TotemLeg or FurnitureInteractionLogic.TotemHead or FurnitureInteractionLogic.TotemPlanet:
                bool mayChange = await _roomRights.CanToggleFurnitureAsync(account, room.Data, cancellationToken);
                await _totems.UseAsync(session, account.Id, room, item, mayChange, cancellationToken);
                break;

            case FurnitureInteractionLogic.WiredTrigger or FurnitureInteractionLogic.WiredCondition or FurnitureInteractionLogic.WiredEffect
                or FurnitureInteractionLogic.WiredAddon:
                await _wired.UseBoxAsync(session, account, room, item, cancellationToken);
                break;
        }

        if (stateChanged)
        {
            await _wired.StateChangedAsync(room, actor!, item, cancellationToken);
        }
    }
}
