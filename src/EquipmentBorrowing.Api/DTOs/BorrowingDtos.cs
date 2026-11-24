namespace EquipmentBorrowing.Api.DTOs;

public sealed record BorrowingResponseDto(
    int Id,
    int StudentId,
    int EquipmentId,
    DateOnly BorrowedDate,
    DateOnly ExpectedReturnDate,
    DateOnly? ReturnedDate,
    string Status,
    string? StudentName = null,
    string? StudentNumber = null,
    string? EquipmentName = null,
    string? EquipmentCode = null);

public sealed record SingleBorrowRequestDto(
    int StudentId,
    int EquipmentId,
    DateOnly ExpectedReturnDate);

public sealed record CheckoutMultipleRequestDto(
    int StudentId,
    IReadOnlyList<int> EquipmentIds,
    DateOnly ExpectedReturnDate);

public sealed record CheckoutMultipleResponseDto(
    IReadOnlyList<BorrowingResponseDto> Borrowings);