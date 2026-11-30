namespace DragonEmu.Domain;

public sealed record ViralFurniGift(int Id, int FurniDefinitionId);

public sealed record ViralFurniPackage(int UserId, int GiftId, int FurniDefinitionId);
