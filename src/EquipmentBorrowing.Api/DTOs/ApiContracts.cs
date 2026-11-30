namespace EquipmentBorrowing.Api.DTOs;

// Standard Error Response format required by Section 2
public record ErrorResponse(string Code, string Message);

// Equipment contracts (API-01, API-07, API-08, API-09)
public record EquipmentResponse(
    int Id,
    string EquipmentCode,
    string Name,
    string? Description,
    bool IsAvailable
);

public record CreateEquipmentRequest(
    string EquipmentCode,
    string Name,
    string? Description
);

[System.Text.Json.Serialization.JsonUnmappedMemberHandling(System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow)]
public record UpdateEquipmentRequest(
    string EquipmentCode,
    string Name,
    string? Description
);

// Student contracts (API-02, API-03, API-04, API-05, API-06)
public record StudentResponse(
    int Id,
    string StudentNumber,
    string FullName,
    string? Contact,
    bool IsEligible
);

public record CreateStudentRequest(
    string StudentNumber,
    string FullName,
    string? Contact
);

public record UpdateStudentRequest(
    string StudentNumber,
    string FullName,
    string? Contact
);

public record UpdateEligibilityRequest(
    bool IsEligible
);

// Borrowing & Checkout contracts (API-10, API-11, API-12, API-13, API-14)
public record BorrowingResponse(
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

public record BorrowSingleRequest(
    int StudentId,
    int EquipmentId,
    DateTime ExpectedReturnDate
);

public record CheckoutBatchRequest(
    int StudentId,
    List<int> EquipmentIds,
    DateTime ExpectedReturnDate
);

public record CheckoutBatchResponse(
    List<BorrowingResponse> Borrowings
);