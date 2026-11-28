using EquipmentBorrowing.Api.DTOs;
using EquipmentBorrowing.Application.Interfaces;
using EquipmentBorrowing.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace EquipmentBorrowing.Api.Controllers;

[ApiController]
[Route("api/v1/students")]
public class StudentsController : ControllerBase
{
    private readonly IStudentRepository _studentRepo;
    private readonly StudentService _studentService;
    private readonly IBorrowingRepository _borrowingRepo;

    public StudentsController(
        IStudentRepository studentRepo,
        StudentService studentService,
        IBorrowingRepository borrowingRepo)
    {
        _studentRepo = studentRepo;
        _studentService = studentService;
        _borrowingRepo = borrowingRepo;
    }

    // API-02: GET /api/v1/students?search={term}
    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] string? search, CancellationToken ct)
    {
        var students = await _studentRepo.GetAllAsync(ct);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            students = students.Where(s =>
                s.Name.Contains(term, StringComparison.OrdinalIgnoreCase) ||
                s.StudentNumber.Contains(term, StringComparison.OrdinalIgnoreCase)
            ).ToList();
        }

        var response = students.Select(s => new StudentResponse(
            s.Id,
            s.StudentNumber,
            s.Name,
            s.ContactInfo,
            s.IsEligible
        ));

        return Ok(response);
    }

    // API-03: GET /api/v1/students/{id}
    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetById(int id, CancellationToken ct)
    {
        var student = await _studentRepo.GetByIdAsync(id, ct);
        if (student == null)
            return NotFound(new ErrorResponse("STUDENT_NOT_FOUND", $"Student with ID {id} was not found."));

        return Ok(new StudentResponse(student.Id, student.StudentNumber, student.Name, student.ContactInfo, student.IsEligible));
    }

    // API-04: POST /api/v1/students
    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateStudentRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.StudentNumber) || string.IsNullOrWhiteSpace(req.FullName))
            return BadRequest(new ErrorResponse("INVALID_INPUT", "Student number and full name are required."));

        var result = await _studentService.RegisterStudentAsync(req.StudentNumber, req.FullName, req.Contact, ct);
        if (!result.Success)
            return Conflict(new ErrorResponse("DUPLICATE_STUDENT_NUMBER", result.Message));

        var created = await _studentRepo.GetByStudentNumberAsync(req.StudentNumber, ct);
        if (created == null)
            return StatusCode(500, new ErrorResponse("INTERNAL_ERROR", "Failed to retrieve registered student."));

        var response = new StudentResponse(created.Id, created.StudentNumber, created.Name, created.ContactInfo, created.IsEligible);
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, response);
    }

    // API-05: PUT /api/v1/students/{id}
    [HttpPut("{id:int}")]
    public async Task<IActionResult> Update(int id, [FromBody] UpdateStudentRequest req, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(req.StudentNumber) || string.IsNullOrWhiteSpace(req.FullName))
            return BadRequest(new ErrorResponse("INVALID_INPUT", "Student number and full name are required."));

        var existing = await _studentRepo.GetByIdAsync(id, ct);
        if (existing == null)
            return NotFound(new ErrorResponse("STUDENT_NOT_FOUND", $"Student with ID {id} was not found."));

        var result = await _studentService.UpdateStudentAsync(id, req.StudentNumber, req.FullName, req.Contact, ct);
        if (!result.Success)
            return Conflict(new ErrorResponse("DUPLICATE_STUDENT_NUMBER", result.Message));

        var updated = await _studentRepo.GetByIdAsync(id, ct);
        return Ok(new StudentResponse(updated!.Id, updated.StudentNumber, updated.Name, updated.ContactInfo, updated.IsEligible));
    }

    // API-06: PATCH /api/v1/students/{id}/eligibility
    [HttpPatch("{id:int}/eligibility")]
    public async Task<IActionResult> UpdateEligibility(int id, [FromBody] UpdateEligibilityRequest req, CancellationToken ct)
    {
        var existing = await _studentRepo.GetByIdAsync(id, ct);
        if (existing == null)
            return NotFound(new ErrorResponse("STUDENT_NOT_FOUND", $"Student with ID {id} was not found."));

        var result = await _studentService.ChangeEligibilityAsync(id, req.IsEligible, ct);
        if (!result.Success)
            return BadRequest(new ErrorResponse("UPDATE_FAILED", result.Message));

        var updated = await _studentRepo.GetByIdAsync(id, ct);
        return Ok(new StudentResponse(updated!.Id, updated.StudentNumber, updated.Name, updated.ContactInfo, updated.IsEligible));
    }

    // API-15: GET /api/v1/students/{id}/borrowings
    [HttpGet("{id:int}/borrowings")]
    public async Task<IActionResult> GetBorrowingHistory(int id, CancellationToken ct)
    {
        var student = await _studentRepo.GetByIdAsync(id, ct);
        if (student == null)
            return NotFound(new ErrorResponse("STUDENT_NOT_FOUND", $"Student with ID {id} was not found."));

        var history = await _borrowingRepo.GetHistoryByStudentIdAsync(id, ct);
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