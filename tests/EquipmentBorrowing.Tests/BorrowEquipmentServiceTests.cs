using EquipmentBorrowing.Application.Services;
using EquipmentBorrowing.Domain;
using EquipmentBorrowing.Infrastructure.Repositories;
using Xunit;

namespace EquipmentBorrowing.Tests;

public class BorrowEquipmentServiceTests
{
    [Fact]
    public async Task BorrowAsync_ReturnsFailure_WhenStudentDoesNotExist()
    {
        var service = CreateService();
        DateOnly today = new(2026, 11, 10);

        BorrowEquipmentResult result = await service.BorrowAsync(
            new BorrowEquipmentRequest(999, 1, today, today.AddDays(7)));

        Assert.False(result.Succeeded);
        Assert.Null(result.Borrowing);
    }

    private static BorrowEquipmentService CreateService()
    {
        var students = new[]
        {
            new Student(1, "2026-0001", "Alex Reyes", isAllowedToBorrow: true, maximumActiveBorrowings: 2)
        };

        var equipment = new[]
        {
            new Equipment(1, "LAB-CAM-001", "Digital Camera", isAvailable: true)
        };

        return new BorrowEquipmentService(
            new InMemoryStudentRepository(students),
            new InMemoryEquipmentRepository(equipment),
            new InMemoryBorrowingRepository());
    }
}
