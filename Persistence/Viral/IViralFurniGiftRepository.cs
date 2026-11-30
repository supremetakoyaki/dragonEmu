using DragonEmu.Domain;

namespace DragonEmu.Persistence;

public interface IViralFurniGiftRepository
{
    Task<ViralFurniGift?> GetNextForAsync(int userId, DateTime utcNow, CancellationToken cancellationToken = default);

    Task<bool> ReceiveAsync(int userId, int giftId, DateTime utcNow, CancellationToken cancellationToken = default);

    Task SetPackageAsync(int userId, int giftId, int packageItemId, CancellationToken cancellationToken = default);

    Task<ViralFurniPackage?> GetUnopenedPackageAsync(int itemId, CancellationToken cancellationToken = default);

    Task<bool> OpenAsync(int itemId, DateTime utcNow, CancellationToken cancellationToken = default);
}
