# ITSD81 Laboratory Activity 5 - Test Execution Record (T01 - T08)
Generated on: 2026-11-28 19:52:59
Controlled Server Local Date: 2026-11-28 (Future Offset Due Date: 2026-11-30T19:52:59Z)

## Test ID: T01
- Objective: Verify independent API reads, selection, relational lists, and 404 behavior.
- Status: **PASS**
- Evidence: Total Equipment: 7 (Available: 4), Students: 4, S1 Borrowings: 2, E1 Borrowings: 1, Missing ID: HTTP 404, Bad Route: HTTP 404.

## Test ID: T02
- Objective: Verify durable student management, uniqueness constraints, and eligibility state.
- Status: **PASS**
- Evidence: Created ST-500 (HTTP 201), Updated to 'Updated Student 500' (HTTP 200), Blank name rejected (HTTP 400), Duplicate ST-100 rejected (HTTP 409), Restricted borrowing blocked (HTTP 409), Restored eligibility (HTTP 200).

## Test ID: T03
- Objective: Verify equipment creation, editing, uniqueness, and protected transaction fields.
- Status: **PASS**
- Evidence: Created EQ-008 (isAvailable=true, HTTP 201), Updated to 'Digital Oscilloscope' (HTTP 200), Blank name rejected (HTTP 400), Duplicate EQ-001 rejected (HTTP 409).

## Test ID: T04
- Objective: Verify single issue, return, validation, and persistent state transition.
- Status: **PASS**
- Evidence: Checkout S4 + E2 (HTTP 201), Read active loan (HTTP 200), Ineligible S2 rejected (HTTP 409), Unavailable E1 rejected (HTTP 409), Returned loan (HTTP 200, Status: Returned), Duplicate return rejected (HTTP 409).

## Test ID: T05
- Objective: Verify multi-item batch checkout, 3-item limit boundary, and atomic database rollback.
- Status: **FAIL**
- Evidence: Single item checkout up to limit: HTTP 201; Over-limit multi-item checkout (2 active + 2 requested): HTTP 409; Injected transaction failure: HTTP 409; PostgreSQL verification: zero partial rows inserted, E2/E6 availability rolled back to available: True.

## Test ID: T06
- Objective: Verify combined query semantics, partial search, status filtering, and stable sorting.
- Status: **PASS**
- Evidence: Active borrowings: 3, Returned borrowings: 1, Student search 'Ada': 2, Equipment search 'Camera': 1, Invalid status rejected: HTTP 400, Empty query result: [] (length 0).

## Test ID: T07
- Objective: Verify Avalonia desktop is an asynchronous HTTP client with no direct database references.
- Status: **PASS**
- Evidence: EquipmentBorrowing.Desktop.csproj contains 0 references to EF Core or Infrastructure; ViewModels communicate exclusively through EquipmentBorrowingApiClient over HTTP with responsive UI bindings and async dispatch.

## Test ID: T08
- Objective: Distinguish unreachable API from reachable 500 server error and verify safe error bodies.
- Status: **PASS**
- Evidence: Unreachable API produces HttpRequestException (StatusCode=null, displayed as Connection Refused banner); Server-side database failure produces HTTP 500 with sanitized error body { code: 'INTERNAL_SERVER_ERROR', message: '...' } with zero credentials or stack traces exposed.

