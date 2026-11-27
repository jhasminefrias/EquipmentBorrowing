using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace EquipmentBorrowing.Desktop.Services;

public sealed class ApiClient : IApiClient
{
    private readonly HttpClient _http;
    private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

    public ApiClient(HttpClient http)
    {
        _http = http;
    }

    public async Task<IReadOnlyList<ApiEquipmentDto>> GetEquipmentAsync(bool? availableOnly = null, CancellationToken ct = default)
    {
        string url = availableOnly.HasValue && availableOnly.Value
            ? "/api/v1/equipment?available=true"
            : "/api/v1/equipment";

        var response = await _http.GetFromJsonAsync<List<ApiEquipmentDto>>(url, JsonOptions, ct);
        return response ?? [];
    }

    public async Task<IReadOnlyList<ApiStudentDto>> GetStudentsAsync(string? search = null, CancellationToken ct = default)
    {
        string url = string.IsNullOrWhiteSpace(search)
            ? "/api/v1/students"
            : $"/api/v1/students?search={Uri.EscapeDataString(search)}";

        var response = await _http.GetFromJsonAsync<List<ApiStudentDto>>(url, JsonOptions, ct);
        return response ?? [];
    }

    public async Task<IReadOnlyList<ApiBorrowingDto>> GetActiveBorrowingsAsync(CancellationToken ct = default)
    {
        var response = await _http.GetFromJsonAsync<List<ApiBorrowingDto>>("/api/v1/borrowings?status=Active", JsonOptions, ct);
        return response ?? [];
    }

    public async Task<(bool Success, string Message)> BorrowEquipmentAsync(int studentId, int equipmentId, DateOnly expectedReturnDate, CancellationToken ct = default)
    {
        try
        {
            var payload = new { studentId, equipmentId, expectedReturnDate };
            var response = await _http.PostAsJsonAsync("/api/v1/borrowings", payload, JsonOptions, ct);

            if (response.IsSuccessStatusCode)
            {
                return (true, "Equipment successfully borrowed!");
            }

            var err = await response.Content.ReadFromJsonAsync<ApiErrorDto>(JsonOptions, ct);
            return (false, err?.Message ?? $"Request failed with status code {(int)response.StatusCode}.");
        }
        catch (HttpRequestException)
        {
            return (false, "Cannot reach the API server. Please ensure the API is running at http://localhost:5000.");
        }
    }

    public async Task<(bool Success, string Message)> ReturnEquipmentAsync(int borrowingId, CancellationToken ct = default)
    {
        try
        {
            var response = await _http.PostAsJsonAsync($"/api/v1/borrowings/{borrowingId}/return", new { }, JsonOptions, ct);
            if (response.IsSuccessStatusCode)
            {
                return (true, "Equipment successfully returned!");
            }

            var err = await response.Content.ReadFromJsonAsync<ApiErrorDto>(JsonOptions, ct);
            return (false, err?.Message ?? $"Return failed with status code {(int)response.StatusCode}.");
        }
        catch (HttpRequestException)
        {
            return (false, "Cannot reach the API server. Please ensure the API is running at http://localhost:5000.");
        }
    }

    private sealed record ApiErrorDto(string? Code, string? Message);
}