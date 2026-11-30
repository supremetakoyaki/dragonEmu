using DragonEmu.Domain;

namespace DragonEmu.Persistence;

public interface IMessageOfTheDayRepository
{
    Task<IReadOnlyList<LocalizedText>> GetActiveAsync(DateTime utcNow, CancellationToken cancellationToken = default);
}
