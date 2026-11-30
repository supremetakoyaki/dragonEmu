using DragonEmu.Domain;
using MySqlConnector;

namespace DragonEmu.Persistence;

public sealed class MessageOfTheDayRepository : IMessageOfTheDayRepository
{
    private readonly IDbConnectionFactory _connectionFactory;

    public MessageOfTheDayRepository(IDbConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<LocalizedText>> GetActiveAsync(DateTime utcNow, CancellationToken cancellationToken = default)
    {
        await using MySqlConnection connection = await _connectionFactory.CreateOpenConnectionAsync(cancellationToken);
        await using var command = new MySqlCommand(
            """
            SELECT `text` FROM definition_message_of_the_day
            WHERE enabled = '1' AND valid_from <= @now AND valid_until > @now
            ORDER BY valid_from, id;
            """, connection);
        command.Parameters.AddWithValue("@now", utcNow);

        var messages = new List<LocalizedText>();
        await using MySqlDataReader reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            LocalizedText text = LocalizedText.Parse(reader.GetString(0));
            if (!text.IsEmpty)
            {
                messages.Add(text);
            }
        }

        return messages;
    }
}
