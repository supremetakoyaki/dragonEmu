namespace DragonEmu.Domain;

public sealed class ChatFloodGuard
{
    public const int DefaultMaxMessages = 8;
    public static readonly TimeSpan DefaultWindow = TimeSpan.FromSeconds(3);
    public static readonly TimeSpan DefaultBlockFor = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan TellEvery = TimeSpan.FromSeconds(5);

    public const int RoomChatMaxMessages = 3;

    private readonly Queue<long> _recent;
    private readonly object _gate = new();
    private long _blockedUntil;
    private long? _toldAt;

    public ChatFloodGuard()
        : this(DefaultMaxMessages, DefaultWindow, DefaultBlockFor)
    {
    }

    public ChatFloodGuard(int maxMessages, TimeSpan window, TimeSpan blockFor)
    {
        MaxMessages = maxMessages;
        Window = window;
        BlockFor = blockFor;
        _recent = new Queue<long>(maxMessages);
    }

    public static ChatFloodGuard ForRoomChat() => new(RoomChatMaxMessages, DefaultWindow, DefaultBlockFor);

    public int MaxMessages { get; }

    public TimeSpan Window { get; }

    public TimeSpan BlockFor { get; }

    public bool TryPass(long nowMs, out int secondsLeft, out bool tell)
    {
        lock (_gate)
        {
            if (nowMs >= _blockedUntil)
            {
                while (_recent.Count > 0 && nowMs - _recent.Peek() >= (long)Window.TotalMilliseconds)
                {
                    _recent.Dequeue();
                }

                if (_recent.Count < MaxMessages)
                {
                    _recent.Enqueue(nowMs);
                    secondsLeft = 0;
                    tell = false;
                    return true;
                }

                _recent.Clear();
                _blockedUntil = nowMs + (long)BlockFor.TotalMilliseconds;
                _toldAt = null;
            }

            secondsLeft = (int)Math.Ceiling((_blockedUntil - nowMs) / 1000.0);
            tell = _toldAt is not { } toldAt || nowMs - toldAt >= (long)TellEvery.TotalMilliseconds;
            if (tell)
            {
                _toldAt = nowMs;
            }

            return false;
        }
    }
}
