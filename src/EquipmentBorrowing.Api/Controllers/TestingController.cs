using EquipmentBorrowing.Domain;
using EquipmentBorrowing.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EquipmentBorrowing.Api.Controllers;

[ApiController]
[Route("api/v1/testing")]
[ApiExplorerSettings(IgnoreApi = true)]
public class TestingController : ControllerBase
{
    private readonly EquipmentBorrowingDbContext _context;

    public TestingController(EquipmentBorrowingDbContext context)
    {
        _context = context;
    }

    // POST /api/v1/testing/reset
    [HttpPost("reset")]
    public async Task<IActionResult> ResetControlledDataset(CancellationToken ct)
    {
        // 1. Clear existing rows
        _context.Borrowings.RemoveRange(_context.Borrowings);
        _context.Equipment.RemoveRange(_context.Equipment);
        _context.Students.RemoveRange(_context.Students);
        await _context.SaveChangesAsync(ct);

        // 2. Controlled Students (S1 - S4)
        var s1 = new Student(0, "ST-100", "Ada Cruz", "ada@example.edu", isAllowedToBorrow: true, maximumActiveBorrowings: 3);
        var s2 = new Student(0, "ST-200", "Ben Diaz", null, isAllowedToBorrow: false, maximumActiveBorrowings: 3); // Ineligible
        var s3 = new Student(0, "ST-300", "Cara Lim", "cara@example.edu", isAllowedToBorrow: true, maximumActiveBorrowings: 3);
        var s4 = new Student(0, "ST-400", "Dani Ong", null, isAllowedToBorrow: true, maximumActiveBorrowings: 3);

        await _context.Students.AddRangeAsync([s1, s2, s3, s4], ct);
        await _context.SaveChangesAsync(ct);

        // 3. Controlled Equipment (E1 - E7)
        var e1 = new Equipment(0, "EQ-001", "Camera", "Digital DSLR Camera", isAvailable: false);
        var e2 = new Equipment(0, "EQ-002", "Laptop", "High Performance Laptop", isAvailable: true);
        var e3 = new Equipment(0, "EQ-003", "Projector", "HDMI Portable Projector", isAvailable: true);
        var e4 = new Equipment(0, "EQ-004", "Tablet", "Drawing Graphics Tablet", isAvailable: false);
        var e5 = new Equipment(0, "EQ-005", "Microphone", "Wireless Lavalier Mic", isAvailable: false);
        var e6 = new Equipment(0, "EQ-006", "Tripod", "Heavy-Duty Camera Tripod", isAvailable: true);
        var e7 = new Equipment(0, "EQ-007", "Speaker", "Bluetooth PA Speaker", isAvailable: true);

        await _context.Equipment.AddRangeAsync([e1, e2, e3, e4, e5, e6, e7], ct);
        await _context.SaveChangesAsync(ct);

        // 4. Controlled Initial Borrowings (Fixed Reference Date: 2026-11-10)
        // S1 has active borrowing of E1 (borrowed 2026-11-01, expected 2026-11-09)
        var b1 = new Borrowing(0, s1.Id, e1.Id, new DateOnly(2026, 11, 1), new DateOnly(2026, 11, 9));

        // S1 returned borrowing of E3 (borrowed 2026-11-02, returned 2026-11-08)
        var b2 = new Borrowing(0, s1.Id, e3.Id, new DateOnly(2026, 11, 2), new DateOnly(2026, 11, 12));
        b2.MarkReturned(new DateOnly(2026, 11, 8));

        // S3 has two active borrowings of E4 and E5 (borrowed 2026-11-03, expected 2026-11-12)
        var b3 = new Borrowing(0, s3.Id, e4.Id, new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 12));
        var b4 = new Borrowing(0, s3.Id, e5.Id, new DateOnly(2026, 11, 3), new DateOnly(2026, 11, 12));

        await _context.Borrowings.AddRangeAsync([b1, b2, b3, b4], ct);
        await _context.SaveChangesAsync(ct);

        return Ok(new
        {
            message = "Database successfully reset to Section 3 controlled dataset.",
            referenceDate = "2026-11-10",
            students = new[] { "S1 (ST-100)", "S2 (ST-200)", "S3 (ST-300)", "S4 (ST-400)" },
            equipment = new[] { "E1", "E2", "E3", "E4", "E5", "E6", "E7" }
        });
    }
}