using System;
using System.Collections.Generic;
using System.IO;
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

        return await GetJsonListAsync<ApiEquipmentDto>(url, ct);
    }

    public async Task<IReadOnlyList<ApiStudentDto>> GetStudentsAsync(string? search = null, CancellationToken ct = default)
    {
        string url = string.IsNullOrWhiteSpace(search)
            ? "/api/v1/students"
            : $"/api/v1/students?search={Uri.EscapeDataString(search)}";

        return await GetJsonListAsync<ApiStudentDto>(url, ct);
    }

    public async Task<IReadOnlyList<ApiBorrowingDto>> GetActiveBorrowingsAsync(CancellationToken ct = default)
    {
        return await GetJsonListAsync<ApiBorrowingDto>("/api/v1/borrowings?status=Active", ct);
    }

    public async Task<ApiOperationResult> BorrowEquipmentAsync(
        int studentId,
        int equipmentId,
        DateOnly expectedReturnDate,
        CancellationToken ct = default)
    {
        var payload = new { studentId, equipmentId, expectedReturnDate };
        return await PostMutationAsync("/api/v1/borrowings", payload, "Equipment successfully borrowed!", ct);
    }

    public async Task<ApiOperationResult> ReturnEquipmentAsync(int borrowingId, CancellationToken ct = default)
    {
        return await PostMutationAsync($"/api/v1/borrowings/{borrowingId}/return", new { }, "Equipment successfully returned!", ct);
    }

    private async Task<IReadOnlyList<T>> GetJsonListAsync<T>(string url, CancellationToken ct)
    {
        try
        {
            using var response = await _http.GetAsync(url, ct);
            if (response.IsSuccessStatusCode)
            {
                var items = await response.Content.ReadFromJsonAsync<List<T>>(JsonOptions, ct);
                return items ?? [];
            }

            int statusCode = (int)response.StatusCode;
            string errorMessage = await TryReadErrorMessageAsync(response, ct);

            if (statusCode >= 500)
            {
                throw new ApiClientException(
                    ApiOutcomeKind.ServerError,
                    $"Server error (HTTP {statusCode}): {errorMessage}",
                    statusCode);
            }

            throw new ApiClientException(
                ApiOutcomeKind.Rejected,
                $"API rejected request (HTTP {statusCode}): {errorMessage}",
                statusCode);
        }
        catch (ApiClientException)
        {
            throw;
        }
        catch (HttpRequestException ex)
        {
            throw new ApiClientException(
                ApiOutcomeKind.Unreachable,
                $"Cannot reach the API server (no HTTP response received). Ensure the API is running at {_http.BaseAddress}.",
                null,
                ex);
        }
        catch (TaskCanceledException ex) when (!ct.IsCancellationRequested)
        {
            throw new ApiClientException(
                ApiOutcomeKind.Unreachable,
                $"Request timed out waiting for API server at {_http.BaseAddress} (no HTTP response received).",
                null,
                ex);
        }
    }

    private async Task<ApiOperationResult> PostMutationAsync<TPayload>(
        string url,
        TPayload payload,
        string successMessage,
        CancellationToken ct)
    {
        bool responseStarted = false;
        try
        {
            using var response = await _http.PostAsJsonAsync(url, payload, JsonOptions, ct);
            responseStarted = true;

            if (response.IsSuccessStatusCode)
            {
                return new ApiOperationResult(true, ApiOutcomeKind.Success, successMessage, (int)response.StatusCode);
            }

            int statusCode = (int)response.StatusCode;
            string errorMessage = await TryReadErrorMessageAsync(response, ct);

            if (statusCode >= 500)
            {
                return new ApiOperationResult(
                    false,
                    ApiOutcomeKind.ServerError,
                    $"Server error (HTTP {statusCode}): {errorMessage}",
                    statusCode);
            }

            return new ApiOperationResult(
                false,
                ApiOutcomeKind.Rejected,
                errorMessage,
                statusCode);
        }
        catch (HttpRequestException ex) when (responseStarted || ex.HttpRequestError == HttpRequestError.ResponseEnded)
        {
            return new ApiOperationResult(
                false,
                ApiOutcomeKind.UnknownOutcome,
                "Outcome unknown: connection was interrupted while awaiting commit confirmation. No automatic retry was attempted; verify current records before retrying.");
        }
        catch (IOException)
        {
            return new ApiOperationResult(
                false,
                ApiOutcomeKind.UnknownOutcome,
                "Outcome unknown: connection was interrupted while reading commit confirmation. No automatic retry was attempted; verify current records before retrying.");
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            return new ApiOperationResult(
                false,
                ApiOutcomeKind.UnknownOutcome,
                "Outcome unknown: commit confirmation timed out after dispatch. No automatic retry was attempted; refresh and verify state before retrying.");
        }
        catch (HttpRequestException)
        {
            return new ApiOperationResult(
                false,
                ApiOutcomeKind.Unreachable,
                $"Cannot reach the API server (no HTTP response received). Please ensure the API is running at {_http.BaseAddress}.");
        }
    }

    private static async Task<string> TryReadErrorMessageAsync(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            var err = await response.Content.ReadFromJsonAsync<ApiErrorDto>(JsonOptions, ct);
            if (!string.IsNullOrWhiteSpace(err?.Message))
            {
                return err.Message;
            }
        }
        catch
        {
            // Ignore malformed non-JSON error bodies and return safe status message
        }

        return $"Request failed with HTTP status {(int)response.StatusCode}.";
    }

    private sealed record ApiErrorDto(string? Code, string? Message);
}
