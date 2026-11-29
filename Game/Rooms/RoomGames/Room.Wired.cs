using DragonEmu.Domain;

namespace DragonEmu.Game.Rooms;

public readonly record struct WiredFire(int TriggerId, long? SessionId);

public readonly record struct WiredDueEffect(int EffectId, long? SessionId);

public readonly record struct WiredBoxView(int ItemId, WiredKind Kind, int Code, WiredSettings Settings);

public sealed record WiredStack(
    WiredBoxView Trigger, IReadOnlyList<WiredBoxView> Conditions, IReadOnlyList<WiredBoxView> Effects, IReadOnlyList<WiredBoxView> Addons);

public sealed record WiredTickResult(IReadOnlyList<WiredFire> Fires, IReadOnlyList<WiredDueEffect> Effects, IReadOnlyList<(int ItemId, WiredSettings Settings)> Unsaved)
{
    public static WiredTickResult Idle { get; } = new([], [], []);

    public bool IsEmpty => Fires.Count == 0 && Effects.Count == 0 && Unsaved.Count == 0;
}

public sealed partial class Room
{
    private readonly object _wiredLock = new();
    private readonly Dictionary<int, WiredBox> _wiredBoxes = [];
    private readonly List<WiredFire> _wiredFires = [];
    private readonly List<(long SessionId, int Tick)> _wiredEntries = [];
    private readonly List<(WiredDueEffect Effect, int Tick)> _wiredDelayed = [];
    private readonly List<WiredTeleport> _wiredTeleports = [];
    private readonly Dictionary<int, WiredSettings> _wiredUnsaved = [];
    private readonly Dictionary<GameTeam, int> _wiredScores = BanzaiRules.Teams.ToDictionary(team => team, _ => 0);
    private int _wiredTick;
    private long _wiredTimerStartMs = Environment.TickCount64;
    private bool _wiredGameOn;

    private volatile bool _hasWired;
    private volatile bool _hasWiredWalks;
    private volatile bool _hasWiredTimers;
    private volatile bool _hasWiredGames;

    public Func<int, int> WiredRoll { get; set; } = Random.Shared.Next;

    public Func<long> WiredClock { get; set; } = () => Environment.TickCount64;

    public bool HasWired => _hasWired;

    public bool WiredBusy
    {
        get
        {
            if (!_hasWired && !WiredTripsLeft())
            {
                return false;
            }

            lock (_wiredLock)
            {
                return _wiredFires.Count > 0 || _wiredEntries.Count > 0 || _wiredDelayed.Count > 0 || _wiredTeleports.Count > 0 || _wiredUnsaved.Count > 0
                    || (_hasWiredTimers && UserCount > 0 && TimersPendingUnlocked())
                    || (_hasWiredGames && (_wiredGameOn || BanzaiInProgress || FreezeInProgress));
            }
        }
    }

    private bool WiredTripsLeft()
    {
        lock (_wiredLock)
        {
            return _wiredTeleports.Count > 0 || _wiredDelayed.Count > 0 || _wiredUnsaved.Count > 0;
        }
    }

    public void LoadWired(IReadOnlyDictionary<int, WiredSettings> settings, IReadOnlyDictionary<int, string?> states)
    {
        List<RoomFloorItem> boxes;
        lock (_furnitureLock)
        {
            boxes = _floorItems.Values.Where(item => item.WiredKind is not null).ToList();
        }

        lock (_wiredLock)
        {
            _wiredBoxes.Clear();
            foreach (RoomFloorItem item in boxes)
            {
                _wiredBoxes[item.Id] = new WiredBox(item.Id, item.WiredKind!.Value, item.WiredCode, settings.GetValueOrDefault(item.Id) ?? WiredSettings.Empty,
                    BoxState(states.GetValueOrDefault(item.Id)));
            }

            NoteWiredUnlocked();
        }
    }

    public void AddWiredBox(int itemId, WiredSettings settings, string? state)
    {
        if (GetFloorItem(itemId) is not { WiredKind: { } kind } item)
        {
            return;
        }

        lock (_wiredLock)
        {
            var box = new WiredBox(itemId, kind, item.WiredCode, settings, BoxState(state));
            SettleTimerUnlocked(box, WiredClock());
            _wiredBoxes[itemId] = box;
            NoteWiredUnlocked();
        }
    }

    private static string BoxState(string? data) => data == WiredRules.On ? WiredRules.On : WiredRules.Off;

    private void ForgetWired(int itemId)
    {
        if (!_hasWired)
        {
            return;
        }

        lock (_wiredLock)
        {
            bool wasBox = _wiredBoxes.Remove(itemId);
            foreach (WiredBox box in _wiredBoxes.Values)
            {
                if (box.Settings.Furni.Contains(itemId))
                {
                    var snapshot = new Dictionary<int, WiredSnapshot>(box.Settings.Snapshot);
                    snapshot.Remove(itemId);
                    box.Settings = box.Settings with { Furni = box.Settings.Furni.Where(id => id != itemId).ToArray(), Snapshot = snapshot };
                    _wiredUnsaved[box.ItemId] = box.Settings;
                }
            }

            if (wasBox)
            {
                NoteWiredUnlocked();
            }
        }
    }

    private void NoteWiredUnlocked()
    {
        _hasWired = _wiredBoxes.Count > 0;
        _hasWiredWalks = _wiredBoxes.Values.Any(box => IsTrigger(box, WiredTrigger.WalksOnFurni) || IsTrigger(box, WiredTrigger.WalksOffFurni));
        _hasWiredTimers = _wiredBoxes.Values.Any(box => IsTrigger(box, WiredTrigger.AtGivenTime) || IsTrigger(box, WiredTrigger.Periodically));
        _hasWiredGames = _wiredBoxes.Values.Any(box =>
            IsTrigger(box, WiredTrigger.GameStarts) || IsTrigger(box, WiredTrigger.GameEnds) || IsTrigger(box, WiredTrigger.ScoreAchieved));
    }

    private static bool IsTrigger(WiredBox box, WiredTrigger trigger) => box.Kind == WiredKind.Trigger && box.Code == (int)trigger;

    public WiredBoxView? WiredBoxOf(int itemId)
    {
        lock (_wiredLock)
        {
            return _wiredBoxes.TryGetValue(itemId, out WiredBox? box) ? box.View : null;
        }
    }

    public string? WiredStateOf(int itemId)
    {
        lock (_wiredLock)
        {
            return _wiredBoxes.TryGetValue(itemId, out WiredBox? box) ? box.State : null;
        }
    }

    public bool SetWiredSettings(int itemId, WiredSettings settings)
    {
        lock (_wiredLock)
        {
            if (!_wiredBoxes.TryGetValue(itemId, out WiredBox? box))
            {
                return false;
            }

            box.Settings = settings;
            box.Used.Clear();
            SettleTimerUnlocked(box, WiredClock());
            _wiredUnsaved.Remove(itemId);
            NoteWiredUnlocked();
            return true;
        }
    }

    private void SettleTimerUnlocked(WiredBox box, long nowMs)
    {
        long elapsed = Math.Max(0, nowMs - _wiredTimerStartMs);
        if (IsTrigger(box, WiredTrigger.AtGivenTime))
        {
            box.Fired = elapsed >= box.Settings.Int(0, 1) * 500L;
        }
        else if (IsTrigger(box, WiredTrigger.Periodically))
        {
            box.Period = elapsed / (Math.Max(1, box.Settings.Int(0, 1)) * 500L);
        }
    }

    public IReadOnlyList<WiredBoxView> WiredBoxesWith(int itemId)
    {
        if (GetFloorItem(itemId) is not { } item)
        {
            return [];
        }

        IReadOnlyList<RoomFloorItem> here = FloorItemsAt(item.X, item.Y);
        lock (_wiredLock)
        {
            return here.Where(other => other.X == item.X && other.Y == item.Y && _wiredBoxes.ContainsKey(other.Id))
                .Select(other => _wiredBoxes[other.Id].View)
                .ToList();
        }
    }

    public WiredStack? WiredStackOf(int triggerId)
    {
        IReadOnlyList<WiredBoxView> boxes = WiredBoxesWith(triggerId);
        if (boxes.FirstOrDefault(box => box.ItemId == triggerId) is not { Kind: WiredKind.Trigger } trigger)
        {
            return null;
        }

        return new WiredStack(
            trigger,
            boxes.Where(box => box.Kind == WiredKind.Condition).ToList(),
            boxes.Where(box => box.Kind == WiredKind.Effect).Take(WiredRules.MaxEffectsPerStack).ToList(),
            boxes.Where(box => box.Kind == WiredKind.Addon).ToList());
    }

    public IReadOnlyList<(int Id, string Data)> FlipWired(IEnumerable<int> itemIds)
    {
        var flipped = new List<(int Id, string Data)>();
        lock (_wiredLock)
        {
            foreach (int itemId in itemIds.Distinct())
            {
                if (_wiredBoxes.TryGetValue(itemId, out WiredBox? box))
                {
                    box.State = WiredRules.Flip(box.State);
                    flipped.Add((itemId, box.State));
                }
            }
        }

        return flipped;
    }

    public IReadOnlyList<(int Id, string Data)> ClickWired(int itemId)
    {
        lock (_wiredLock)
        {
            long nowMs = WiredClock();
            if (!_wiredBoxes.TryGetValue(itemId, out WiredBox? box) || nowMs - box.LastClickMs < WiredRules.ClickIntervalMs)
            {
                return [];
            }

            box.LastClickMs = nowMs;
            box.State = WiredRules.Flip(box.State);
            return [(itemId, box.State)];
        }
    }

    public bool TryEditWired(int itemId)
    {
        lock (_wiredLock)
        {
            long nowMs = WiredClock();
            if (!_wiredBoxes.TryGetValue(itemId, out WiredBox? box) || nowMs - box.LastEditMs < WiredRules.EditIntervalMs)
            {
                return false;
            }

            box.LastEditMs = nowMs;
            return true;
        }
    }

    public IReadOnlyList<(int TriggerId, bool RightsOnly)> WiredKeywordTriggers(string said)
    {
        if (!_hasWired)
        {
            return [];
        }

        lock (_wiredLock)
        {
            return _wiredBoxes.Values
                .Where(box => IsTrigger(box, WiredTrigger.SaysSomething) && WiredRules.KeywordMatches(box.Settings.Text, said))
                .Select(box => (box.ItemId, box.Settings.Int(0) == 1))
                .ToList();
        }
    }

    public IReadOnlyList<int> WiredStateTriggersOn(int furniId)
    {
        if (!_hasWired)
        {
            return [];
        }

        lock (_wiredLock)
        {
            return _wiredBoxes.Values
                .Where(box => IsTrigger(box, WiredTrigger.StateChanged) && box.Settings.Furni.Contains(furniId))
                .Select(box => box.ItemId)
                .ToList();
        }
    }

    private void NoteWiredStep(RoomActor actor, int fromX, int fromY)
    {
        if (!_hasWiredWalks || actor.Type != ActorType.Player || (actor.X == fromX && actor.Y == fromY))
        {
            return;
        }

        HashSet<int> before;
        HashSet<int> after;
        lock (_furnitureLock)
        {
            before = ItemsAtUnlocked(fromX, fromY).Select(item => item.Id).ToHashSet();
            after = ItemsAtUnlocked(actor.X, actor.Y).Select(item => item.Id).ToHashSet();
        }

        lock (_wiredLock)
        {
            foreach (WiredBox box in _wiredBoxes.Values)
            {
                bool fires = (IsTrigger(box, WiredTrigger.WalksOnFurni) && box.Settings.Furni.Any(id => after.Contains(id) && !before.Contains(id)))
                    || (IsTrigger(box, WiredTrigger.WalksOffFurni) && box.Settings.Furni.Any(id => before.Contains(id) && !after.Contains(id)));
                if (fires && _wiredFires.Count < WiredRules.MaxQueued)
                {
                    _wiredFires.Add(new WiredFire(box.ItemId, actor.SessionId));
                }
            }
        }
    }

    private void NoteWiredEntry(RoomActor actor, bool first)
    {
        lock (_wiredLock)
        {
            if (first)
            {
                RestartWiredTimersUnlocked(WiredClock());
            }

            if (_wiredEntries.Count < WiredRules.MaxQueued && _wiredBoxes.Values.Any(box => IsTrigger(box, WiredTrigger.EntersRoom)))
            {
                _wiredEntries.Add((actor.SessionId, _wiredTick + WiredRules.EnterRoomTicks));
            }
        }
    }

    public void ResetWiredTimers()
    {
        lock (_wiredLock)
        {
            RestartWiredTimersUnlocked(WiredClock());
        }
    }

    private void RestartWiredTimersUnlocked(long nowMs)
    {
        _wiredTimerStartMs = nowMs;
        foreach (WiredBox box in _wiredBoxes.Values)
        {
            box.Fired = false;
            box.Period = 0;
        }
    }

    private bool TimersPendingUnlocked() =>
        _wiredBoxes.Values.Any(box => IsTrigger(box, WiredTrigger.Periodically) || (IsTrigger(box, WiredTrigger.AtGivenTime) && !box.Fired));

    public long WiredElapsedPulses()
    {
        lock (_wiredLock)
        {
            return Math.Max(0, WiredClock() - _wiredTimerStartMs) / 500;
        }
    }

    public void ScheduleWiredEffect(int effectId, long? sessionId, int delay)
    {
        lock (_wiredLock)
        {
            if (_wiredDelayed.Count >= WiredRules.MaxQueued)
            {
                return;
            }

            _wiredDelayed.Add((new WiredDueEffect(effectId, sessionId), _wiredTick + Math.Max(1, delay)));
        }
    }

    public bool TryCountWiredScore(int effectId, int times)
    {
        lock (_wiredLock)
        {
            if (!_wiredBoxes.TryGetValue(effectId, out WiredBox? box) || box.Given >= times)
            {
                return false;
            }

            box.Given++;
            return true;
        }
    }

    public int? TakeUnseenEffect(int addonId, IReadOnlyList<int> effectIds)
    {
        if (effectIds.Count == 0)
        {
            return null;
        }

        lock (_wiredLock)
        {
            if (!_wiredBoxes.TryGetValue(addonId, out WiredBox? addon))
            {
                return effectIds[0];
            }

            int? next = effectIds.Cast<int?>().FirstOrDefault(id => !addon.Used.Contains(id!.Value));
            if (next is null)
            {
                addon.Used.Clear();
                next = effectIds[0];
            }

            addon.Used.Add(next.Value);
            return next;
        }
    }

    public bool StartWiredTeleport(RoomActor actor, int furniId)
    {
        lock (actor.Lock)
        {
            if (actor.IsHeldByFurniture || actor.IsKicked)
            {
                return false;
            }

            actor.WiredTeleportHeld = true;
            actor.IsWalking = false;
            actor.Path = null;
            actor.Goal = null;

            int before = actor.EffectId;
            bool shown = actor.WaterEffectId == 0;
            if (shown)
            {
                actor.EffectId = WiredRules.TeleportEffect;
                QueueEffectChange(actor);
            }

            lock (_wiredLock)
            {
                _wiredTeleports.Add(new WiredTeleport(actor.SessionId, furniId, _wiredTick + 1 + WiredRules.TeleportTicks, before, shown));
            }
        }

        return true;
    }

    public WiredTickResult AdvanceWired(List<RoomActor> changed)
    {
        if (!_hasWired && !WiredTripsLeft())
        {
            return WiredTickResult.Idle;
        }

        long nowMs = WiredClock();

        bool gameOn = BanzaiInProgress || FreezeInProgress;
        Dictionary<GameTeam, int>? scores = _hasWiredGames && gameOn
            ? BanzaiRules.Teams.ToDictionary(team => team, team => FreezeInProgress ? FreezeScore(team) : BanzaiScore(team))
            : null;

        var fires = new List<WiredFire>();
        var due = new List<WiredDueEffect>();
        var moving = new List<WiredTeleport>();
        var unlit = new List<WiredTeleport>();
        List<(int ItemId, WiredSettings Settings)> unsaved;
        lock (_wiredLock)
        {
            _wiredTick++;
            fires.AddRange(_wiredFires);
            _wiredFires.Clear();

            _wiredEntries.RemoveAll(entry =>
            {
                if (entry.Tick > _wiredTick)
                {
                    return false;
                }

                if (_actors.TryGetValue(entry.SessionId, out RoomActor? entrant))
                {
                    foreach (WiredBox box in _wiredBoxes.Values)
                    {
                        if (IsTrigger(box, WiredTrigger.EntersRoom) && WiredRules.EntrantMatches(box.Settings.Text, entrant.Username))
                        {
                            fires.Add(new WiredFire(box.ItemId, entrant.SessionId));
                        }
                    }
                }

                return true;
            });

            if (_hasWiredTimers && UserCount > 0)
            {
                long elapsed = Math.Max(0, nowMs - _wiredTimerStartMs);
                foreach (WiredBox box in _wiredBoxes.Values)
                {
                    if (IsTrigger(box, WiredTrigger.AtGivenTime) && !box.Fired && elapsed >= box.Settings.Int(0, 1) * 500L)
                    {
                        box.Fired = true;
                        fires.Add(new WiredFire(box.ItemId, null));
                    }
                    else if (IsTrigger(box, WiredTrigger.Periodically))
                    {
                        long period = elapsed / (Math.Max(1, box.Settings.Int(0, 1)) * 500L);
                        if (period > box.Period)
                        {
                            box.Period = period;
                            fires.Add(new WiredFire(box.ItemId, null));
                        }
                    }
                }
            }

            if (_hasWiredGames)
            {
                WatchGamesUnlocked(gameOn, scores, fires);
            }
            else
            {
                _wiredGameOn = gameOn;
            }

            if (fires.Count > WiredRules.MaxFiresPerTick)
            {
                fires.RemoveRange(WiredRules.MaxFiresPerTick, fires.Count - WiredRules.MaxFiresPerTick);
            }

            _wiredDelayed.RemoveAll(delayed =>
            {
                if (delayed.Tick > _wiredTick)
                {
                    return false;
                }

                due.Add(delayed.Effect);
                return true;
            });

            foreach (WiredTeleport trip in _wiredTeleports)
            {
                if (!trip.Moved && trip.MoveTick <= _wiredTick)
                {
                    trip.Moved = true;
                    trip.OffTick = _wiredTick + WiredRules.TeleportEffectTicks;
                    moving.Add(trip);
                }
                else if (trip.Moved && trip.OffTick <= _wiredTick)
                {
                    unlit.Add(trip);
                }
            }

            _wiredTeleports.RemoveAll(unlit.Contains);
            unsaved = _wiredUnsaved.Select(entry => (entry.Key, entry.Value)).ToList();
            _wiredUnsaved.Clear();
        }

        foreach (WiredTeleport trip in moving)
        {
            MoveWiredTeleport(trip, changed);
        }

        foreach (WiredTeleport trip in unlit)
        {
            EndWiredTeleport(trip);
        }

        return fires.Count == 0 && due.Count == 0 && unsaved.Count == 0 ? WiredTickResult.Idle : new WiredTickResult(fires, due, unsaved);
    }

    private void WatchGamesUnlocked(bool gameOn, Dictionary<GameTeam, int>? scores, List<WiredFire> fires)
    {
        if (gameOn && !_wiredGameOn)
        {
            foreach (WiredBox box in _wiredBoxes.Values)
            {
                box.Given = 0;
                if (IsTrigger(box, WiredTrigger.GameStarts))
                {
                    fires.Add(new WiredFire(box.ItemId, null));
                }
            }

            foreach (GameTeam team in BanzaiRules.Teams)
            {
                _wiredScores[team] = 0;
            }
        }
        else if (!gameOn && _wiredGameOn)
        {
            foreach (WiredBox box in _wiredBoxes.Values)
            {
                if (IsTrigger(box, WiredTrigger.GameEnds))
                {
                    fires.Add(new WiredFire(box.ItemId, null));
                }
            }
        }

        _wiredGameOn = gameOn;
        if (scores is null)
        {
            return;
        }

        foreach ((GameTeam team, int score) in scores)
        {
            int before = _wiredScores.GetValueOrDefault(team);
            if (score > before)
            {
                foreach (WiredBox box in _wiredBoxes.Values)
                {
                    int points = box.Settings.Int(0, 1);
                    if (IsTrigger(box, WiredTrigger.ScoreAchieved) && before < points && score >= points)
                    {
                        fires.Add(new WiredFire(box.ItemId, null));
                    }
                }
            }

            _wiredScores[team] = score;
        }
    }

    private void MoveWiredTeleport(WiredTeleport trip, List<RoomActor> changed)
    {
        lock (_movementLock)
        {
            if (!_actors.TryGetValue(trip.SessionId, out RoomActor? actor))
            {
                return;
            }

            RoomFloorItem? to = GetFloorItem(trip.FurniId);
            lock (actor.Lock)
            {
                actor.WiredTeleportHeld = false;
                if (to is null || !Grid.IsWalkable(to.X, to.Y))
                {
                    return;
                }

                (int fromX, int fromY) = (actor.X, actor.Y);
                actor.IsWalking = false;
                actor.Path = null;
                actor.PathIndex = 0;
                actor.Goal = null;
                actor.PendingStep = null;
                actor.Posture = ActorPosture.Stand;
                actor.PostureHeight = 0;
                actor.X = to.X;
                actor.Y = to.Y;
                ApplyTilePosture(actor);
                if (actor.Posture == ActorPosture.Stand)
                {
                    actor.Z = TopSurfaceAt(to.X, to.Y);
                }

                UpdateWaterEffect(actor);
                NoteWiredStep(actor, fromX, fromY);
                if (!changed.Contains(actor))
                {
                    changed.Add(actor);
                }
            }
        }
    }

    private void EndWiredTeleport(WiredTeleport trip)
    {
        if (!trip.EffectShown || !_actors.TryGetValue(trip.SessionId, out RoomActor? actor))
        {
            return;
        }

        lock (actor.Lock)
        {
            if (actor.EffectId == WiredRules.TeleportEffect && actor.WaterEffectId == 0)
            {
                actor.EffectId = trip.EffectBefore;
                QueueEffectChange(actor);
            }
        }
    }

    private sealed class WiredBox(int itemId, WiredKind kind, int code, WiredSettings settings, string state)
    {
        public int ItemId { get; } = itemId;

        public WiredKind Kind { get; } = kind;

        public int Code { get; } = code;

        public WiredSettings Settings { get; set; } = settings;

        public string State { get; set; } = state;

        public bool Fired { get; set; }

        public long Period { get; set; }

        public int Given { get; set; }

        public long LastClickMs { get; set; } = long.MinValue / 2;

        public long LastEditMs { get; set; } = long.MinValue / 2;

        public HashSet<int> Used { get; } = [];

        public WiredBoxView View => new(ItemId, Kind, Code, Settings);
    }

    private sealed class WiredTeleport(long sessionId, int furniId, int moveTick, int effectBefore, bool effectShown)
    {
        public long SessionId { get; } = sessionId;

        public int FurniId { get; } = furniId;

        public int MoveTick { get; } = moveTick;

        public int EffectBefore { get; } = effectBefore;

        public bool EffectShown { get; } = effectShown;

        public bool Moved { get; set; }

        public int OffTick { get; set; }
    }
}
