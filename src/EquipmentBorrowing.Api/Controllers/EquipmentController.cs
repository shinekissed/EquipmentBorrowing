using EquipmentBorrowing.Api.DTOs;
using EquipmentBorrowing.Application.Interfaces;
using EquipmentBorrowing.Application.Services;
using EquipmentBorrowing.Domain;
using Microsoft.AspNetCore.Mvc;

namespace EquipmentBorrowing.Api.Controllers;

[ApiController]
[Route("api/v1/equipment")]
public class EquipmentController : ControllerBase
{
    private readonly IEquipmentRepository _equipmentRepo;
    private readonly EquipmentService _equipmentService;
    private readonly IBorrowingRepository _borrowingRepo;

    public EquipmentController(
        IEquipmentRepository equipmentRepo,
        EquipmentService equipmentService,
        IBorrowingRepository borrowingRepo)
    {
        _equipmentRepo = equipmentRepo;
        _equipmentService = equipmentService;
        _borrowingRepo = borrowingRepo;
    }

    // API-01: GET /api/v1/equipment?available=true
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? available, CancellationToken ct)
    {
        bool? filterAvailable = null;
        if (!string.IsNullOrEmpty(available))
        {
            if (bool.TryParse(available, out var parsed))
            {
                filterAvailable = parsed;
            }
            else
            {
                return BadRequest(new ErrorResponse("INVALID_BOOLEAN", "Query parameter 'available' must be 'true' or 'false'."));
            }
        }

        var list = await _equipmentRepo.GetAllAsync(ct);
        if (filterAvailable.HasValue)
        {
            list = list.Where(e => e.IsAvailable == filterAvailable.Value).ToList();
        }

        var response = list.Select(e => new EquipmentResponse(
            e.Id,
            e.Identifier,
            e.Name,
            e.Description,
            e.IsAvailable
        ));

        return Ok(response);
    }

    // API-07: GET /api/v1/equipment/{id}
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        var item = await _equipmentRepo.GetByIdAsync(id, ct);
        if (item == null)
            return NotFound(new ErrorResponse("EQUIPMENT_NOT_FOUND", $"Equipment with ID {id} was not found."));

        return Ok(new EquipmentResponse(item.Id, item.Identifier, item.Name, item.Description, item.IsAvailable));
    }

    // API-08: POST /api/v1/equipment
    [HttpPost]
    [ProducesResponseType<EquipmentResponse>(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<ErrorResponse>(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> Create([FromBody] CreateEquipmentRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.EquipmentCode) || string.IsNullOrWhiteSpace(req.Name))
            return BadRequest(new ErrorResponse("INVALID_INPUT", "Equipment code and name are required."));

        var result = await _equipmentService.RegisterEquipmentAsync(req.EquipmentCode, req.Name, req.Description, ct);
        if (!result.Success)
            return Conflict(new ErrorResponse("DUPLICATE_CODE", result.Message));

        var created = await _equipmentRepo.GetByIdentifierAsync(req.EquipmentCode, ct);
        if (created == null)
            return StatusCode(500, new ErrorResponse("INTERNAL_ERROR", "Failed to retrieve created equipment."));

        var response = new EquipmentResponse(created.Id, created.Identifier, created.Name, created.Description, created.IsAvailable);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, response);
    }

    // API-09: PUT /api/v1/equipment/{id}
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateEquipmentRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.EquipmentCode) || string.IsNullOrWhiteSpace(req.Name))
            return BadRequest(new ErrorResponse("INVALID_INPUT", "Equipment code and name are required."));

        var existing = await _equipmentRepo.GetByIdAsync(id, ct);
        if (existing == null)
            return NotFound(new ErrorResponse("EQUIPMENT_NOT_FOUND", $"Equipment with ID {id} was not found."));

        var result = await _equipmentService.UpdateEquipmentAsync(id, req.EquipmentCode, req.Name, req.Description, ct);
        if (!result.Success)
            return Conflict(new ErrorResponse("DUPLICATE_CODE", result.Message));

        var updated = await _equipmentRepo.GetByIdAsync(id, ct);
        return Ok(new EquipmentResponse(updated!.Id, updated.Identifier, updated.Name, updated.Description, updated.IsAvailable));
    }

    // API-16: GET /api/v1/equipment/{id}/borrowings
    [HttpGet("{id:int}/borrowings")]
    public async Task<IActionResult> GetBorrowingHistory(int id, CancellationToken ct)
    {
        var item = await _equipmentRepo.GetByIdAsync(id, ct);
        if (item == null)
            return NotFound(new ErrorResponse("EQUIPMENT_NOT_FOUND", $"Equipment with ID {id} was not found."));

        var history = await _borrowingRepo.GetHistoryByEquipmentIdAsync(id, ct);
        var response = history.Select(h => new BorrowingResponse(
            h.Id,
            h.StudentId,
            h.StudentNumber,
            h.StudentName,
            h.EquipmentId,
            h.EquipmentIdentifier,
            h.EquipmentName,
            h.DateBorrowed.ToString("yyyy-MM-dd"),
            h.ExpectedReturnDate.ToString("yyyy-MM-dd"),
            h.ActualReturnDate?.ToString("yyyy-MM-dd"),
            h.Status.ToString()
        ));

        return Ok(response);
    }
}