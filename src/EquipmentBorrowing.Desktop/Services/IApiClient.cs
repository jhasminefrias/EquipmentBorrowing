using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using EquipmentBorrowing.Domain;

namespace EquipmentBorrowing.Desktop.Services;

public sealed record ApiStudentDto(int Id, string StudentNumber, string FullName, string? Contact, bool IsEligible)
{
    public string DisplayText => $"{FullName} ({StudentNumber})";
}

public sealed record ApiEquipmentDto(int Id, string EquipmentCode, string Name, string? Description, bool IsAvailable)
{
    public string AssetTag => EquipmentCode;
}

public sealed record ApiBorrowingDto(
    int Id,
    int StudentId,
    int EquipmentId,
    DateOnly BorrowedDate,
    DateOnly ExpectedReturnDate,
    DateOnly? ReturnedDate,
    string Status,
    string? StudentName,
    string? StudentNumber,
    string? EquipmentName,
    string? EquipmentCode)
{
    public int BorrowingId => Id;
    public string StudentDisplay => $"{StudentName ?? "Student"} ({StudentNumber ?? ""})";
    public string EquipmentDisplay => $"{EquipmentName ?? "Equipment"} [{EquipmentCode ?? ""}]";
    public string DateBorrowedDisplay => BorrowedDate.ToString("yyyy-MM-dd");
    public string ExpectedReturnDisplay => ExpectedReturnDate.ToString("yyyy-MM-dd");
}

public interface IApiClient
{
    Task<IReadOnlyList<ApiEquipmentDto>> GetEquipmentAsync(bool? availableOnly = null, CancellationToken ct = default);
    Task<IReadOnlyList<ApiStudentDto>> GetStudentsAsync(string? search = null, CancellationToken ct = default);
    Task<IReadOnlyList<ApiBorrowingDto>> GetActiveBorrowingsAsync(CancellationToken ct = default);
    Task<(bool Success, string Message)> BorrowEquipmentAsync(int studentId, int equipmentId, DateOnly expectedReturnDate, CancellationToken ct = default);
    Task<(bool Success, string Message)> ReturnEquipmentAsync(int borrowingId, CancellationToken ct = default);
}