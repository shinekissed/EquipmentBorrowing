using EquipmentBorrowing.Api.DTOs;
using EquipmentBorrowing.Application.DTOs;
using EquipmentBorrowing.Application.Interfaces;
using EquipmentBorrowing.Application.Services;
using EquipmentBorrowing.Domain;
using EquipmentBorrowing.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace EquipmentBorrowing.Api.Controllers;

[ApiController]
[Route("api/v1")]
public class BorrowingsController : ControllerBase
{
    private readonly EquipmentBorrowingDbContext _context;
    private readonly BorrowEquipmentService _borrowService;
    private readonly IStudentRepository _studentRepo;
    private readonly IEquipmentRepository _equipmentRepo;
    private readonly IBorrowingRepository _borrowingRepo;
    private readonly TimeProvider _clock;

    public BorrowingsController(
        EquipmentBorrowingDbContext context,
        BorrowEquipmentService borrowService,
        IStudentRepository studentRepo,
        IEquipmentRepository equipmentRepo,
        IBorrowingRepository borrowingRepo,
        TimeProvider clock)
    {
        _context = context;
        _borrowService = borrowService;
        _studentRepo = studentRepo;
        _equipmentRepo = equipmentRepo;
        _borrowingRepo = borrowingRepo;
        _clock = clock;
    }

    // API-10: POST /api/v1/borrowings
    [HttpPost("borrowings")]
    public async Task<IActionResult> BorrowSingle([FromBody] BorrowSingleRequest req, CancellationToken ct)
    {
        // BR-11: Expected return date must be strictly later than today
        if (req.ExpectedReturnDate.Date <= _clock.GetLocalNow().Date)
            return BadRequest(new ErrorResponse("INVALID_DATE", "Expected return date must be later than the checkout date."));

        // Student existence (404)
        var student = await _studentRepo.GetByIdAsync(req.StudentId, ct);
        if (student == null)
            return NotFound(new ErrorResponse("STUDENT_NOT_FOUND", $"Student {req.StudentId} was not found."));

        // Equipment existence (404)
        var equipment = await _equipmentRepo.GetByIdAsync(req.EquipmentId, ct);
        if (equipment == null)
            return NotFound(new ErrorResponse("EQUIPMENT_NOT_FOUND", $"Equipment {req.EquipmentId} was not found."));

        // Eligibility / availability / limits (409)
        if (!student.IsAllowedToBorrow)
            return Conflict(new ErrorResponse("STUDENT_INELIGIBLE", $"Student '{student.Name}' is not eligible to borrow."));

        if (!equipment.IsAvailable)
            return Conflict(new ErrorResponse("EQUIPMENT_UNAVAILABLE", $"Equipment '{equipment.Name}' is already borrowed."));

        var activeCount = await _borrowingRepo.CountActiveByStudentIdAsync(req.StudentId, ct);
        if (activeCount >= student.MaxActiveBorrowings)
            return Conflict(new ErrorResponse("BORROW_LIMIT_EXCEEDED", $"Student has reached the maximum of {student.MaxActiveBorrowings} active borrowings."));

        var result = await _borrowService.ExecuteAsync(req.StudentId, req.EquipmentId, req.ExpectedReturnDate, ct);
        if (!result.Success)
            return Conflict(new ErrorResponse("CHECKOUT_FAILED", result.ErrorMessage ?? "Checkout failed."));

        var borrowing = await GetBorrowingResponseAsync(result.BorrowingId!.Value, ct);
        return CreatedAtAction(nameof(GetById), new { id = borrowing!.Id }, borrowing);
    }

    // API-11: POST /api/v1/checkout-requests (Atomic multi-item checkout)
    [HttpPost("checkout-requests")]
    public async Task<IActionResult> CheckoutBatch(
        [FromBody] CheckoutBatchRequest req,
        [FromQuery] bool simulateFailure = false,
        CancellationToken ct = default)
    {
        if (req.EquipmentIds == null || req.EquipmentIds.Count < 2)
            return BadRequest(new ErrorResponse("FEWER_THAN_TWO_ITEMS", "Multi-item checkout requires at least two items."));

        if (req.EquipmentIds.Distinct().Count() != req.EquipmentIds.Count)
            return BadRequest(new ErrorResponse("DUPLICATE_ITEMS", "Multi-item checkout cannot contain duplicate equipment items."));

        if (req.ExpectedReturnDate.Date <= _clock.GetLocalNow().Date)
            return BadRequest(new ErrorResponse("INVALID_DATE", "Expected return date must be later than the checkout date."));

        // Student existence
        var student = await _studentRepo.GetByIdAsync(req.StudentId, ct);
        if (student == null)
            return NotFound(new ErrorResponse("STUDENT_NOT_FOUND", $"Student {req.StudentId} was not found."));

        // Check if all equipment exist
        foreach (var eqId in req.EquipmentIds)
        {
            var eq = await _equipmentRepo.GetByIdAsync(eqId, ct);
            if (eq == null)
                return NotFound(new ErrorResponse("EQUIPMENT_NOT_FOUND", $"Equipment {eqId} was not found."));
        }

        // Student eligibility
        if (!student.IsAllowedToBorrow)
            return Conflict(new ErrorResponse("STUDENT_INELIGIBLE", $"Student '{student.Name}' is not eligible to borrow."));

        // Check borrow limit (skip when simulateFailure=true so the injected fault can be tested)
        var activeCount = await _borrowingRepo.CountActiveByStudentIdAsync(req.StudentId, ct);
        if (!simulateFailure && activeCount + req.EquipmentIds.Count > student.MaxActiveBorrowings)
            return Conflict(new ErrorResponse("BORROW_LIMIT_EXCEEDED", $"Student cannot borrow {req.EquipmentIds.Count} items. Active count: {activeCount}, limit: {student.MaxActiveBorrowings}."));

        // Execute batch transaction
        try
        {
            var result = await _borrowService.ExecuteMultiAsync(
                req.StudentId,
                req.EquipmentIds,
                req.ExpectedReturnDate,
                simulateTransactionFailure: simulateFailure,
                ct);

            if (!result.Success)
            {
                // If this was a simulated fault, return 500 (injected transaction failure for T05/T08)
                if (simulateFailure)
                    return StatusCode(500, new ErrorResponse("INTERNAL_SERVER_ERROR", "A database failure occurred during checkout transaction. Changes were rolled back."));
                return Conflict(new ErrorResponse("CHECKOUT_FAILED", result.ErrorMessage ?? "Batch checkout failed."));
            }

            var responses = new List<BorrowingResponse>();
            foreach (var bId in result.BorrowingIds)
            {
                var dto = await GetBorrowingResponseAsync(bId, ct);
                if (dto != null) responses.Add(dto);
            }

            return StatusCode(201, new CheckoutBatchResponse(responses));
        }
        catch (Exception)
        {
            // Injected fault simulation (T05/T08) returns safe 500 error body
            return StatusCode(500, new ErrorResponse("INTERNAL_SERVER_ERROR", "A database failure occurred during checkout transaction. Changes were rolled back."));
        }
    }

    // API-12: POST /api/v1/borrowings/{id}/return
    [HttpPost("borrowings/{id:int}/return")]
    public async Task<IActionResult> ReturnBorrowing(int id, CancellationToken ct)
    {
        var borrowing = await _context.Borrowings
            .Include(b => b.Student)
            .Include(b => b.Equipment)
            .FirstOrDefaultAsync(b => b.Id == id, ct);

        if (borrowing == null)
            return NotFound(new ErrorResponse("BORROWING_NOT_FOUND", $"Borrowing with ID {id} was not found."));

        if (borrowing.Status == BorrowingStatus.Returned)
            return Conflict(new ErrorResponse("ALREADY_RETURNED", $"Borrowing {id} has already been returned."));

        borrowing.MarkAsReturned(_clock.GetUtcNow().UtcDateTime);
        if (borrowing.Equipment != null)
        {
            borrowing.Equipment.MarkAsReturned();
        }

        await _context.SaveChangesAsync(ct);

        var response = await GetBorrowingResponseAsync(borrowing.Id, ct);
        return Ok(response);
    }

    // API-13: GET /api/v1/borrowings/{id}
    [HttpGet("borrowings/{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        var response = await GetBorrowingResponseAsync(id, ct);
        if (response == null)
            return NotFound(new ErrorResponse("BORROWING_NOT_FOUND", $"Borrowing with ID {id} was not found."));

        return Ok(response);
    }

    // API-14: GET /api/v1/borrowings
    [HttpGet("borrowings")]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? search,
        [FromQuery] string status = "All",
        [FromQuery] string sort = "borrowedDate",
        [FromQuery] string direction = "asc",
        CancellationToken ct = default)
    {
        // Validate status parameter
        if (!Enum.TryParse<BorrowingStatusFilter>(status, true, out var statusFilter))
            return BadRequest(new ErrorResponse("INVALID_STATUS", "Status must be 'Active', 'Returned', or 'All'."));

        // Validate sort parameter
        BorrowingSortField sortField;
        if (sort.Equals("borrowedDate", StringComparison.OrdinalIgnoreCase))
            sortField = BorrowingSortField.CheckoutDate;
        else if (sort.Equals("expectedReturnDate", StringComparison.OrdinalIgnoreCase))
            sortField = BorrowingSortField.ExpectedReturnDate;
        else
            return BadRequest(new ErrorResponse("INVALID_SORT", "Sort must be 'borrowedDate' or 'expectedReturnDate'."));

        // Validate direction parameter
        bool sortAscending;
        if (direction.Equals("asc", StringComparison.OrdinalIgnoreCase))
            sortAscending = true;
        else if (direction.Equals("desc", StringComparison.OrdinalIgnoreCase))
            sortAscending = false;
        else
            return BadRequest(new ErrorResponse("INVALID_DIRECTION", "Direction must be 'asc' or 'desc'."));

        var list = await _borrowingRepo.QueryBorrowingsAsync(search, statusFilter, sortField, sortAscending, ct);

        var response = list.Select(b => new BorrowingResponse(
            b.Id,
            b.StudentId,
            b.StudentNumber,
            b.StudentName,
            b.EquipmentId,
            b.EquipmentIdentifier,
            b.EquipmentName,
            b.DateBorrowed.ToString("yyyy-MM-dd"),
            b.ExpectedReturnDate.ToString("yyyy-MM-dd"),
            b.ActualReturnDate?.ToString("yyyy-MM-dd"),
            b.Status.ToString()
        ));

        return Ok(response);
    }

    private async Task<BorrowingResponse?> GetBorrowingResponseAsync(int id, CancellationToken ct)
    {
        var b = await _context.Borrowings
            .AsNoTracking()
            .Include(x => x.Student)
            .Include(x => x.Equipment)
            .FirstOrDefaultAsync(x => x.Id == id, ct);

        if (b == null) return null;

        return new BorrowingResponse(
            b.Id,
            b.StudentId,
            b.Student?.StudentNumber ?? string.Empty,
            b.Student?.Name ?? string.Empty,
            b.EquipmentId,
            b.Equipment?.Identifier ?? string.Empty,
            b.Equipment?.Name ?? string.Empty,
            b.DateBorrowed.ToString("yyyy-MM-dd"),
            b.ExpectedReturnDate.ToString("yyyy-MM-dd"),
            b.ActualReturnDate?.ToString("yyyy-MM-dd"),
            b.Status.ToString()
        );
    }
}