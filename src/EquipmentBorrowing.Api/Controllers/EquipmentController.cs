using EquipmentBorrowing.Api.DTOs;
using EquipmentBorrowing.Application.Interfaces;
using EquipmentBorrowing.Application.Services;
using Microsoft.AspNetCore.Mvc;

namespace EquipmentBorrowing.Api.Controllers;

[ApiController]
[Route("api/v1/equipment")]
[Produces("application/json")]
public class EquipmentController : ControllerBase
{
    private readonly IEquipmentRepository _equipmentRepository;
    private readonly IBorrowingRepository _borrowingRepository;
    private readonly IStudentRepository _studentRepository;
    private readonly EquipmentManagementService _equipmentService;

    public EquipmentController(
        IEquipmentRepository equipmentRepository,
        IBorrowingRepository borrowingRepository,
        IStudentRepository studentRepository,
        EquipmentManagementService equipmentService)
    {
        _equipmentRepository = equipmentRepository;
        _borrowingRepository = borrowingRepository;
        _studentRepository = studentRepository;
        _equipmentService = equipmentService;
    }

    // API-01: GET /api/v1/equipment?available=true
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<EquipmentResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<EquipmentResponseDto>>> GetAll([FromQuery] string? available, CancellationToken ct)
    {
        bool? filterAvailable = null;
        if (!string.IsNullOrWhiteSpace(available))
        {
            if (bool.TryParse(available, out bool parsed))
            {
                filterAvailable = parsed;
            }
            else
            {
                return BadRequest(new ErrorResponseDto("INVALID_QUERY", "The 'available' query parameter must be a valid boolean ('true' or 'false')."));
            }
        }

        var items = filterAvailable.HasValue && filterAvailable.Value
            ? await _equipmentRepository.GetAvailableAsync(ct)
            : await _equipmentRepository.GetAllAsync(ct);

        if (filterAvailable.HasValue && !filterAvailable.Value)
        {
            items = items.Where(e => !e.IsAvailable).ToList();
        }

        var response = items.Select(e => new EquipmentResponseDto(
            e.Id,
            e.AssetTag,
            e.Name,
            e.Description,
            e.IsAvailable)).ToList();

        return Ok(response);
    }

    // API-07: GET /api/v1/equipment/{id}
    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(EquipmentResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EquipmentResponseDto>> GetById(int id, CancellationToken ct)
    {
        var item = await _equipmentRepository.GetByIdAsync(id, ct);
        if (item is null)
        {
            return NotFound(new ErrorResponseDto("NOT_FOUND", $"Equipment with ID {id} was not found."));
        }

        return Ok(new EquipmentResponseDto(
            item.Id,
            item.AssetTag,
            item.Name,
            item.Description,
            item.IsAvailable));
    }

    // API-08: POST /api/v1/equipment
    [HttpPost]
    [ProducesResponseType(typeof(EquipmentResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<EquipmentResponseDto>> Create([FromBody] CreateEquipmentRequestDto request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.EquipmentCode) || string.IsNullOrWhiteSpace(request.Name))
        {
            return BadRequest(new ErrorResponseDto("INVALID_INPUT", "Equipment code and name cannot be blank."));
        }

        var result = await _equipmentService.RegisterEquipmentAsync(request.EquipmentCode, request.Name, request.Description, ct);
        if (!result.Succeeded || result.Equipment is null)
        {
            return Conflict(new ErrorResponseDto("DUPLICATE_EQUIPMENT", result.Message));
        }

        var dto = new EquipmentResponseDto(
            result.Equipment.Id,
            result.Equipment.AssetTag,
            result.Equipment.Name,
            result.Equipment.Description,
            result.Equipment.IsAvailable);

        return CreatedAtAction(nameof(GetById), new { id = dto.Id }, dto);
    }

    // API-09: PUT /api/v1/equipment/{id}
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(EquipmentResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<EquipmentResponseDto>> Update(int id, [FromBody] UpdateEquipmentRequestDto request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.EquipmentCode) || string.IsNullOrWhiteSpace(request.Name))
        {
            return BadRequest(new ErrorResponseDto("INVALID_INPUT", "Equipment code and name cannot be blank."));
        }

        var existing = await _equipmentRepository.GetByIdAsync(id, ct);
        if (existing is null)
        {
            return NotFound(new ErrorResponseDto("NOT_FOUND", $"Equipment with ID {id} was not found."));
        }

        var result = await _equipmentService.UpdateEquipmentInfoAsync(id, request.EquipmentCode, request.Name, request.Description, ct);
        if (!result.Succeeded || result.Equipment is null)
        {
            return Conflict(new ErrorResponseDto("UPDATE_CONFLICT", result.Message));
        }

        return Ok(new EquipmentResponseDto(
            result.Equipment.Id,
            result.Equipment.AssetTag,
            result.Equipment.Name,
            result.Equipment.Description,
            result.Equipment.IsAvailable));
    }

    // API-16: GET /api/v1/equipment/{id}/borrowings
    [HttpGet("{id:int}/borrowings")]
    [ProducesResponseType(typeof(IReadOnlyList<BorrowingResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<BorrowingResponseDto>>> GetEquipmentHistory(int id, CancellationToken ct)
    {
        var item = await _equipmentRepository.GetByIdAsync(id, ct);
        if (item is null)
        {
            return NotFound(new ErrorResponseDto("NOT_FOUND", $"Equipment with ID {id} was not found."));
        }

        var borrowings = await _borrowingRepository.GetByEquipmentIdAsync(id, ct);
        var response = new List<BorrowingResponseDto>();

        foreach (var b in borrowings)
        {
            var student = await _studentRepository.GetByIdAsync(b.StudentId, ct);
            response.Add(new BorrowingResponseDto(
                b.Id,
                b.StudentId,
                b.EquipmentId,
                b.DateBorrowed,
                b.ExpectedReturnDate,
                b.DateReturned,
                b.Status.ToString(),
                StudentName: student?.FullName,
                StudentNumber: student?.StudentNumber,
                EquipmentName: item.Name,
                EquipmentCode: item.AssetTag));
        }

        return Ok(response);
    }
}