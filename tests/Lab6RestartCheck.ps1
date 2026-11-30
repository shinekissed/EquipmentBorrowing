param([int]$Port = 5196)

$ErrorActionPreference = 'Stop'
$connection = $env:EQUIPMENT_BORROWING_DB_CONN
if ($connection -notmatch '(?i)(?:^|;)\s*Database\s*=\s*equipbrrw_lab6test(?:;|$)') {
    throw 'Set EQUIPMENT_BORROWING_DB_CONN to the disposable equipbrrw_lab6test database.'
}

$root = Split-Path -Parent $PSScriptRoot
$apiDll = Join-Path $root 'src/EquipmentBorrowing.Api/bin/Debug/net10.0/EquipmentBorrowing.Api.dll'
if (-not (Test-Path -LiteralPath $apiDll)) {
    throw 'Build EquipmentBorrowing.slnx in Debug before running this restart check.'
}

$baseUrl = "http://127.0.0.1:$Port"
$listener = [System.Net.Sockets.TcpListener]::new([System.Net.IPAddress]::Loopback, $Port)
$listener.Start()
$listener.Stop()

function Start-LabApi {
    Start-Process -FilePath 'dotnet' -ArgumentList ('"{0}" --urls {1}' -f $apiDll, $baseUrl) -WorkingDirectory $root -WindowStyle Hidden -PassThru
}

function Wait-LabApi($process) {
    $deadline = [DateTime]::UtcNow.AddSeconds(20)
    do {
        if ($process.HasExited) { throw "The API process exited with code $($process.ExitCode)." }
        try {
            $null = Invoke-RestMethod "$baseUrl/api/v1/equipment" -TimeoutSec 2
            return
        } catch {
            Start-Sleep -Milliseconds 200
        }
    } while ([DateTime]::UtcNow -lt $deadline)
    throw 'The API did not start in time.'
}

function Send-LabPost($path, $data) {
    Invoke-RestMethod "$baseUrl/api/v1/$path" -Method Post -ContentType 'application/json' -Body ($data | ConvertTo-Json -Compress)
}

$api = $null
try {
    $api = Start-LabApi
    Wait-LabApi $api
    $originalPid = $api.Id
    $suffix = [Guid]::NewGuid().ToString('N').Substring(0, 10)
    $student = Send-LabPost 'students' @{ studentNumber = "RST-$suffix"; fullName = 'Restart Student'; contact = $null }
    $item = Send-LabPost 'equipment' @{ equipmentCode = "RST-$suffix"; name = 'Restart Equipment'; description = $null }
    $due = [DateTime]::UtcNow.Date.AddDays(3).ToString('yyyy-MM-ddTHH:mm:ssZ')
    $loan = Send-LabPost 'borrowings' @{ studentId = $student.id; equipmentId = $item.id; expectedReturnDate = $due }
    $returned = Send-LabPost "borrowings/$($loan.id)/return" @{}
    if ($returned.status -ne 'Returned' -or $returned.id -ne $loan.id) {
        throw 'The original loan did not return successfully before restart.'
    }

    $api.Kill()
    $api.WaitForExit()
    $api.Dispose()
    $api = Start-LabApi
    Wait-LabApi $api

    $savedStudent = Invoke-RestMethod "$baseUrl/api/v1/students/$($student.id)"
    $savedItem = Invoke-RestMethod "$baseUrl/api/v1/equipment/$($item.id)"
    $savedLoan = Invoke-RestMethod "$baseUrl/api/v1/borrowings/$($loan.id)"

    if ($savedStudent.studentNumber -ne $student.studentNumber -or
        $savedItem.equipmentCode -ne $item.equipmentCode -or -not $savedItem.isAvailable -or
        $savedLoan.id -ne $loan.id -or $savedLoan.studentId -ne $student.id -or
        $savedLoan.equipmentId -ne $item.id -or $savedLoan.status -ne 'Returned' -or
        $savedLoan.returnedDate -ne $returned.returnedDate) {
        throw 'The values after restart differ from the returned loan and its related records.'
    }

    Write-Output "PASS TC6-E08 actual API restart. PID $originalPid -> $($api.Id)."
    Write-Output "Student $($student.id), equipment $($item.id), loan $($loan.id), returned $($savedLoan.returnedDate), available $($savedItem.isAvailable)."
} finally {
    if ($null -ne $api) {
        if (-not $api.HasExited) {
            $api.Kill()
            $api.WaitForExit()
        }
        $api.Dispose()
    }
}
