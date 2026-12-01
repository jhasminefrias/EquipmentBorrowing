using EquipmentBorrowing.Api.DTOs;
using EquipmentBorrowing.Application.Interfaces;
using EquipmentBorrowing.Application.Services;
using EquipmentBorrowing.Domain;
using Microsoft.AspNetCore.Mvc;

namespace EquipmentBorrowing.Api.Controllers;

[ApiController]
[Route("api/v1/students")]
[Produces("application/json")]
public class StudentsController : ControllerBase
{
    private readonly IStudentRepository _studentRepository;
    private readonly IBorrowingRepository _borrowingRepository;
    private readonly IEquipmentRepository _equipmentRepository;
    private readonly StudentManagementService _studentService;

    public StudentsController(
        IStudentRepository studentRepository,
        IBorrowingRepository borrowingRepository,
        IEquipmentRepository equipmentRepository,
        StudentManagementService studentService)
    {
        _studentRepository = studentRepository;
        _borrowingRepository = borrowingRepository;
        _equipmentRepository = equipmentRepository;
        _studentService = studentService;
    }

    // API-02: GET /api/v1/students?search=...
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<StudentResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<StudentResponseDto>>> GetAll([FromQuery] string? search, CancellationToken ct)
    {
        var students = await _studentRepository.GetAllAsync(ct);

        if (!string.IsNullOrWhiteSpace(search))
        {
            string term = search.Trim().ToLowerInvariant();
            students = students.Where(s =>
                s.FullName.ToLowerInvariant().Contains(term) ||
                s.StudentNumber.ToLowerInvariant().Contains(term)).ToList();
        }

        var response = students.Select(s => new StudentResponseDto(
            s.Id,
            s.StudentNumber,
            s.FullName,
            s.ContactInfo,
            s.IsAllowedToBorrow)).ToList();

        return Ok(response);
    }

    // API-03: GET /api/v1/students/{id}
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(StudentResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudentResponseDto>> GetById(int id, CancellationToken ct)
    {
        var student = await _studentRepository.GetByIdAsync(id, ct);
        if (student is null)
        {
            return NotFound(new ErrorResponseDto("NOT_FOUND", $"Student with ID {id} was not found."));
        }

        return Ok(new StudentResponseDto(
            student.Id,
            student.StudentNumber,
            student.FullName,
            student.ContactInfo,
            student.IsAllowedToBorrow));
    }

    // API-04: POST /api/v1/students
    [HttpPost]
    [ProducesResponseType(typeof(StudentResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StudentResponseDto>> Create([FromBody] CreateStudentRequestDto request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.StudentNumber) || string.IsNullOrWhiteSpace(request.FullName))
        {
            return BadRequest(new ErrorResponseDto("INVALID_INPUT", "Student number and full name cannot be empty."));
        }

        var result = await _studentService.RegisterStudentAsync(request.StudentNumber, request.FullName, request.Contact, ct);
        if (!result.Succeeded || result.Student is null)
        {
            return Conflict(new ErrorResponseDto("DUPLICATE_STUDENT", result.Message));
        }

        var dto = new StudentResponseDto(
            result.Student.Id,
            result.Student.StudentNumber,
            result.Student.FullName,
            result.Student.ContactInfo,
            result.Student.IsAllowedToBorrow);

        return CreatedAtAction(nameof(GetById), new { id = dto.Id }, dto);
    }

    // API-05: PUT /api/v1/students/{id}
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(StudentResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StudentResponseDto>> Update(int id, [FromBody] UpdateStudentRequestDto request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.StudentNumber) || string.IsNullOrWhiteSpace(request.FullName))
        {
            return BadRequest(new ErrorResponseDto("INVALID_INPUT", "Student number and full name cannot be blank."));
        }

        var existing = await _studentRepository.GetByIdAsync(id, ct);
        if (existing is null)
        {
            return NotFound(new ErrorResponseDto("NOT_FOUND", $"Student with ID {id} was not found."));
        }

        var result = await _studentService.UpdateStudentInfoAsync(id, request.StudentNumber, request.FullName, request.Contact, ct);
        if (!result.Succeeded || result.Student is null)
        {
            return Conflict(new ErrorResponseDto("UPDATE_CONFLICT", result.Message));
        }

        return Ok(new StudentResponseDto(
            result.Student.Id,
            result.Student.StudentNumber,
            result.Student.FullName,
            result.Student.ContactInfo,
            result.Student.IsAllowedToBorrow));
    }

    // API-06: PATCH /api/v1/students/{id}/eligibility
    [HttpPatch("{id:int}/eligibility")]
    [ProducesResponseType(typeof(StudentResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudentResponseDto>> ChangeEligibility(int id, [FromBody] ChangeEligibilityRequestDto request, CancellationToken ct)
    {
        var existing = await _studentRepository.GetByIdAsync(id, ct);
        if (existing is null)
        {
            return NotFound(new ErrorResponseDto("NOT_FOUND", $"Student with ID {id} was not found."));
        }

        var result = await _studentService.ChangeEligibilityAsync(id, request.IsEligible, ct);
        var student = await _studentRepository.GetByIdAsync(id, ct) ?? existing;

        return Ok(new StudentResponseDto(
            student.Id,
            student.StudentNumber,
            student.FullName,
            student.ContactInfo,
            student.IsAllowedToBorrow));
    }

    // API-15: GET /api/v1/students/{id}/borrowings
    [HttpGet("{id:int}/borrowings")]
    [ProducesResponseType(typeof(IReadOnlyList<BorrowingResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<BorrowingResponseDto>>> GetStudentHistory(int id, CancellationToken ct)
    {
        var student = await _studentRepository.GetByIdAsync(id, ct);
        if (student is null)
        {
            return NotFound(new ErrorResponseDto("NOT_FOUND", $"Student with ID {id} was not found."));
        }

        var borrowings = await _borrowingRepository.GetByStudentIdAsync(id, ct);
        var response = new List<BorrowingResponseDto>();

        foreach (var b in borrowings)
        {
            var equip = await _equipmentRepository.GetByIdAsync(b.EquipmentId, ct);
            response.Add(new BorrowingResponseDto(
                b.Id,
                b.StudentId,
                b.EquipmentId,
                b.DateBorrowed,
                b.ExpectedReturnDate,
                b.DateReturned,
                b.Status.ToString(),
                StudentName: student.FullName,
                StudentNumber: student.StudentNumber,
                EquipmentName: equip?.Name,
                EquipmentCode: equip?.AssetTag));
        }

        return Ok(response);
    }
}