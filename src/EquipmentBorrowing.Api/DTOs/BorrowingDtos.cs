using System.Text.Json.Serialization;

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

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record SingleBorrowRequestDto(
    [property: JsonRequired] int StudentId,
    [property: JsonRequired] int EquipmentId,
    [property: JsonRequired] DateOnly ExpectedReturnDate);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CheckoutMultipleRequestDto(
    [property: JsonRequired] int StudentId,
    [property: JsonRequired] IReadOnlyList<int> EquipmentIds,
    [property: JsonRequired] DateOnly ExpectedReturnDate);

public sealed record CheckoutMultipleResponseDto(
    IReadOnlyList<BorrowingResponseDto> Borrowings);