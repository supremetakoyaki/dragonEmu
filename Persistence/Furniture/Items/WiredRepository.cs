using System.Text.Json;
using DragonEmu.Domain;
using MySqlConnector;

namespace DragonEmu.Persistence;

public sealed class WiredRepository : IWiredRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public WiredRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyDictionary<int, WiredSettings>> GetAsync(IReadOnlyCollection<int> itemIds, CancellationToken cancellationToken = default)
    {
        var settings = new Dictionary<int, WiredSettings>();
        if (itemIds.Count == 0)
        {
            return settings;
        }

        await using MySqlConnection connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        var names = itemIds.Select((_, index) => $"@id{index}").ToList();
        await using var command = new MySqlCommand(
            $"SELECT item_ref, string_param, int_params, stuff_ids, delay, snapshot FROM users_items_wired WHERE item_ref IN ({string.Join(", ", names)});",
            connection);
        int i = 0;
        foreach (int itemId in itemIds)
        {
            command.Parameters.AddWithValue(names[i++], itemId);
        }

        await using MySqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            settings[reader.GetInt32(0)] = new WiredSettings(
                reader.GetString(1),
                reader.IsDBNull(2) ? [] : Numbers(reader.GetString(2)),
                reader.IsDBNull(3) ? [] : Numbers(reader.GetString(3)),
                reader.GetInt32(4),
                reader.IsDBNull(5) ? new Dictionary<int, WiredSnapshot>() : Snapshot(reader.GetString(5)));
        }

        return settings;
    }

    public async Task SaveAsync(int itemId, WiredSettings settings, CancellationToken cancellationToken = default)
    {
        await using MySqlConnection connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var command = new MySqlCommand(
            """
            INSERT INTO users_items_wired (item_ref, string_param, int_params, stuff_ids, delay, snapshot)
            VALUES (@itemId, @text, @ints, @furni, @delay, @snapshot)
            ON DUPLICATE KEY UPDATE string_param = VALUES(string_param), int_params = VALUES(int_params), stuff_ids = VALUES(stuff_ids),
                delay = VALUES(delay), snapshot = VALUES(snapshot);
            """,
            connection);
        command.Parameters.AddWithValue("@itemId", itemId);
        command.Parameters.AddWithValue("@text", settings.Text);
        command.Parameters.AddWithValue("@ints", JsonSerializer.Serialize(settings.Ints));
        command.Parameters.AddWithValue("@furni", JsonSerializer.Serialize(settings.Furni));
        command.Parameters.AddWithValue("@delay", settings.Delay);
        command.Parameters.AddWithValue("@snapshot", settings.Snapshot.Count == 0
            ? null
            : JsonSerializer.Serialize(settings.Snapshot.Select(entry => new SnapshotRow(entry.Key, entry.Value.Data, entry.Value.X, entry.Value.Y, entry.Value.Z, entry.Value.Rotation))));
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static int[] Numbers(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<int[]>(json) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    private static Dictionary<int, WiredSnapshot> Snapshot(string json)
    {
        try
        {
            return (JsonSerializer.Deserialize<SnapshotRow[]>(json) ?? [])
                .GroupBy(row => row.id)
                .ToDictionary(group => group.Key, group => group.Last() is var row ? new WiredSnapshot(row.data ?? string.Empty, row.x, row.y, row.z, row.rot) : default);
        }
        catch (JsonException)
        {
            return [];
        }
    }

#pragma warning disable IDE1006
    private sealed record SnapshotRow(int id, string? data, int x, int y, double z, int rot);
#pragma warning restore IDE1006
}
