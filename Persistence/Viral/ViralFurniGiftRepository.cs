using DragonEmu.Domain;
using MySqlConnector;

namespace DragonEmu.Persistence;

public sealed class ViralFurniGiftRepository : IViralFurniGiftRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public ViralFurniGiftRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<ViralFurniGift?> GetNextForAsync(int userId, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        await using MySqlConnection connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var command = new MySqlCommand(
            """
            SELECT g.id, g.furni_definition_ref FROM definition_viral_furni_gifts g
            WHERE g.enabled = '1' AND g.valid_from <= @now AND g.valid_until > @now
              AND NOT EXISTS (SELECT 1 FROM users_viral_furni_gifts u WHERE u.user_ref = @userId AND u.gift_ref = g.id)
            ORDER BY g.valid_from, g.id
            LIMIT 1;
            """, connection);
        command.Parameters.AddWithValue("@userId", userId);
        command.Parameters.AddWithValue("@now", utcNow);

        await using MySqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken) ? new ViralFurniGift(reader.GetInt32(0), reader.GetInt32(1)) : null;
    }

    public async Task<bool> ReceiveAsync(int userId, int giftId, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        await using MySqlConnection connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var command = new MySqlCommand(
            "INSERT IGNORE INTO users_viral_furni_gifts (user_ref, gift_ref, received_at) VALUES (@userId, @giftId, @now);", connection);
        command.Parameters.AddWithValue("@userId", userId);
        command.Parameters.AddWithValue("@giftId", giftId);
        command.Parameters.AddWithValue("@now", utcNow);
        return await command.ExecuteNonQueryAsync(cancellationToken) == 1;
    }

    public async Task SetPackageAsync(int userId, int giftId, int packageItemId, CancellationToken cancellationToken = default)
    {
        await using MySqlConnection connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var command = new MySqlCommand(
            "UPDATE users_viral_furni_gifts SET package_item_ref = @itemId WHERE user_ref = @userId AND gift_ref = @giftId;", connection);
        command.Parameters.AddWithValue("@userId", userId);
        command.Parameters.AddWithValue("@giftId", giftId);
        command.Parameters.AddWithValue("@itemId", packageItemId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<ViralFurniPackage?> GetUnopenedPackageAsync(int itemId, CancellationToken cancellationToken = default)
    {
        await using MySqlConnection connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var command = new MySqlCommand(
            """
            SELECT u.user_ref, u.gift_ref, g.furni_definition_ref FROM users_viral_furni_gifts u
            INNER JOIN definition_viral_furni_gifts g ON g.id = u.gift_ref
            WHERE u.package_item_ref = @itemId AND u.opened_at IS NULL
            LIMIT 1;
            """, connection);
        command.Parameters.AddWithValue("@itemId", itemId);

        await using MySqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        return await reader.ReadAsync(cancellationToken)
            ? new ViralFurniPackage(reader.GetInt32(0), reader.GetInt32(1), reader.GetInt32(2))
            : null;
    }

    public async Task<bool> OpenAsync(int itemId, DateTime utcNow, CancellationToken cancellationToken = default)
    {
        await using MySqlConnection connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var command = new MySqlCommand(
            """
            UPDATE users_viral_furni_gifts SET opened_at = @now, package_item_ref = NULL
            WHERE package_item_ref = @itemId AND opened_at IS NULL;
            """, connection);
        command.Parameters.AddWithValue("@itemId", itemId);
        command.Parameters.AddWithValue("@now", utcNow);
        return await command.ExecuteNonQueryAsync(cancellationToken) > 0;
    }
}
