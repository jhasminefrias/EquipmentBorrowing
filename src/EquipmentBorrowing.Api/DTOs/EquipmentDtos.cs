using System.Text.Json.Serialization;

namespace EquipmentBorrowing.Api.DTOs;

public sealed record EquipmentResponseDto(
    int Id,
    string EquipmentCode,
    string Name,
    string? Description,
    bool IsAvailable);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateEquipmentRequestDto(
    [property: JsonRequired] string EquipmentCode,
    [property: JsonRequired] string Name,
    string? Description);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateEquipmentRequestDto(
    [property: JsonRequired] string EquipmentCode,
    [property: JsonRequired] string Name,
    string? Description);