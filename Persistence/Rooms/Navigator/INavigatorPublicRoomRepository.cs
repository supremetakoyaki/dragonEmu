using DragonEmu.Domain;

namespace DragonEmu.Persistence;

public interface INavigatorPublicRoomRepository
{
    Task<IReadOnlyList<NavigatorPublicRoom>> GetAllAsync(CancellationToken cancellationToken = default);

    Task<bool> PickAsync(int roomId, int categoryId, CancellationToken cancellationToken = default);

    Task UnpickAsync(int roomId, int categoryId, CancellationToken cancellationToken = default);
}
