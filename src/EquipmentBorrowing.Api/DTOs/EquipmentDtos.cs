namespace EquipmentBorrowing.Api.DTOs;

public sealed record EquipmentResponseDto(
    int Id,
    string EquipmentCode,
    string Name,
    string? Description,
    bool IsAvailable);

public sealed record CreateEquipmentRequestDto(
    string EquipmentCode,
    string Name,
    string? Description);

public sealed record UpdateEquipmentRequestDto(
    string EquipmentCode,
    string Name,
    string? Description);