using EquipmentBorrowing.Api.DTOs;
using EquipmentBorrowing.Application.Interfaces;
using EquipmentBorrowing.Application.Services;
using EquipmentBorrowing.Domain;
using Microsoft.AspNetCore.Mvc;

namespace EquipmentBorrowing.Api.Controllers;

[ApiController]
[Route("api/v1")]
[Produces("application/json")]
public class BorrowingsController : ControllerBase
{
    private readonly IBorrowingRepository _borrowingRepository;
    private readonly IStudentRepository _studentRepository;
    private readonly IEquipmentRepository _equipmentRepository;
    private readonly BorrowEquipmentService _borrowService;
    private readonly ReturnEquipmentService _returnService;
    private readonly CheckOutMultipleEquipmentService _multiCheckoutService;
    private readonly TimeProvider _timeProvider;

    public BorrowingsController(
        IBorrowingRepository borrowingRepository,
        IStudentRepository studentRepository,
        IEquipmentRepository equipmentRepository,
        BorrowEquipmentService borrowService,
        ReturnEquipmentService returnService,
        CheckOutMultipleEquipmentService multiCheckoutService,
        TimeProvider timeProvider)
    {
        _borrowingRepository = borrowingRepository;
        _studentRepository = studentRepository;
        _equipmentRepository = equipmentRepository;
        _borrowService = borrowService;
        _returnService = returnService;
        _multiCheckoutService = multiCheckoutService;
        _timeProvider = timeProvider;
    }

    // API-10: POST /api/v1/borrowings
    [HttpPost("borrowings")]
    [ProducesResponseType(typeof(BorrowingResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<BorrowingResponseDto>> IssueSingle([FromBody] SingleBorrowRequestDto request, CancellationToken ct)
    {
        DateOnly today = DateOnly.FromDateTime(_timeProvider.GetLocalNow().LocalDateTime);
        if (request.ExpectedReturnDate <= today)
        {
            return BadRequest(new ErrorResponseDto("INVALID_RETURN_DATE", "Expected return date must be later than the checkout date."));
        }

        var student = await _studentRepository.GetByIdAsync(request.StudentId, ct);
        if (student is null)
        {
            return NotFound(new ErrorResponseDto("STUDENT_NOT_FOUND", $"Student with ID {request.StudentId} was not found."));
        }

        var equip = await _equipmentRepository.GetByIdAsync(request.EquipmentId, ct);
        if (equip is null)
        {
            return NotFound(new ErrorResponseDto("EQUIPMENT_NOT_FOUND", $"Equipment with ID {request.EquipmentId} was not found."));
        }

        var req = new BorrowEquipmentRequest(request.StudentId, request.EquipmentId, today, request.ExpectedReturnDate);
        var result = await _borrowService.BorrowAsync(req, ct);

        if (!result.Succeeded || result.Borrowing is null)
        {
            return Conflict(new ErrorResponseDto("BORROW_REJECTED", result.Message ?? "Borrowing request could not be processed."));
        }

        var dto = new BorrowingResponseDto(
            result.Borrowing.Id,
            result.Borrowing.StudentId,
            result.Borrowing.EquipmentId,
            result.Borrowing.DateBorrowed,
            result.Borrowing.ExpectedReturnDate,
            result.Borrowing.DateReturned,
            result.Borrowing.Status.ToString(),
            StudentName: student.FullName,
            StudentNumber: student.StudentNumber,
            EquipmentName: equip.Name,
            EquipmentCode: equip.AssetTag);

        return CreatedAtAction(nameof(GetById), new { id = dto.Id }, dto);
    }

    // API-11: POST /api/v1/checkout-requests (Atomic Multi-Item Checkout)
    [HttpPost("checkout-requests")]
    [ProducesResponseType(typeof(CheckoutMultipleResponseDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CheckoutMultipleResponseDto>> IssueMultiple([FromBody] CheckoutMultipleRequestDto request, CancellationToken ct)
    {
        DateOnly today = DateOnly.FromDateTime(_timeProvider.GetLocalNow().LocalDateTime);
        if (request.ExpectedReturnDate <= today)
        {
            return BadRequest(new ErrorResponseDto("INVALID_RETURN_DATE", "Expected return date must be later than the checkout date."));
        }

        if (request.EquipmentIds == null || request.EquipmentIds.Count < 2 || request.EquipmentIds.Distinct().Count() != request.EquipmentIds.Count)
        {
            return BadRequest(new ErrorResponseDto("INVALID_EQUIPMENT_COUNT", "Multi-item checkout requires at least two distinct equipment items without duplicates."));
        }

        var student = await _studentRepository.GetByIdAsync(request.StudentId, ct);
        if (student is null)
        {
            return NotFound(new ErrorResponseDto("STUDENT_NOT_FOUND", $"Student with ID {request.StudentId} was not found."));
        }

        foreach (int equipId in request.EquipmentIds.Distinct())
        {
            var item = await _equipmentRepository.GetByIdAsync(equipId, ct);
            if (item is null)
            {
                return NotFound(new ErrorResponseDto("EQUIPMENT_NOT_FOUND", $"Equipment item with ID {equipId} does not exist."));
            }
        }

        var multiReq = new CheckOutMultipleRequest(request.StudentId, request.EquipmentIds, today, request.ExpectedReturnDate);
        var result = await _multiCheckoutService.CheckOutAsync(multiReq, ct);

        if (!result.Succeeded)
        {
            return Conflict(new ErrorResponseDto("CHECKOUT_REJECTED", result.Message));
        }

        var responseBorrowings = new List<BorrowingResponseDto>();
        foreach (var b in result.Borrowings)
        {
            var equip = await _equipmentRepository.GetByIdAsync(b.EquipmentId, ct);
            responseBorrowings.Add(new BorrowingResponseDto(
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

        return StatusCode(StatusCodes.Status201Created, new CheckoutMultipleResponseDto(responseBorrowings));
    }

    // API-12: POST /api/v1/borrowings/{id}/return
    [HttpPost("borrowings/{id:int}/return")]
    [ProducesResponseType(typeof(BorrowingResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status409Conflict)]
    public async Task<ActionResult<BorrowingResponseDto>> ReturnBorrowing(int id, [FromBody] object? emptyBody, CancellationToken ct)
    {
        var borrowing = await _borrowingRepository.GetByIdAsync(id, ct);
        if (borrowing is null)
        {
            return NotFound(new ErrorResponseDto("NOT_FOUND", $"Borrowing with ID {id} was not found."));
        }

        if (borrowing.Status == BorrowingStatus.Returned)
        {
            return Conflict(new ErrorResponseDto("ALREADY_RETURNED", $"Borrowing #{id} has already been returned."));
        }

        DateOnly today = DateOnly.FromDateTime(_timeProvider.GetLocalNow().LocalDateTime);
        var req = new ReturnEquipmentRequest(id, today);
        var result = await _returnService.ReturnAsync(req, ct);

        if (!result.Succeeded || result.Borrowing is null)
        {
            return Conflict(new ErrorResponseDto("RETURN_FAILED", result.Message ?? "Return could not be processed."));
        }

        var student = await _studentRepository.GetByIdAsync(result.Borrowing.StudentId, ct);
        var equip = await _equipmentRepository.GetByIdAsync(result.Borrowing.EquipmentId, ct);

        return Ok(new BorrowingResponseDto(
            result.Borrowing.Id,
            result.Borrowing.StudentId,
            result.Borrowing.EquipmentId,
            result.Borrowing.DateBorrowed,
            result.Borrowing.ExpectedReturnDate,
            result.Borrowing.DateReturned,
            result.Borrowing.Status.ToString(),
            StudentName: student?.FullName,
            StudentNumber: student?.StudentNumber,
            EquipmentName: equip?.Name,
            EquipmentCode: equip?.AssetTag));
    }

    // API-13: GET /api/v1/borrowings/{id}
    [HttpGet("borrowings/{id:int}")]
    [ProducesResponseType(typeof(BorrowingResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status404NotFound)]
    public async Task<ActionResult<BorrowingResponseDto>> GetById(int id, CancellationToken ct)
    {
        var borrowing = await _borrowingRepository.GetByIdAsync(id, ct);
        if (borrowing is null)
        {
            return NotFound(new ErrorResponseDto("NOT_FOUND", $"Borrowing with ID {id} was not found."));
        }

        var student = await _studentRepository.GetByIdAsync(borrowing.StudentId, ct);
        var equip = await _equipmentRepository.GetByIdAsync(borrowing.EquipmentId, ct);

        return Ok(new BorrowingResponseDto(
            borrowing.Id,
            borrowing.StudentId,
            borrowing.EquipmentId,
            borrowing.DateBorrowed,
            borrowing.ExpectedReturnDate,
            borrowing.DateReturned,
            borrowing.Status.ToString(),
            StudentName: student?.FullName,
            StudentNumber: student?.StudentNumber,
            EquipmentName: equip?.Name,
            EquipmentCode: equip?.AssetTag));
    }

    // API-14: GET /api/v1/borrowings?search=...&status=Active|Returned|All&sort=borrowedDate|expectedReturnDate&direction=asc|desc
    [HttpGet("borrowings")]
    [ProducesResponseType(typeof(IReadOnlyList<BorrowingResponseDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponseDto), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<BorrowingResponseDto>>> SearchBorrowings(
        [FromQuery] string? search,
        [FromQuery] string status = "All",
        [FromQuery] string sort = "borrowedDate",
        [FromQuery] string direction = "asc",
        CancellationToken ct = default)
    {
        BorrowingStatus? statusFilter = null;
        if (!string.Equals(status, "All", StringComparison.OrdinalIgnoreCase))
        {
            if (Enum.TryParse<BorrowingStatus>(status, true, out var parsedStatus))
            {
                statusFilter = parsedStatus;
            }
            else
            {
                return BadRequest(new ErrorResponseDto("INVALID_STATUS", "Status must be 'Active', 'Returned', or 'All'."));
            }
        }

        bool ascending = string.Equals(direction, "asc", StringComparison.OrdinalIgnoreCase);
        if (!ascending && !string.Equals(direction, "desc", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new ErrorResponseDto("INVALID_DIRECTION", "Direction must be 'asc' or 'desc'."));
        }

        if (!string.Equals(sort, "borrowedDate", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(sort, "expectedReturnDate", StringComparison.OrdinalIgnoreCase))
        {
            return BadRequest(new ErrorResponseDto("INVALID_SORT", "Sort must be 'borrowedDate' or 'expectedReturnDate'."));
        }

        var borrowings = await _borrowingRepository.SearchAsync(search, statusFilter, sort, ascending, ct);
        var response = new List<BorrowingResponseDto>();

        foreach (var b in borrowings)
        {
            var student = await _studentRepository.GetByIdAsync(b.StudentId, ct);
            var equip = await _equipmentRepository.GetByIdAsync(b.EquipmentId, ct);

            // In-memory filter on joined names if search was provided
            if (!string.IsNullOrWhiteSpace(search))
            {
                string term = search.Trim().ToLowerInvariant();
                bool matches = (student?.FullName.ToLowerInvariant().Contains(term) ?? false) ||
                               (student?.StudentNumber.ToLowerInvariant().Contains(term) ?? false) ||
                               (equip?.Name.ToLowerInvariant().Contains(term) ?? false);
                if (!matches) continue;
            }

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
                EquipmentName: equip?.Name,
                EquipmentCode: equip?.AssetTag));
        }

        return Ok(response);
    }
}