# Lab 5 – API Integration Traceability Matrix

## 1. Implementation Baseline

| Item | Value |
|------|-------|
| Lab 4 baseline commit | `9f52883` |
| Lab 5 branch | `feature/lab5-api-integration` |
| API base URL | `http://localhost:5100/api/v1` |
| OpenAPI spec | [`docs/openapi.json`](openapi.json) |
| Test evidence | [`docs/test-execution-evidence.md`](test-execution-evidence.md) |

---

## 2. API Endpoint Traceability (API-01 to API-16)

| ID | Method | Route | Use Case | Source File | Action Method |
|----|--------|-------|----------|-------------|---------------|
| API-01 | GET | `/api/v1/equipment` | List all equipment (optional filter: available only) | `Controllers/EquipmentController.cs` | `GetAll` |
| API-02 | GET | `/api/v1/students` | List all students | `Controllers/StudentsController.cs` | `GetAll` |
| API-03 | POST | `/api/v1/students` | Create a new student | `Controllers/StudentsController.cs` | `Create` |
| API-04 | GET | `/api/v1/students/{id}` | Get student by ID | `Controllers/StudentsController.cs` | `GetById` |
| API-05 | PUT | `/api/v1/students/{id}` | Update student details | `Controllers/StudentsController.cs` | `Update` |
| API-06 | PATCH | `/api/v1/students/{id}/eligibility` | Toggle student borrowing eligibility | `Controllers/StudentsController.cs` | `UpdateEligibility` |
| API-07 | POST | `/api/v1/equipment` | Create new equipment item | `Controllers/EquipmentController.cs` | `Create` |
| API-08 | GET | `/api/v1/equipment/{id}` | Get equipment by ID | `Controllers/EquipmentController.cs` | `GetById` |
| API-09 | PUT | `/api/v1/equipment/{id}` | Update equipment details | `Controllers/EquipmentController.cs` | `Update` |
| API-10 | POST | `/api/v1/borrowings` | Single-item borrow checkout | `Controllers/BorrowingsController.cs` | `BorrowSingle` |
| API-11 | POST | `/api/v1/checkout-requests` | Atomic multi-item batch checkout | `Controllers/BorrowingsController.cs` | `CheckoutBatch` |
| API-12 | POST | `/api/v1/borrowings/{id}/return` | Return a borrowed item | `Controllers/BorrowingsController.cs` | `ReturnBorrowing` |
| API-13 | GET | `/api/v1/borrowings/{id}` | Get borrowing record by ID | `Controllers/BorrowingsController.cs` | `GetById` |
| API-14 | GET | `/api/v1/borrowings` | Query borrowings (search, filter, sort) | `Controllers/BorrowingsController.cs` | `GetAll` |
| API-15 | GET | `/api/v1/students/{id}/borrowings` | Borrowing history for a student | `Controllers/StudentsController.cs` | `GetBorrowings` |
| API-16 | GET | `/api/v1/equipment/{id}/borrowings` | Borrowing history for an equipment item | `Controllers/EquipmentController.cs` | `GetBorrowings` |

---

## 3. Acceptance Test to API Mapping

| Test ID | Description | APIs Exercised | Result |
|---------|-------------|----------------|--------|
| T01 | Independent API reads and contract verification | API-01, 02, 15, 16, 08 (404) | ✅ PASS |
| T02 | Student create/edit/eligibility, uniqueness and history | API-03, 05, 10, 06 | ✅ PASS |
| T03 | Equipment create/edit, uniqueness and protected state | API-07, 09 | ✅ PASS |
| T04 | Single borrowing, return, validation and persistence | API-10, 13, 12 | ✅ PASS |
| T05 | Multi-item success, limit boundary, and atomic rollback | API-11 (normal + simulateFailure) | ✅ PASS |
| T06 | Histories, search, filters, sorting and empty results | API-14, 15, 16 | ✅ PASS |
| T07 | Avalonia HTTP client architecture and API independence | Architecture (no EF in Desktop) | ✅ PASS |
| T08 | Distinguish unreachable API from server/database errors | API-11 (500 vs connection refused) | ✅ PASS |

---

## 4. Desktop Decoupling Evidence

The Avalonia Desktop project (`EquipmentBorrowing.Desktop`) was completely decoupled from PostgreSQL/EF Core:

| Item | Before (Lab 4) | After (Lab 5) |
|------|---------------|---------------|
| DB dependency | Direct `Npgsql` + EF Core | None |
| Infrastructure ref | `ProjectReference` to Infrastructure | Removed |
| Data access | Injected repositories → DB | `EquipmentBorrowingApiClient` → HTTP |
| Startup | `db.Database.Migrate()` on boot | No DB calls |
| ViewModels | Received `IStudentService`, `IEquipmentService`, etc. | Receive `EquipmentBorrowingApiClient` |

Verified by: `EquipmentBorrowing.Desktop.csproj` contains **0 references** to `EntityFrameworkCore`, `Npgsql`, or `EquipmentBorrowing.Infrastructure`.

---

## 5. Business Rules Enforced by API

| Rule | Enforcement Point | HTTP Response |
|------|-------------------|---------------|
| BR-01: Student must be eligible to borrow | `BorrowingsController.BorrowSingle` + `CheckoutBatch` | 409 `STUDENT_INELIGIBLE` |
| BR-02: Equipment must be available | `BorrowingsController.BorrowSingle` | 409 `EQUIPMENT_UNAVAILABLE` |
| BR-03: Max 3 active borrowings per student | `BorrowingsController.BorrowSingle` + `CheckoutBatch` | 409 `BORROW_LIMIT_EXCEEDED` |
| BR-04: Expected return date must be after today | `BorrowingsController.BorrowSingle` + `CheckoutBatch` | 400 `INVALID_DATE` |
| BR-05: Student number must be unique | `StudentsController.Create` + `Update` | 409 `DUPLICATE_STUDENT_NUMBER` |
| BR-06: Equipment code must be unique | `EquipmentController.Create` + `Update` | 409 `DUPLICATE_EQUIPMENT_CODE` |
| BR-07: Batch checkout requires ≥ 2 items | `BorrowingsController.CheckoutBatch` | 400 `FEWER_THAN_TWO_ITEMS` |
| BR-08: Atomic rollback on batch failure | `BorrowingsController.CheckoutBatch` transaction | 500 (all changes rolled back) |
| BR-09: Cannot return an already-returned item | `BorrowingsController.ReturnBorrowing` | 409 `ALREADY_RETURNED` |
