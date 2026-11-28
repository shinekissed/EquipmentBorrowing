using EquipmentBorrowing.Api.DTOs;
using EquipmentBorrowing.Domain;
using EquipmentBorrowing.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EquipmentBorrowing.Api.Controllers;

[ApiController]
[Route("api/v1/testing")]
public class TestingController : ControllerBase
{
    private readonly EquipmentBorrowingDbContext _context;

    public TestingController(EquipmentBorrowingDbContext context)
    {
        _context = context;
    }

    // POST /api/v1/testing/reset
    // Resets database to the exact Lab 5 Section 3 controlled dataset
    [HttpPost("reset")]
    public async Task<IActionResult> ResetDatabase(CancellationToken ct)
    {
        // 1. Wipe existing records safely
        _context.Borrowings.RemoveRange(_context.Borrowings);
        _context.Equipment.RemoveRange(_context.Equipment);
        _context.Students.RemoveRange(_context.Students);
        await _context.SaveChangesAsync(ct);

        // 2. Seed Students (S1 - S4)
        var s1 = new Student(0, "ST-100", "Ada Cruz", "ada@univ.edu", isEligible: true);
        var s2 = new Student(0, "ST-200", "Ben Diaz", "ben@univ.edu", isEligible: false); // Restricted
        var s3 = new Student(0, "ST-300", "Cara Lim", "cara@univ.edu", isEligible: true);
        var s4 = new Student(0, "ST-400", "Dani Ong", null, isEligible: true);

        await _context.Students.AddRangeAsync(new[] { s1, s2, s3, s4 }, ct);
        await _context.SaveChangesAsync(ct);

        // 3. Seed Equipment (E1 - E7)
        var e1 = new Equipment(0, "EQ-001", "Camera", null, isAvailable: false);
        var e2 = new Equipment(0, "EQ-002", "Laptop", null, isAvailable: true);
        var e3 = new Equipment(0, "EQ-003", "Projector", null, isAvailable: true); // Returned, now available
        var e4 = new Equipment(0, "EQ-004", "Tablet", null, isAvailable: false);
        var e5 = new Equipment(0, "EQ-005", "Microphone", null, isAvailable: false);
        var e6 = new Equipment(0, "EQ-006", "Tripod", null, isAvailable: true);
        var e7 = new Equipment(0, "EQ-007", "Speaker", null, isAvailable: true);

        await _context.Equipment.AddRangeAsync(new[] { e1, e2, e3, e4, e5, e6, e7 }, ct);
        await _context.SaveChangesAsync(ct);

        // 4. Seed Borrowings per Section 3 specifications
        // S1: Active loan of E1
        var b1 = new Borrowing(
            id: 0,
            studentId: s1.Id,
            equipmentId: e1.Id,
            dateBorrowed: new DateTime(2026, 11, 01, 8, 0, 0, DateTimeKind.Utc),
            expectedReturnDate: new DateTime(2026, 11, 09, 17, 0, 0, DateTimeKind.Utc)
        );

        // S1: Returned loan of E3 (returned on 2026-11-08)
        var b2 = new Borrowing(
            id: 0,
            studentId: s1.Id,
            equipmentId: e3.Id,
            dateBorrowed: new DateTime(2026, 11, 02, 9, 0, 0, DateTimeKind.Utc),
            expectedReturnDate: new DateTime(2026, 11, 12, 17, 0, 0, DateTimeKind.Utc)
        );
        b2.MarkAsReturned();
        // Set actual returned date to 2026-11-08
        typeof(Borrowing).GetProperty(nameof(Borrowing.ActualReturnDate))!
            .SetValue(b2, new DateTime(2026, 11, 08, 14, 0, 0, DateTimeKind.Utc));

        // S3: Two active borrowings of E4 and E5
        var b3 = new Borrowing(
            id: 0,
            studentId: s3.Id,
            equipmentId: e4.Id,
            dateBorrowed: new DateTime(2026, 11, 03, 10, 0, 0, DateTimeKind.Utc),
            expectedReturnDate: new DateTime(2026, 11, 12, 17, 0, 0, DateTimeKind.Utc)
        );

        var b4 = new Borrowing(
            id: 0,
            studentId: s3.Id,
            equipmentId: e5.Id,
            dateBorrowed: new DateTime(2026, 11, 03, 10, 30, 0, DateTimeKind.Utc),
            expectedReturnDate: new DateTime(2026, 11, 12, 17, 0, 0, DateTimeKind.Utc)
        );

        await _context.Borrowings.AddRangeAsync(new[] { b1, b2, b3, b4 }, ct);
        await _context.SaveChangesAsync(ct);

        return Ok(new
        {
            message = "Database successfully reset to Section 3 controlled dataset.",
            students = new[] { s1.Id, s2.Id, s3.Id, s4.Id },
            equipment = new[] { e1.Id, e2.Id, e3.Id, e4.Id, e5.Id, e6.Id, e7.Id }
        });
    }
}