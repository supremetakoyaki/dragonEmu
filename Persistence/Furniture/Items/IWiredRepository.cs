using DragonEmu.Domain;

namespace DragonEmu.Persistence;

public interface IWiredRepository
{
    Task<IReadOnlyDictionary<int, WiredSettings>> GetAsync(IReadOnlyCollection<int> itemIds, CancellationToken cancellationToken = default);

    Task SaveAsync(int itemId, WiredSettings settings, CancellationToken cancellationToken = default);
}
