using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace EquipmentBorrowing.Desktop.Services;

// Generic response wrapper to distinguish connection failures, 500 server errors, and domain validation
public class ApiResponse<T>
{
    public bool IsSuccess { get; init; }
    public int? StatusCode { get; init; } // null when unreachable / connection failure
    public T? Data { get; init; }
    public string? ErrorCode { get; init; }
    public string? ErrorMessage { get; init; }
    public bool IsConnectionFailure => StatusCode == null;
    public bool IsServerError => StatusCode == 500;
}

public record ServerErrorDto(string? Code, string? Message);

// Client DTOs matching API JSON contracts
public record ApiEquipmentDto(int Id, string EquipmentCode, string Name, string? Description, bool IsAvailable);
public record ApiStudentDto(int Id, string StudentNumber, string FullName, string? Contact, bool IsEligible);
public record ApiBorrowingDto(
    int Id,
    int StudentId,
    string StudentNumber,
    string FullName,
    int EquipmentId,
    string EquipmentCode,
    string EquipmentName,
    string BorrowedDate,
    string ExpectedReturnDate,
    string? ReturnedDate,
    string Status
);
public record ApiBatchCheckoutResponse(List<ApiBorrowingDto> Borrowings);

public class EquipmentBorrowingApiClient
{
    private readonly HttpClient _http;
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public EquipmentBorrowingApiClient(HttpClient http)
    {
        _http = http;
    }

    // API-01: GET /api/v1/equipment?available={true|false}
    public Task<ApiResponse<List<ApiEquipmentDto>>> GetEquipmentAsync(bool? available = null, CancellationToken ct = default)
    {
        var url = available.HasValue ? $"/api/v1/equipment?available={available.Value.ToString().ToLower()}" : "/api/v1/equipment";
        return SendAsync<List<ApiEquipmentDto>>(HttpMethod.Get, url, ct: ct);
    }

    // API-07: GET /api/v1/equipment/{id}
    public Task<ApiResponse<ApiEquipmentDto>> GetEquipmentByIdAsync(int id, CancellationToken ct = default) =>
        SendAsync<ApiEquipmentDto>(HttpMethod.Get, $"/api/v1/equipment/{id}", ct: ct);

    // API-08: POST /api/v1/equipment
    public Task<ApiResponse<ApiEquipmentDto>> CreateEquipmentAsync(string code, string name, string? description, CancellationToken ct = default) =>
        SendAsync<ApiEquipmentDto>(HttpMethod.Post, "/api/v1/equipment", new { equipmentCode = code, name, description }, ct);

    // API-09: PUT /api/v1/equipment/{id}
    public Task<ApiResponse<ApiEquipmentDto>> UpdateEquipmentAsync(int id, string code, string name, string? description, CancellationToken ct = default) =>
        SendAsync<ApiEquipmentDto>(HttpMethod.Put, $"/api/v1/equipment/{id}", new { equipmentCode = code, name, description }, ct);

    // API-16: GET /api/v1/equipment/{id}/borrowings
    public Task<ApiResponse<List<ApiBorrowingDto>>> GetEquipmentHistoryAsync(int id, CancellationToken ct = default) =>
        SendAsync<List<ApiBorrowingDto>>(HttpMethod.Get, $"/api/v1/equipment/{id}/borrowings", ct: ct);

    // API-02: GET /api/v1/students?search={term}
    public Task<ApiResponse<List<ApiStudentDto>>> GetStudentsAsync(string? search = null, CancellationToken ct = default)
    {
        var url = string.IsNullOrWhiteSpace(search) ? "/api/v1/students" : $"/api/v1/students?search={Uri.EscapeDataString(search.Trim())}";
        return SendAsync<List<ApiStudentDto>>(HttpMethod.Get, url, ct: ct);
    }

    // API-03: GET /api/v1/students/{id}
    public Task<ApiResponse<ApiStudentDto>> GetStudentByIdAsync(int id, CancellationToken ct = default) =>
        SendAsync<ApiStudentDto>(HttpMethod.Get, $"/api/v1/students/{id}", ct: ct);

    // API-04: POST /api/v1/students
    public Task<ApiResponse<ApiStudentDto>> CreateStudentAsync(string studentNumber, string fullName, string? contact, CancellationToken ct = default) =>
        SendAsync<ApiStudentDto>(HttpMethod.Post, "/api/v1/students", new { studentNumber, fullName, contact }, ct);

    // API-05: PUT /api/v1/students/{id}
    public Task<ApiResponse<ApiStudentDto>> UpdateStudentAsync(int id, string studentNumber, string fullName, string? contact, CancellationToken ct = default) =>
        SendAsync<ApiStudentDto>(HttpMethod.Put, $"/api/v1/students/{id}", new { studentNumber, fullName, contact }, ct);

    // API-06: PATCH /api/v1/students/{id}/eligibility
    public Task<ApiResponse<ApiStudentDto>> UpdateEligibilityAsync(int id, bool isEligible, CancellationToken ct = default) =>
        SendAsync<ApiStudentDto>(HttpMethod.Patch, $"/api/v1/students/{id}/eligibility", new { isEligible }, ct);

    // API-15: GET /api/v1/students/{id}/borrowings
    public Task<ApiResponse<List<ApiBorrowingDto>>> GetStudentHistoryAsync(int id, CancellationToken ct = default) =>
        SendAsync<List<ApiBorrowingDto>>(HttpMethod.Get, $"/api/v1/students/{id}/borrowings", ct: ct);

    // API-10: POST /api/v1/borrowings
    public Task<ApiResponse<ApiBorrowingDto>> BorrowSingleAsync(int studentId, int equipmentId, DateTime expectedReturnDate, CancellationToken ct = default) =>
        SendAsync<ApiBorrowingDto>(HttpMethod.Post, "/api/v1/borrowings", new
        {
            studentId,
            equipmentId,
            expectedReturnDate = expectedReturnDate.ToString("yyyy-MM-ddTHH:mm:ssZ")
        }, ct);

    // API-11: POST /api/v1/checkout-requests
    public Task<ApiResponse<ApiBatchCheckoutResponse>> CheckoutBatchAsync(int studentId, IEnumerable<int> equipmentIds, DateTime expectedReturnDate, CancellationToken ct = default) =>
        SendAsync<ApiBatchCheckoutResponse>(HttpMethod.Post, "/api/v1/checkout-requests", new
        {
            studentId,
            equipmentIds,
            expectedReturnDate = expectedReturnDate.ToString("yyyy-MM-ddTHH:mm:ssZ")
        }, ct);

    // API-12: POST /api/v1/borrowings/{id}/return
    public Task<ApiResponse<ApiBorrowingDto>> ReturnBorrowingAsync(int id, CancellationToken ct = default) =>
        SendAsync<ApiBorrowingDto>(HttpMethod.Post, $"/api/v1/borrowings/{id}/return", new { }, ct);

    // API-13: GET /api/v1/borrowings/{id}
    public Task<ApiResponse<ApiBorrowingDto>> GetBorrowingByIdAsync(int id, CancellationToken ct = default) =>
        SendAsync<ApiBorrowingDto>(HttpMethod.Get, $"/api/v1/borrowings/{id}", ct: ct);

    // API-14: GET /api/v1/borrowings
    public Task<ApiResponse<List<ApiBorrowingDto>>> QueryBorrowingsAsync(
        string? search = null,
        string status = "All",
        string sort = "borrowedDate",
        string direction = "asc",
        CancellationToken ct = default)
    {
        var query = $"?status={Uri.EscapeDataString(status)}&sort={Uri.EscapeDataString(sort)}&direction={Uri.EscapeDataString(direction)}";
        if (!string.IsNullOrWhiteSpace(search))
        {
            query += $"&search={Uri.EscapeDataString(search.Trim())}";
        }
        return SendAsync<List<ApiBorrowingDto>>(HttpMethod.Get, $"/api/v1/borrowings{query}", ct: ct);
    }

    private async Task<ApiResponse<T>> SendAsync<T>(
        HttpMethod method,
        string url,
        object? body = null,
        CancellationToken ct = default)
    {
        try
        {
            using var req = new HttpRequestMessage(method, url);
            if (body != null)
            {
                req.Content = JsonContent.Create(body);
            }

            using var res = await _http.SendAsync(req, ct);
            var statusCode = (int)res.StatusCode;

            if (res.IsSuccessStatusCode)
            {
                var data = await res.Content.ReadFromJsonAsync<T>(JsonOptions, ct);
                return new ApiResponse<T>
                {
                    IsSuccess = true,
                    StatusCode = statusCode,
                    Data = data
                };
            }

            // Parse server error response body { code, message }
            ServerErrorDto? err = null;
            try
            {
                err = await res.Content.ReadFromJsonAsync<ServerErrorDto>(JsonOptions, ct);
            }
            catch
            {
                // Ignored if response is not JSON
            }

            var message = err?.Message ?? (statusCode == 500
                ? "Server error encountered (500). Please try again later."
                : $"Request failed with status code {statusCode}.");

            return new ApiResponse<T>
            {
                IsSuccess = false,
                StatusCode = statusCode,
                ErrorCode = err?.Code ?? (statusCode == 500 ? "SERVER_ERROR" : "REQUEST_FAILED"),
                ErrorMessage = message
            };
        }
        catch (HttpRequestException ex) when (
            ex.HttpRequestError == HttpRequestError.ResponseEnded && IsCheckout(method, url))
        {
            return CheckoutOutcomeUnknown<T>();
        }
        catch (HttpRequestException)
        {
            // Unreachable API: No HTTP response exists
            return new ApiResponse<T>
            {
                IsSuccess = false,
                StatusCode = null,
                ErrorCode = "CONNECTION_REFUSED",
                ErrorMessage = "Unable to reach API server. Please check your network connection or verify that the API server is running."
            };
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            // Timeout
            return new ApiResponse<T>
            {
                IsSuccess = false,
                StatusCode = null,
                ErrorCode = "TIMEOUT",
                ErrorMessage = "Request timed out while waiting for a response from the API server."
            };
        }
        catch (Exception ex)
        {
            return new ApiResponse<T>
            {
                IsSuccess = false,
                StatusCode = null,
                ErrorCode = "CLIENT_ERROR",
                ErrorMessage = ex.Message
            };
        }
    }

    private static bool IsCheckout(HttpMethod method, string url) =>
        method == HttpMethod.Post &&
        (url == "/api/v1/borrowings" || url == "/api/v1/checkout-requests");

    private static ApiResponse<T> CheckoutOutcomeUnknown<T>() => new()
    {
        ErrorCode = "CHECKOUT_OUTCOME_UNKNOWN",
        ErrorMessage = "The checkout outcome is unknown. Check borrowing history before retrying."
    };
}
