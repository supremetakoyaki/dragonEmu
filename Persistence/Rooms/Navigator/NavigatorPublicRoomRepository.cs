using DragonEmu.Domain;
using MySqlConnector;

namespace DragonEmu.Persistence;

public sealed class NavigatorPublicRoomRepository : INavigatorPublicRoomRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public NavigatorPublicRoomRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<NavigatorPublicRoom>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        await using MySqlConnection connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        const string sql =
            """
            SELECT np.id, np.order_num, np.image_size, r.label, r.description, np.image, np.image_type,
                   np.room_ref, r.max_users, np.category_ref, np.club_only,
                   np.nav_index, np.visible, np.caption, np.description, r.owner_ref
            FROM definition_navigator_official_rooms np
            INNER JOIN rooms r ON r.id = np.room_ref
            ORDER BY np.order_num ASC, CASE WHEN r.owner_ref IS NULL THEN CAST(np.id AS SIGNED) ELSE -CAST(np.id AS SIGNED) END ASC;
            """;

        var rooms = new List<NavigatorPublicRoom>();

        await using var command = new MySqlCommand(sql, connection);
        await using MySqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            rooms.Add(new NavigatorPublicRoom(
                Id: reader.GetInt32(0),
                OrderNum: reader.GetInt32(1),
                ImageSize: reader.GetString(2) == "wide" ? NavigatorImageSize.Wide : NavigatorImageSize.Square,
                Caption: OwnOrRoom(reader, 13, reader.GetString(3)),
                Description: OwnOrRoom(reader, 14, reader.GetString(4)),
                Image: reader.GetString(5),
                ImageType: reader.GetString(6) == "external" ? NavigatorImageType.External : NavigatorImageType.Internal,
                RoomId: reader.GetInt32(7),
                MaxUsers: reader.GetInt32(8),
                CategoryRef: reader.GetInt32(9),
                ClubOnly: reader.GetBoolean(10),
                NavIndex: reader.GetInt32(11),
                Visible: reader.GetString(12) == "1",
                OwnerId: reader.IsDBNull(15) ? null : reader.GetInt32(15)));
        }

        return rooms;
    }

    public async Task<bool> PickAsync(int roomId, int categoryId, CancellationToken cancellationToken = default)
    {
        await using MySqlConnection connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);

        await using (var shown = new MySqlCommand(
            "UPDATE definition_navigator_official_rooms SET visible = '1' WHERE room_ref = @roomId AND category_ref = @categoryId;", connection))
        {
            shown.Parameters.AddWithValue("@roomId", roomId);
            shown.Parameters.AddWithValue("@categoryId", categoryId);
            if (await shown.ExecuteNonQueryAsync(cancellationToken) > 0)
            {
                return false;
            }
        }

        await using var added = new MySqlCommand(
            "INSERT INTO definition_navigator_official_rooms (order_num, room_ref, category_ref) VALUES (0, @roomId, @categoryId);", connection);
        added.Parameters.AddWithValue("@roomId", roomId);
        added.Parameters.AddWithValue("@categoryId", categoryId);
        await added.ExecuteNonQueryAsync(cancellationToken);
        return true;
    }

    public async Task UnpickAsync(int roomId, int categoryId, CancellationToken cancellationToken = default)
    {
        await using MySqlConnection connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var command = new MySqlCommand(
            "UPDATE definition_navigator_official_rooms SET visible = '0' WHERE room_ref = @roomId AND category_ref = @categoryId;", connection);
        command.Parameters.AddWithValue("@roomId", roomId);
        command.Parameters.AddWithValue("@categoryId", categoryId);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static LocalizedText OwnOrRoom(MySqlDataReader reader, int ordinal, string room)
    {
        LocalizedText own = reader.IsDBNull(ordinal) ? LocalizedText.Empty : LocalizedText.Parse(reader.GetString(ordinal));
        return own.IsEmpty ? LocalizedText.English(room) : own;
    }
}
