using System.Globalization;

namespace DragonEmu.Domain;

public enum WiredKind
{
    Trigger,
    Condition,
    Effect,
    Addon,
}

public enum WiredTrigger
{
    SaysSomething = 0,
    WalksOnFurni = 1,
    WalksOffFurni = 2,
    AtGivenTime = 3,
    StateChanged = 4,
    Periodically = 6,
    EntersRoom = 7,
    GameStarts = 8,
    GameEnds = 9,
    ScoreAchieved = 10,
}

public enum WiredCondition
{
    MatchSnapshot = 0,
    FurnisHaveAvatars = 1,
    TriggererOnFurni = 2,
    TimeMoreThan = 3,
    TimeLessThan = 4,
}

public enum WiredEffect
{
    ToggleState = 0,
    ResetTimers = 1,
    MatchToSnapshot = 3,
    MoveRotate = 4,
    GiveScore = 6,
    ShowMessage = 7,
    TeleportTo = 8,
}

public enum WiredAddon
{
    Random = 0,
    Unseen = 1,
}

public readonly record struct WiredSnapshot(string Data, int X, int Y, double Z, int Rotation);

public sealed record WiredSettings(string Text, IReadOnlyList<int> Ints, IReadOnlyList<int> Furni, int Delay, IReadOnlyDictionary<int, WiredSnapshot> Snapshot)
{
    public static WiredSettings Empty { get; } = new(string.Empty, [], [], 0, new Dictionary<int, WiredSnapshot>());

    public int Int(int index, int fallback = 0) => index < Ints.Count ? Ints[index] : fallback;
}

public static class WiredRules
{
    public const int FurniLimit = 5;

    public const int MaxDelay = 20;

    public const int MaxText = 100;

    public const int TeleportEffect = 4;

    public const int TeleportTicks = 3;

    public const int TeleportEffectTicks = 3;

    public const int EnterRoomTicks = 2;

    public const int MaxFiresPerTick = 20;

    public const int MaxQueued = 100;

    public const int MaxBacklog = 20;

    public const int MaxEffectsPerStack = 10;

    public const int MaxConditionsPerStack = 10;

    public static bool StateIsSettable(FurnitureInteractionLogic logic, FurnitureLogicClass logicClass) =>
        logic is FurnitureInteractionLogic.None or FurnitureInteractionLogic.Toggle or FurnitureInteractionLogic.Gate
            or FurnitureInteractionLogic.LeverSwitch or FurnitureInteractionLogic.ToggleMultiheight
        && logicClass is FurnitureLogicClass.Multistate or FurnitureLogicClass.RandomState;

    public const int ClickIntervalMs = 500;

    public const int EditIntervalMs = 500;

    public const string Off = "0";

    public const string On = "1";

    public static WiredKind? KindOf(FurnitureInteractionLogic logic) => logic switch
    {
        FurnitureInteractionLogic.WiredTrigger => WiredKind.Trigger,
        FurnitureInteractionLogic.WiredCondition => WiredKind.Condition,
        FurnitureInteractionLogic.WiredEffect => WiredKind.Effect,
        FurnitureInteractionLogic.WiredAddon => WiredKind.Addon,
        _ => null,
    };

    public static bool TakesFurni(WiredKind kind, int code) => kind switch
    {
        WiredKind.Trigger => (WiredTrigger)code is WiredTrigger.WalksOnFurni or WiredTrigger.WalksOffFurni or WiredTrigger.StateChanged,
        WiredKind.Condition => (WiredCondition)code is WiredCondition.MatchSnapshot or WiredCondition.FurnisHaveAvatars or WiredCondition.TriggererOnFurni,
        WiredKind.Effect => (WiredEffect)code is WiredEffect.ToggleState or WiredEffect.MatchToSnapshot or WiredEffect.MoveRotate or WiredEffect.TeleportTo,
        _ => false,
    };

    public static bool IsSnapshot(WiredKind kind, int code) =>
        (kind == WiredKind.Condition && code == (int)WiredCondition.MatchSnapshot) || (kind == WiredKind.Effect && code == (int)WiredEffect.MatchToSnapshot);

    public static bool HasUser(WiredTrigger trigger) =>
        trigger is WiredTrigger.SaysSomething or WiredTrigger.WalksOnFurni or WiredTrigger.WalksOffFurni or WiredTrigger.StateChanged or WiredTrigger.EntersRoom;

    public static bool NeedsUser(WiredEffect effect) => effect is WiredEffect.GiveScore or WiredEffect.ShowMessage or WiredEffect.TeleportTo;

    public static bool HasDelay(WiredEffect effect) =>
        effect is WiredEffect.ToggleState or WiredEffect.ResetTimers or WiredEffect.MatchToSnapshot or WiredEffect.MoveRotate;

    public static (string Text, int[] Ints, int[] Furni, int Delay) Clean(WiredKind kind, int code, string text, IReadOnlyList<int> ints, IReadOnlyList<int> furni, int delay)
    {
        int Get(int index, int fallback) => index < ints.Count ? ints[index] : fallback;

        int[] numbers = (kind, code) switch
        {
            (WiredKind.Trigger, (int)WiredTrigger.SaysSomething) => [Get(0, 0) == 1 ? 1 : 0],
            (WiredKind.Trigger, (int)WiredTrigger.AtGivenTime) => [Math.Clamp(Get(0, 1), 1, 1200)],
            (WiredKind.Trigger, (int)WiredTrigger.Periodically) => [Math.Clamp(Get(0, 1), 1, 120)],
            (WiredKind.Trigger, (int)WiredTrigger.ScoreAchieved) => [Math.Clamp(Get(0, 1), 1, 1000)],
            (WiredKind.Condition, (int)WiredCondition.MatchSnapshot) => [Flag(Get(0, 0)), Flag(Get(1, 0)), Flag(Get(2, 0))],
            (WiredKind.Condition, (int)WiredCondition.TimeMoreThan or (int)WiredCondition.TimeLessThan) => [Math.Clamp(Get(0, 2), 2, 1201)],
            (WiredKind.Effect, (int)WiredEffect.MatchToSnapshot) => [Flag(Get(0, 0)), Flag(Get(1, 0)), Flag(Get(2, 0))],
            (WiredKind.Effect, (int)WiredEffect.MoveRotate) => [Math.Clamp(Get(0, 0), 0, 7), Math.Clamp(Get(1, 0), 0, 3)],
            (WiredKind.Effect, (int)WiredEffect.GiveScore) => [Math.Clamp(Get(0, 1), 1, 100), Math.Clamp(Get(1, 1), 1, 10)],
            _ => [],
        };

        bool takesText = (kind, code) is (WiredKind.Trigger, (int)WiredTrigger.SaysSomething) or (WiredKind.Trigger, (int)WiredTrigger.EntersRoom)
            or (WiredKind.Effect, (int)WiredEffect.ShowMessage);
        string kept = takesText ? text.Trim() : string.Empty;
        if (kept.Length > MaxText)
        {
            kept = kept[..MaxText];
        }

        int[] picked = TakesFurni(kind, code) ? furni.Where(id => id > 0).Distinct().Take(FurniLimit).ToArray() : [];
        int keptDelay = kind == WiredKind.Effect && HasDelay((WiredEffect)code) ? Math.Clamp(delay, 0, MaxDelay) : 0;
        return (kept, numbers, picked, keptDelay);
    }

    private static int Flag(int value) => value == 1 ? 1 : 0;

    public static bool KeywordMatches(string keyword, string said) =>
        keyword.Trim() is { Length: > 0 } word && said.Contains(word, StringComparison.OrdinalIgnoreCase);

    public static bool EntrantMatches(string name, string username) =>
        name.Length == 0 || string.Equals(name.Trim(), username, StringComparison.OrdinalIgnoreCase);

    public static int TimeConditionPulses(int sent) => sent - 1;

    public static (int Dx, int Dy) MoveStep(int move, Func<int, int> roll) => move switch
    {
        1 => roll(4) switch { 0 => (0, -1), 1 => (1, 0), 2 => (0, 1), _ => (-1, 0) },
        2 => roll(2) == 0 ? (1, 0) : (-1, 0),
        3 => roll(2) == 0 ? (0, 1) : (0, -1),
        4 => (0, -1),
        5 => (1, 0),
        6 => (0, 1),
        7 => (-1, 0),
        _ => (0, 0),
    };

    public static int Rotate(int rotation, int rotate, Func<int, int> roll)
    {
        int direction = ((rotation / 45) % 8 + 8) % 8;
        int turned = rotate switch
        {
            1 => (direction + 2) % 8,
            2 => (direction + 6) % 8,
            3 => roll(4) * 2,
            _ => direction,
        };
        return turned * 45;
    }

    public static string Flip(string state) => state == On ? Off : On;

    public static string StateOf(string? extraData) => extraData ?? string.Empty;

    public static string Number(int value) => value.ToString(CultureInfo.InvariantCulture);
}
