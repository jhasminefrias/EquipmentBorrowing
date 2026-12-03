using EquipmentBorrowing.Application.Services;
using EquipmentBorrowing.Domain;
using EquipmentBorrowing.Infrastructure.Repositories;
using Xunit;

namespace EquipmentBorrowing.Tests;

public class ReturnEquipmentServiceTests
{
    [Fact]
    public async Task ReturnAsync_ReturnsSuccess_WhenActiveBorrowingExists()
    {
        DateOnly today = new(2026, 11, 10);
        var (service, equipmentRepo, borrowingRepo) = CreateService(today);

        var request = new ReturnEquipmentRequest(1, today);
        ReturnEquipmentResult result = await service.ReturnAsync(request);

        Assert.True(result.Succeeded);

        Borrowing? borrowing = await borrowingRepo.GetByIdAsync(1);
        Assert.NotNull(borrowing);
        Assert.Equal(BorrowingStatus.Returned, borrowing!.Status);

        Equipment? equipment = await equipmentRepo.GetByIdAsync(1);
        Assert.NotNull(equipment);
        Assert.True(equipment!.IsAvailable);
    }

    [Fact]
    public async Task ReturnAsync_ReturnsFailure_WhenBorrowingDoesNotExist()
    {
        DateOnly today = new(2026, 11, 10);
        var (service, _, _) = CreateService(today);

        var request = new ReturnEquipmentRequest(999, today);
        ReturnEquipmentResult result = await service.ReturnAsync(request);

        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task ReturnAsync_ReturnsFailure_WhenBorrowingAlreadyReturned()
    {
        DateOnly today = new(2026, 11, 10);
        var (service, _, _) = CreateService(today);

        var request = new ReturnEquipmentRequest(1, today);
        ReturnEquipmentResult firstResult = await service.ReturnAsync(request);
        Assert.True(firstResult.Succeeded);

        ReturnEquipmentResult secondResult = await service.ReturnAsync(request);
        Assert.False(secondResult.Succeeded);
    }

    private static (ReturnEquipmentService Service, InMemoryEquipmentRepository EquipmentRepo, InMemoryBorrowingRepository BorrowingRepo) CreateService(DateOnly today)
    {
        var equipment = new[]
        {
            new Equipment(1, "LAB-CAM-001", "Digital Camera", isAvailable: false)
        };

        var borrowings = new[]
        {
            new Borrowing(1, 1, 1, today.AddDays(-2), today.AddDays(5))
        };

        var equipmentRepo = new InMemoryEquipmentRepository(equipment);
        var borrowingRepo = new InMemoryBorrowingRepository(borrowings);
        var service = new ReturnEquipmentService(borrowingRepo, equipmentRepo);

        return (service, equipmentRepo, borrowingRepo);
    }
}
