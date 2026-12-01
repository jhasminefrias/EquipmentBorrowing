using System.Text.Json.Serialization;

namespace EquipmentBorrowing.Api.DTOs;

public sealed record StudentResponseDto(
    int Id,
    string StudentNumber,
    string FullName,
    string? Contact,
    bool IsEligible);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record CreateStudentRequestDto(
    [property: JsonRequired] string StudentNumber,
    [property: JsonRequired] string FullName,
    string? Contact);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record UpdateStudentRequestDto(
    [property: JsonRequired] string StudentNumber,
    [property: JsonRequired] string FullName,
    string? Contact);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ChangeEligibilityRequestDto(
    [property: JsonRequired] bool IsEligible);