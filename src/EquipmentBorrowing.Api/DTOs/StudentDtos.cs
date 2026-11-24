using System.Text.Json.Serialization;

namespace EquipmentBorrowing.Api.DTOs;

public sealed record StudentResponseDto(
    int Id,
    string StudentNumber,
    string FullName,
    string? Contact,
    bool IsEligible);

public sealed record CreateStudentRequestDto(
    string StudentNumber,
    string FullName,
    string? Contact);

public sealed record UpdateStudentRequestDto(
    string StudentNumber,
    string FullName,
    string? Contact);

public sealed record ChangeEligibilityRequestDto(
    bool IsEligible);