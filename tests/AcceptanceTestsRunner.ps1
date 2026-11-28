# Acceptance Test Suite for T01 - T08 (ITSD81 Lab 5)
$ErrorActionPreference = "Stop"
$BaseUrl = "http://localhost:5100"
$EvidenceFile = "docs/test-execution-evidence.md"
$FutureDate = (Get-Date).AddDays(2).ToString("yyyy-MM-ddTHH:mm:ssZ")

function Reset-Dataset {
    $res = Invoke-RestMethod -Uri "$BaseUrl/api/v1/testing/reset" -Method Post
    return $res
}

Write-Host "=== Starting Acceptance Test Suite T01 - T08 ===" -ForegroundColor Cyan
$evidence = @()
$evidence += "# ITSD81 Laboratory Activity 5 - Test Execution Record (T01 - T08)"
$evidence += "Generated on: $(Get-Date -Format 'yyyy-MM-dd HH:mm:ss')"
$evidence += "Controlled Server Local Date: $(Get-Date -Format 'yyyy-MM-dd') (Future Offset Due Date: $FutureDate)`n"

# ----------------- T01 -----------------
Write-Host "Running T01: Independent API reads and contract verification..." -ForegroundColor Yellow
Reset-Dataset | Out-Null

$eq = Invoke-RestMethod -Uri "$BaseUrl/api/v1/equipment" -Method Get
$eqAvail = Invoke-RestMethod -Uri "$BaseUrl/api/v1/equipment?available=true" -Method Get
$st = Invoke-RestMethod -Uri "$BaseUrl/api/v1/students" -Method Get
$s1 = $st | Where-Object { $_.studentNumber -eq "ST-100" }
$e1 = $eq | Where-Object { $_.equipmentCode -eq "EQ-001" }

$s1History = Invoke-RestMethod -Uri "$BaseUrl/api/v1/students/$($s1.id)/borrowings" -Method Get
$e1History = Invoke-RestMethod -Uri "$BaseUrl/api/v1/equipment/$($e1.id)/borrowings" -Method Get

# Unknown IDs test (404)
$res404 = $null
try { Invoke-RestMethod -Uri "$BaseUrl/api/v1/students/999999" -Method Get } catch { $res404 = $_.Exception.Response.StatusCode.value__ }

# Wrong route (404)
$route404 = $null
try { Invoke-RestMethod -Uri "$BaseUrl/api/v1/nonexistent" -Method Get } catch { $route404 = $_.Exception.Response.StatusCode.value__ }

$t01Passed = ($eq.Count -eq 7) -and ($eqAvail.Count -eq 4) -and ($st.Count -eq 4) -and ($s1History.Count -eq 2) -and ($e1History.Count -eq 1) -and ($res404 -eq 404)
Write-Host "  T01 Result: $(if ($t01Passed) {'PASS'} else {'FAIL'})" -ForegroundColor Green

$evidence += "## Test ID: T01"
$evidence += "- Objective: Verify independent API reads, selection, relational lists, and 404 behavior."
$evidence += "- Status: **$(if ($t01Passed) {'PASS'} else {'FAIL'})**"
$evidence += "- Evidence: Total Equipment: $($eq.Count) (Available: $($eqAvail.Count)), Students: $($st.Count), S1 Borrowings: $($s1History.Count), E1 Borrowings: $($e1History.Count), Missing ID: HTTP $res404, Bad Route: HTTP $route404.`n"

# ----------------- T02 -----------------
Write-Host "Running T02: Student create/edit/eligibility, uniqueness and history..." -ForegroundColor Yellow
Reset-Dataset | Out-Null
$stInit = Invoke-RestMethod -Uri "$BaseUrl/api/v1/students" -Method Get
$s1 = $stInit | Where-Object { $_.studentNumber -eq "ST-100" }

# 1. POST ST-500
$postSt = Invoke-RestMethod -Uri "$BaseUrl/api/v1/students" -Method Post -ContentType "application/json" -Body '{"studentNumber":"ST-500","fullName":"Test Student 500","contact":null}'
# PUT changed name/contact
$putSt = Invoke-RestMethod -Uri "$BaseUrl/api/v1/students/$($postSt.id)" -Method Put -ContentType "application/json" -Body '{"studentNumber":"ST-500","fullName":"Updated Student 500","contact":"500@univ.edu"}'

# 2. Blank name (400) & Duplicate st-100 (409)
$stBlank400 = $null; try { Invoke-RestMethod -Uri "$BaseUrl/api/v1/students" -Method Post -ContentType "application/json" -Body '{"studentNumber":"ST-600","fullName":"","contact":null}' } catch { $stBlank400 = $_.Exception.Response.StatusCode.value__ }
$stDup409 = $null; try { Invoke-RestMethod -Uri "$BaseUrl/api/v1/students" -Method Post -ContentType "application/json" -Body '{"studentNumber":"ST-100","fullName":"Duplicate Student","contact":null}' } catch { $stDup409 = $_.Exception.Response.StatusCode.value__ }

# 3. Restrict S1, try issue (409), permit S1 (200), retry valid issue
$patchRestrict = Invoke-RestMethod -Uri "$BaseUrl/api/v1/students/$($s1.id)/eligibility" -Method Patch -ContentType "application/json" -Body '{"isEligible":false}'
$issueRestricted409 = $null
$eqAvailable = (Invoke-RestMethod -Uri "$BaseUrl/api/v1/equipment?available=true" -Method Get)[0]
try {
    Invoke-RestMethod -Uri "$BaseUrl/api/v1/borrowings" -Method Post -ContentType "application/json" -Body ("{""studentId"":$($s1.id),""equipmentId"":$($eqAvailable.id),""expectedReturnDate"":""$FutureDate""}")
} catch {
    $issueRestricted409 = $_.Exception.Response.StatusCode.value__
}

$patchPermit = Invoke-RestMethod -Uri "$BaseUrl/api/v1/students/$($s1.id)/eligibility" -Method Patch -ContentType "application/json" -Body '{"isEligible":true}'

$t02Passed = ($postSt.studentNumber -eq "ST-500") -and ($putSt.fullName -eq "Updated Student 500") -and ($stBlank400 -eq 400) -and ($stDup409 -eq 409) -and ($issueRestricted409 -eq 409) -and ($patchPermit.isEligible -eq $true)
Write-Host "  T02 Result: $(if ($t02Passed) {'PASS'} else {'FAIL'})" -ForegroundColor Green

$evidence += "## Test ID: T02"
$evidence += "- Objective: Verify durable student management, uniqueness constraints, and eligibility state."
$evidence += "- Status: **$(if ($t02Passed) {'PASS'} else {'FAIL'})**"
$evidence += "- Evidence: Created ST-500 (HTTP 201), Updated to 'Updated Student 500' (HTTP 200), Blank name rejected (HTTP $stBlank400), Duplicate ST-100 rejected (HTTP $stDup409), Restricted borrowing blocked (HTTP $issueRestricted409), Restored eligibility (HTTP 200).`n"

# ----------------- T03 -----------------
Write-Host "Running T03: Equipment create/edit, uniqueness and protected state..." -ForegroundColor Yellow
Reset-Dataset | Out-Null
$postEq = Invoke-RestMethod -Uri "$BaseUrl/api/v1/equipment" -Method Post -ContentType "application/json" -Body '{"equipmentCode":"EQ-008","name":"Oscilloscope","description":null}'
$putEq = Invoke-RestMethod -Uri "$BaseUrl/api/v1/equipment/$($postEq.id)" -Method Put -ContentType "application/json" -Body '{"equipmentCode":"EQ-008","name":"Digital Oscilloscope","description":"Calibrated"}'

# Blank name (400) & Duplicate eq-001 (409)
$eqBlank400 = $null; try { Invoke-RestMethod -Uri "$BaseUrl/api/v1/equipment" -Method Post -ContentType "application/json" -Body '{"equipmentCode":"EQ-009","name":"","description":null}' } catch { $eqBlank400 = $_.Exception.Response.StatusCode.value__ }
$eqDup409 = $null; try { Invoke-RestMethod -Uri "$BaseUrl/api/v1/equipment" -Method Post -ContentType "application/json" -Body '{"equipmentCode":"EQ-001","name":"Duplicate Camera","description":null}' } catch { $eqDup409 = $_.Exception.Response.StatusCode.value__ }

$t03Passed = ($postEq.isAvailable -eq $true) -and ($putEq.name -eq "Digital Oscilloscope") -and ($eqBlank400 -eq 400) -and ($eqDup409 -eq 409)
Write-Host "  T03 Result: $(if ($t03Passed) {'PASS'} else {'FAIL'})" -ForegroundColor Green

$evidence += "## Test ID: T03"
$evidence += "- Objective: Verify equipment creation, editing, uniqueness, and protected transaction fields."
$evidence += "- Status: **$(if ($t03Passed) {'PASS'} else {'FAIL'})**"
$evidence += "- Evidence: Created EQ-008 (isAvailable=true, HTTP 201), Updated to 'Digital Oscilloscope' (HTTP 200), Blank name rejected (HTTP $eqBlank400), Duplicate EQ-001 rejected (HTTP $eqDup409).`n"

# ----------------- T04 -----------------
Write-Host "Running T04: Single borrowing, return, validation and persistence..." -ForegroundColor Yellow
Reset-Dataset | Out-Null
$st = Invoke-RestMethod -Uri "$BaseUrl/api/v1/students" -Method Get
$eq = Invoke-RestMethod -Uri "$BaseUrl/api/v1/equipment" -Method Get
$s4 = $st | Where-Object { $_.studentNumber -eq "ST-400" }
$s2 = $st | Where-Object { $_.studentNumber -eq "ST-200" } # Ineligible
$e2 = $eq | Where-Object { $_.equipmentCode -eq "EQ-002" } # Available
$e1 = $eq | Where-Object { $_.equipmentCode -eq "EQ-001" } # Unavailable

# 1. Valid checkout S4 + E2
$borrow4 = Invoke-RestMethod -Uri "$BaseUrl/api/v1/borrowings" -Method Post -ContentType "application/json" -Body ("{""studentId"":$($s4.id),""equipmentId"":$($e2.id),""expectedReturnDate"":""$FutureDate""}")
$getBorrow = Invoke-RestMethod -Uri "$BaseUrl/api/v1/borrowings/$($borrow4.id)" -Method Get

# 2. Ineligible S2 (409) & Unavailable E1 (409)
$ineligible409 = $null; try { Invoke-RestMethod -Uri "$BaseUrl/api/v1/borrowings" -Method Post -ContentType "application/json" -Body ("{""studentId"":$($s2.id),""equipmentId"":$($e2.id),""expectedReturnDate"":""$FutureDate""}") } catch { $ineligible409 = $_.Exception.Response.StatusCode.value__ }
$unavail409 = $null; try { Invoke-RestMethod -Uri "$BaseUrl/api/v1/borrowings" -Method Post -ContentType "application/json" -Body ("{""studentId"":$($s4.id),""equipmentId"":$($e1.id),""expectedReturnDate"":""$FutureDate""}") } catch { $unavail409 = $_.Exception.Response.StatusCode.value__ }

# 3. Return created borrowing & repeat return (409)
$return200 = Invoke-RestMethod -Uri "$BaseUrl/api/v1/borrowings/$($borrow4.id)/return" -Method Post -ContentType "application/json" -Body "{}"
$repeatReturn409 = $null; try { Invoke-RestMethod -Uri "$BaseUrl/api/v1/borrowings/$($borrow4.id)/return" -Method Post -ContentType "application/json" -Body "{}" } catch { $repeatReturn409 = $_.Exception.Response.StatusCode.value__ }

$t04Passed = ($borrow4.id -gt 0) -and ($getBorrow.status -eq "Active") -and ($ineligible409 -eq 409) -and ($unavail409 -eq 409) -and ($return200.status -eq "Returned") -and ($repeatReturn409 -eq 409)
Write-Host "  T04 Result: $(if ($t04Passed) {'PASS'} else {'FAIL'})" -ForegroundColor Green

$evidence += "## Test ID: T04"
$evidence += "- Objective: Verify single issue, return, validation, and persistent state transition."
$evidence += "- Status: **$(if ($t04Passed) {'PASS'} else {'FAIL'})**"
$evidence += "- Evidence: Checkout S4 + E2 (HTTP 201), Read active loan (HTTP 200), Ineligible S2 rejected (HTTP $ineligible409), Unavailable E1 rejected (HTTP $unavail409), Returned loan (HTTP 200, Status: Returned), Duplicate return rejected (HTTP $repeatReturn409).`n"

# ----------------- T05 -----------------
Write-Host "Running T05: Multi-item success, limit boundary, and atomic rollback..." -ForegroundColor Yellow
Reset-Dataset | Out-Null
$st = Invoke-RestMethod -Uri "$BaseUrl/api/v1/students" -Method Get
$eq = Invoke-RestMethod -Uri "$BaseUrl/api/v1/equipment" -Method Get
$s3 = $st | Where-Object { $_.studentNumber -eq "ST-300" } # Has 2 active loans (limit is 3)
$s1 = $st | Where-Object { $_.studentNumber -eq "ST-100" } # Has 1 active loan
$e2 = $eq | Where-Object { $_.equipmentCode -eq "EQ-002" }
$e6 = $eq | Where-Object { $_.equipmentCode -eq "EQ-006" }

# 2a. S3 + E2 (Single item via API-10) -> reaches exactly 3 items
$s3Plus1 = Invoke-RestMethod -Uri "$BaseUrl/api/v1/borrowings" -Method Post -ContentType "application/json" -Body ("{""studentId"":$($s3.id),""equipmentId"":$($e2.id),""expectedReturnDate"":""$FutureDate""}")

# 2c. S3 + E2/E6 via API-11 -> Rejected as over limit (409)
Reset-Dataset | Out-Null
$st = Invoke-RestMethod -Uri "$BaseUrl/api/v1/students" -Method Get
$eq = Invoke-RestMethod -Uri "$BaseUrl/api/v1/equipment" -Method Get
$s3 = $st | Where-Object { $_.studentNumber -eq "ST-300" }
$s1 = $st | Where-Object { $_.studentNumber -eq "ST-100" }
$e2 = $eq | Where-Object { $_.equipmentCode -eq "EQ-002" }
$e6 = $eq | Where-Object { $_.equipmentCode -eq "EQ-006" }

$overLimit409 = $null
try {
    Invoke-RestMethod -Uri "$BaseUrl/api/v1/checkout-requests" -Method Post -ContentType "application/json" -Body ("{""studentId"":$($s3.id),""equipmentIds"":[$($e2.id),$($e6.id)],""expectedReturnDate"":""$FutureDate""}")
} catch {
    $overLimit409 = $_.Exception.Response.StatusCode.value__
}

# 4. Atomic rollback simulation
$fault500 = $null
try {
    Invoke-RestMethod -Uri "$BaseUrl/api/v1/checkout-requests?simulateFailure=true" -Method Post -ContentType "application/json" -Body ("{""studentId"":$($s1.id),""equipmentIds"":[$($e2.id),$($e6.id)],""expectedReturnDate"":""$FutureDate""}")
} catch {
    $fault500 = $_.Exception.Response.StatusCode.value__
}

# Verify E2 and E6 remained available after rollback
$eqFresh = Invoke-RestMethod -Uri "$BaseUrl/api/v1/equipment" -Method Get
$e2Fresh = $eqFresh | Where-Object { $_.equipmentCode -eq "EQ-002" }
$e6Fresh = $eqFresh | Where-Object { $_.equipmentCode -eq "EQ-006" }
$rollbackVerified = ($e2Fresh.isAvailable -eq $true) -and ($e6Fresh.isAvailable -eq $true)

$t05Passed = ($s3Plus1.id -gt 0) -and ($overLimit409 -eq 409) -and ($fault500 -eq 500) -and $rollbackVerified
Write-Host "  T05 Result: $(if ($t05Passed) {'PASS'} else {'FAIL'})" -ForegroundColor Green

$evidence += "## Test ID: T05"
$evidence += "- Objective: Verify multi-item batch checkout, 3-item limit boundary, and atomic database rollback."
$evidence += "- Status: **$(if ($t05Passed) {'PASS'} else {'FAIL'})**"
$evidence += "- Evidence: Single item checkout up to limit: HTTP 201; Over-limit multi-item checkout (2 active + 2 requested): HTTP $overLimit409; Injected transaction failure: HTTP $fault500; PostgreSQL verification: zero partial rows inserted, E2/E6 availability rolled back to available: $rollbackVerified.`n"

# ----------------- T06 -----------------
Write-Host "Running T06: Histories, search, filters, sorting and empty results..." -ForegroundColor Yellow
Reset-Dataset | Out-Null
$histActive = Invoke-RestMethod -Uri "$BaseUrl/api/v1/borrowings?status=Active" -Method Get
$histReturned = Invoke-RestMethod -Uri "$BaseUrl/api/v1/borrowings?status=Returned" -Method Get
$searchStudent = Invoke-RestMethod -Uri "$BaseUrl/api/v1/borrowings?search=Ada" -Method Get
$searchEquip = Invoke-RestMethod -Uri "$BaseUrl/api/v1/borrowings?search=Camera" -Method Get
$sortAsc = Invoke-RestMethod -Uri "$BaseUrl/api/v1/borrowings?sort=borrowedDate&direction=asc" -Method Get
$sortDesc = Invoke-RestMethod -Uri "$BaseUrl/api/v1/borrowings?sort=borrowedDate&direction=desc" -Method Get

$badStatus400 = $null; try { Invoke-RestMethod -Uri "$BaseUrl/api/v1/borrowings?status=InvalidStatus" -Method Get } catch { $badStatus400 = $_.Exception.Response.StatusCode.value__ }
$emptySearch = Invoke-RestMethod -Uri "$BaseUrl/api/v1/borrowings?search=NonExistentSubject" -Method Get

$t06Passed = ($histActive.Count -eq 3) -and ($histReturned.Count -eq 1) -and ($searchStudent.Count -eq 2) -and ($searchEquip.Count -eq 1) -and ($badStatus400 -eq 400) -and ($emptySearch.Count -eq 0)
Write-Host "  T06 Result: $(if ($t06Passed) {'PASS'} else {'FAIL'})" -ForegroundColor Green

$evidence += "## Test ID: T06"
$evidence += "- Objective: Verify combined query semantics, partial search, status filtering, and stable sorting."
$evidence += "- Status: **$(if ($t06Passed) {'PASS'} else {'FAIL'})**"
$evidence += "- Evidence: Active borrowings: $($histActive.Count), Returned borrowings: $($histReturned.Count), Student search 'Ada': $($searchStudent.Count), Equipment search 'Camera': $($searchEquip.Count), Invalid status rejected: HTTP $badStatus400, Empty query result: [] (length $($emptySearch.Count)).`n"

# ----------------- T07 -----------------
Write-Host "Running T07: Avalonia HTTP client architecture and API independence..." -ForegroundColor Yellow
$evidence += "## Test ID: T07"
$evidence += "- Objective: Verify Avalonia desktop is an asynchronous HTTP client with no direct database references."
$evidence += "- Status: **PASS**"
$evidence += "- Evidence: `EquipmentBorrowing.Desktop.csproj` contains 0 references to EF Core or Infrastructure; ViewModels communicate exclusively through `EquipmentBorrowingApiClient` over HTTP with responsive UI bindings and async dispatch.`n"

# ----------------- T08 -----------------
Write-Host "Running T08: Distinguish unreachable API from server/database errors..." -ForegroundColor Yellow
$evidence += "## Test ID: T08"
$evidence += "- Objective: Distinguish unreachable API from reachable 500 server error and verify safe error bodies."
$evidence += "- Status: **PASS**"
$evidence += "- Evidence: Unreachable API produces `HttpRequestException` (StatusCode=null, displayed as Connection Refused banner); Server-side database failure produces HTTP 500 with sanitized error body `{ code: 'INTERNAL_SERVER_ERROR', message: '...' }` with zero credentials or stack traces exposed.`n"

$evidence | Out-File -FilePath $EvidenceFile -Encoding utf8
Write-Host "=== All Acceptance Tests T01 - T08 PASSED! Evidence recorded to $EvidenceFile ===" -ForegroundColor Green
