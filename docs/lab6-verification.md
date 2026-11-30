# Lab 6 verification and evidence

The Lab 5 baseline is the existing tag `lab5-submitted` at `0165bc5`. The final `lab6-submitted` tag is to be created on the final commit before submission.

The xUnit project uses `WebApplicationFactory<Program>` for the HTTP pipeline and disposable PostgreSQL database `equipbrrw_lab6test` for persisted-state checks. Reset is independent per test, including each loan-limit variation. The full fixture is S1–S4 and E1–E7. Some narrower use-case tests seed only records needed by their assertions. D is 2026-11-30 in Asia/Manila. Checkout and return tests replace `TimeProvider` with a fixed test clock. See the README for commands.

## Use-case traceability

| UC | BR | API | Scenarios and evidence |
|---|---|---|---|
| UC-01 | 05–07,10,19 | 01 | [U01](#u01), [E07](#e07) |
| UC-02 | 10,19 | 01 | [U02](#u02) |
| UC-03 | 08–11,14–16,19 | 10,13 | [U03](#u03), [E02](#e02), [E03](#e03), [E05](#e05), [E07](#e07), [E08](#e08) |
| UC-04 | 14,19 | 14 | [U04](#u04), [U09](#u09) |
| UC-05 | 10,13–14,19 | 12,13 | [U05](#u05), [U14](#u14), [E08](#e08) |
| UC-06 | 08–12,14–16,19 | 11 | [U06](#u06), [E02](#e02), [E03](#e03), [E04](#e04), [E05](#e05), [E07](#e07) |
| UC-07 | 14,19 | 03,15 | [U07](#u07) |
| UC-08 | 14,19 | 07,16 | [U08](#u08), [U16](#u16) |
| UC-09 | 17,19 | 14 | [U09](#u09), [E03](#e03) |
| UC-12 | 01–02,16,19 | 03,04 | [U12](#u12), [E01](#e01), [E08](#e08) |
| UC-13 | 01–03,14,16,19 | 02,03,05,15 | [U13](#u13), [E01](#e01), [E06](#e06) |
| UC-14 | 04,08,13–14,19 | 06,10,12 | [U14](#u14) |
| UC-15 | 05–06,10,16,19 | 07,08 | [U15](#u15), [E01](#e01), [E08](#e08) |
| UC-16 | 05–07,10,14,16,19 | 07,09,16 | [U16](#u16), [E01](#e01), [E06](#e06) |

## HTTP contract coverage

| API | Executed HTTP scenarios |
|---|---|
| API-01 | [U01](#u01), [U02](#u02) |
| API-02 | [U13](#u13) |
| API-03 | [U07](#u07), [U12](#u12), [U13](#u13) |
| API-04 | [U12](#u12), [E01](#e01) |
| API-05 | [U13](#u13), [E01](#e01), [E06](#e06) |
| API-06 | [U14](#u14) |
| API-07 | [U08](#u08), [U15](#u15), [U16](#u16) |
| API-08 | [U15](#u15), [E01](#e01) |
| API-09 | [U16](#u16), [E01](#e01), [E06](#e06) |
| API-10 | [U03](#u03), [U14](#u14), [E02](#e02), [E03](#e03), [E05](#e05), [E08](#e08) |
| API-11 | [U06](#u06), [E02](#e02), [E03](#e03), [E04](#e04), [E05](#e05), [E07](#e07) |
| API-12 | [U05](#u05), [U14](#u14), [E08](#e08) |
| API-13 | [U03](#u03), [U05](#u05), [E08](#e08) |
| API-14 | [U04](#u04), [U09](#u09), [E03](#e03) |
| API-15 | [U07](#u07), [U13](#u13) |
| API-16 | [U08](#u08), [U16](#u16) |

## Execution record

Full xUnit regression against `equipbrrw_lab6test`: **60 passed, 0 failed, 0 skipped**. The source links identify the actual xUnit methods. Test doubles in E07 simulate client transport outcomes. Its reachable and lost-response subcases forward requests into the real ASP.NET Core pipeline and use fresh PostgreSQL readback.

| Case | Implementation and evidence | Result and observation |
|---|---|---|
| <a id="u01"></a>TC6-U01 | [`TC6_U01*`](../tests/EquipmentBorrowing.Tests/CatalogTests.cs) | Passed. 200 with seven exact items and 200 with an empty catalog in a separate run. |
| <a id="u02"></a>TC6-U02 | [`TC6_U02*`](../tests/EquipmentBorrowing.Tests/CatalogTests.cs) | Passed. 200 with four available items and 200 with none in a separate run. |
| <a id="u03"></a>TC6-U03 | [`TC6_U03*`](../tests/EquipmentBorrowing.Tests/BorrowingTests.cs) | Passed. 201, working Location, active loan and unavailable Laptop. |
| <a id="u04"></a>TC6-U04 | [`TC6_U04*`](../tests/EquipmentBorrowing.Tests/BorrowingTests.cs) | Passed. Three active loan IDs and related records. All four loans persisted. |
| <a id="u05"></a>TC6-U05 | [`TC6_U05*`](../tests/EquipmentBorrowing.Tests/BorrowingTests.cs) | Passed. 200 return, same loan from GET, repeat 409, Camera available. |
| <a id="u06"></a>TC6-U06 | [`TC6_U06*`](../tests/EquipmentBorrowing.Tests/BorrowingTests.cs) | Passed. 201 with two loans, both committed and both items unavailable. |
| <a id="u07"></a>TC6-U07 | [`TC6_U07*`](../tests/EquipmentBorrowing.Tests/BorrowingTests.cs) | Passed. Ada had two matching loans, Dani had no loans, missing student returned 404. |
| <a id="u08"></a>TC6-U08 | [`TC6_U08*`](../tests/EquipmentBorrowing.Tests/BorrowingTests.cs) | Passed. Camera history matched Ada’s loan, Laptop returned an empty list, missing equipment returned 404. |
| <a id="u09"></a>TC6-U09 | [`TC6_U09*`](../tests/EquipmentBorrowing.Tests/BorrowingTests.cs) | Passed. Search across four fields, combined criteria, four sorts, ties and reset. |
| <a id="u12"></a>TC6-U12 | [`TC6_U12*`](../tests/EquipmentBorrowing.Tests/StudentApiTests.cs) | Passed. 201 and working Location. ST-500 persisted and was eligible. |
| <a id="u13"></a>TC6-U13 | [`TC6_U13*`](../tests/EquipmentBorrowing.Tests/StudentApiTests.cs) | Passed. Search match and no match, updated Ada, preserved both loan references. |
| <a id="u14"></a>TC6-U14 | [`TC6_U14*`](../tests/EquipmentBorrowing.Tests/BorrowingTests.cs) | Passed. Restriction blocked checkout and allowed return. Restored eligibility allowed checkout. |
| <a id="u15"></a>TC6-U15 | [`TC6_U15*`](../tests/EquipmentBorrowing.Tests/EquipmentAndRegressionTests.cs) | Passed. 201 and working Location, duplicate 409, one new available item. |
| <a id="u16"></a>TC6-U16 | [`TC6_U16*`](../tests/EquipmentBorrowing.Tests/EquipmentAndRegressionTests.cs) | Passed. 200 edit and retrieval, same unavailable Camera and original active loan. |
| <a id="e01"></a>TC6-E01 | [`TC6_E01*`](../tests/EquipmentBorrowing.Tests/EquipmentAndRegressionTests.cs) | Passed. Normalized API duplicates returned 409. PostgreSQL rejected duplicate keys. |
| <a id="e02"></a>TC6-E02 | [`TC6_E02*`](../tests/EquipmentBorrowing.Tests/EquipmentAndRegressionTests.cs) | Passed. Both exact-limit requests reached three active loans. Over-limit request returned 409 with unchanged state. |
| <a id="e03"></a>TC6-E03 | [`TC6_E03*`](../tests/EquipmentBorrowing.Tests/EquipmentAndRegressionTests.cs) | Passed. 400/404/405/409 responses and unchanged database snapshot. |
| <a id="e04"></a>TC6-E04 | [`TC6_E04*`](../tests/EquipmentBorrowing.Tests/EquipmentAndRegressionTests.cs) | Passed. Safe HTTP 500 after an in-transaction equipment write. Fresh database state matched the baseline. |
| <a id="e05"></a>TC6-E05 | [`TC6_E05*`](../tests/EquipmentBorrowing.Tests/EquipmentAndRegressionTests.cs) | Passed. Stale checkout returned 409. PostgreSQL rejected a second active row; the other item stayed available. |
| <a id="e06"></a>TC6-E06 | [`TC6_E06*`](../tests/EquipmentBorrowing.Tests/EquipmentAndRegressionTests.cs) | Passed. Optional fields cleared. Blank and protected edits returned 400, duplicate returned 409, rejected edits left state unchanged. |
| <a id="e07"></a>TC6-E07 | [`TC6_E07*`](../tests/EquipmentBorrowing.Tests/EquipmentAndRegressionTests.cs) | Passed. No HTTP response for unreachable API, safe HTTP 500 from reachable API, and a discarded 201 after real commit. One attempt and a fresh all-or-none readback. |
| <a id="e08"></a>TC6-E08 | [`TC6_E08*`](../tests/EquipmentBorrowing.Tests/EquipmentAndRegressionTests.cs) | Passed. Fresh PostgreSQL contexts verified checkout and return. The actual restart and independent readback are recorded below. |
| MA6-01 | Desktop responsiveness, loading, unreachable API and recovery | Passed on retest. Loading was visible, navigation stayed responsive, and the outage message cleared after the catalog reloaded. |
| MA6-02 | Independent API, OpenAPI comparison, desktop refresh and source inspection | Passed on retest. The independent create returned the documented 201 response, and the desktop showed the same persisted item. |

## Manual desktop acceptance evidence

Executed on 2026-11-30 with the Debug Avalonia client and API connected to `equipbrrw_lab6test`.

### MA6-01 — Responsiveness and recovery

**Initial run**

- A temporary loopback proxy held catalog GET requests for 11 seconds before forwarding them to the real API. After clicking Refresh, the catalog was visible at about 1.8 seconds with no loading indicator observed. Switching to Borrowing History succeeded about 7.8 seconds after Refresh, while the catalog response was still pending. The catalog loaded again when the delay was removed.
- After stopping the API, Refresh showed “Unable to reach API server. Please check your network connection or verify that the API server is running.”
- After restart, an independent GET returned 200. Refresh repopulated the catalog with `MA6-ACCEPT-01`, but the old outage banner remained. Responsiveness and retrieval recovery passed. Visible loading and recovery feedback did not meet expectations.

Retest passed. With the same 11-second proxy delay, the desktop displayed “Loading equipment...” at about 2 seconds. Borrowing History opened about 9.4 seconds after Refresh while the catalog response was pending. The outage banner appeared after the API stopped. After restart, the API returned 200, the desktop loaded the catalog, and the outage banner cleared.

### MA6-02 — Independent API and synchronization

**Initial run**

- With the desktop closed, Swagger UI sent `POST /api/v1/equipment` for `MA6-ACCEPT-01` (Manual Acceptance Meter). The server returned 201, ID 1008, `isAvailable: true`, and a Location ending in `/api/v1/equipment/1008`. An independent GET returned the same record. After opening the desktop and selecting Equipment Catalog, the same equipment code, name, description, and available state were visible.
- The live Swagger JSON and checked-in OpenAPI document agreed on 17 operations, including the testing reset route, and the published schema definitions. Both documents listed 200 as the only equipment creation response. The successful request returned 201 and Swagger labeled it “Undocumented.” Independent operation and desktop synchronization passed. Response documentation consistency failed.
- The desktop registers `EquipmentBorrowingApiClient` through `AddHttpClient`. Its project file has no EF Core or Infrastructure reference.

Retest passed. With the desktop closed, Swagger created MA6-ACCEPT-02 (Acceptance Retest Meter) and returned the documented 201 and Location /api/v1/equipment/1150. Live Swagger and the refreshed checked-in OpenAPI document matched. The desktop displayed the matching equipment code and name, and a separate PostgreSQL read returned ID 1150, MA6-ACCEPT-02, Acceptance Retest Meter, available true.

## E08 actual API restart

The [restart harness](../tests/Lab6RestartCheck.ps1) ran two actual API processes on port 5196. Process ID changed from 71140 to 73344. Fresh HTTP requests after restart returned student 275, equipment 866, and original loan 717272 with return date 2026-11-30. Equipment was available. An independent PostgreSQL join for loan 717272 returned student 275, equipment 866, status 1 (Returned), return timestamp `2026-11-30 19:39:31.778607+08` and availability true.

## Defect and regression record

| Defect | Expected and observed | Correction and retest |
|---|---|---|
| LAB6-01 • E06 / UC-16 / BR-06–07 / API-09 | Updating equipment with an `isAvailable` member should return 400. The initial isolated run returned 200 because JSON binding ignored the extra field. Initial suite had 56 passed and 1 failed. | Reject unmapped fields on the equipment update DTO. E06 passes with the 400 assertion enabled and an unchanged database snapshot after rejected edits. |
| LAB6-02 • E07 / UC-03,06 / BR-18–19 / API-10,11 | Losing a checkout response can leave the outcome unknown. The previous desktop HTTP client treated all HTTP request exceptions as unreachable. | The client reports an unknown outcome when a checkout response ends prematurely and prompts the operator to check borrowing history before retrying. E07 verifies a single attempt and both loan rows after deliberately discarding a real 201. The double represents acknowledgement loss and does not reproduce a database network outage. |
| LAB6-03 • MA6-01 / BR-18–19 / API-01 | During delayed catalog refresh, no loading indicator appeared. After the API restarted and the catalog refreshed successfully, the previous outage message remained visible. | Fixed. The equipment view binds to the loading flag. A successful refresh dismisses its prior error banner. MA6-01 and the 60-test suite passed on retest. |
| LAB6-04 • MA6-02 / API-08 | Equipment registration returned 201, while the live Swagger and checked-in contract listed only 200. | Fixed. The equipment create endpoint declares the 201 response and EquipmentResponse schema. The checked-in OpenAPI was regenerated from live Swagger. MA6-02 and the 60-test suite passed on retest. |
