# Starts the site on the restored exam database. It never creates or restores a database.
param(
    [string]$Server,
    [string]$Database = 'db87568',
    [int]$Port = 5222
)
$ErrorActionPreference = 'Stop'
trap { Write-Host "`nERROR: $($_.Exception.GetBaseException().Message)" -ForegroundColor Red; exit 1 }

$configPath = Join-Path $PSScriptRoot 'config.json'
$appDir = Join-Path $PSScriptRoot 'app'
$config = if (Test-Path $configPath) { Get-Content $configPath -Raw | ConvertFrom-Json }

function New-ConnectionString([string]$server, [string]$database) {
    "Server=$server;Database=$database;Trusted_Connection=True;TrustServerCertificate=True;"
}

function Invoke-Sql([string]$connectionString, [string]$query) {
    $connection = New-Object Data.SqlClient.SqlConnection $connectionString
    try {
        $connection.Open()
        $command = $connection.CreateCommand()
        $command.CommandText = $query
        $command.ExecuteScalar()
    }
    finally { $connection.Dispose() }
}

function Test-Database([string]$master, [string]$name) {
    # state 0 = online: a restore that is still running does not count
    (Invoke-Sql $master "SELECT COUNT(*) FROM sys.databases WHERE state = 0 AND name = N'$($name.Replace("'", "''"))'") -eq 1
}

# The first server that has the database, or else the first one that answers
function Find-SqlServer([string]$database) {
    $first = $null
    foreach ($name in '.', '.\SQLEXPRESS', '(localdb)\MSSQLLocalDB') {
        Write-Host "Looking for database $database on SQL Server $name ..."
        try { $found = Test-Database ((New-ConnectionString $name 'master') + 'Connect Timeout=10;') $database } catch { continue }
        if ($found) { return $name }
        if (-not $first) { $first = $name }
    }
    if ($first) { return $first }
    throw 'SQL Server was not found. Install SQL Server 2025 (Express is free) from https://www.microsoft.com/sql-server/sql-server-downloads and run start.cmd again. If it has another name, run: start.cmd -Server "NAME"'
}

function Confirm-Database([string]$connectionString) {
    $builder = New-Object Data.SqlClient.SqlConnectionStringBuilder $connectionString
    $name = $builder['Initial Catalog']
    $server = $builder['Data Source']
    $builder['Initial Catalog'] = 'master'

    if (-not (Test-Database $builder.ConnectionString $name)) {
        $version = [int](Invoke-Sql $builder.ConnectionString "SELECT CAST(SERVERPROPERTY('ProductMajorVersion') AS int)")
        $tooOld = if ($version -lt 17) { "`nThis SQL Server is too old for the backup: it needs SQL Server 2025." }
        throw @"
Database $name was not found on SQL Server "$server".$tooOld
Restore online-examination-system.bak, then run start.cmd again. The steps are in README.txt.
Restored it under another name?   start.cmd -Database "NAME"
Restored it on another server?    start.cmd -Server "NAME"
"@
    }
    if ((Invoke-Sql $connectionString "SELECT COUNT(*) FROM sys.tables WHERE name IN ('EXAM', 'STUDENT_EXAM', 'QUESTION')") -ne 3) {
        throw "Database $name is not the exam database. Restore online-examination-system.bak, then run: start.cmd -Database `"NAME`""
    }
}

# Fixed demo password, listed in ACCOUNTS.txt. shortcut: every copy has the same one; replace this BCrypt hash before real use
$adminPasswordHash = '$2a$12$/NXzGDo2N9IjlNEx4VLrZuIiuAzmXQaekRN.R0S1YJH6r1RDNtoia'

$dotnetFolders = @("$env:ProgramFiles\dotnet", $env:DOTNET_ROOT) | Where-Object { $_ }
if (-not ($dotnetFolders | Where-Object { Test-Path "$_\shared\Microsoft.AspNetCore.App\10.*" })) {
    throw 'ASP.NET Core Runtime 10 (x64) is not installed. Get it from https://dotnet.microsoft.com/download/dotnet/10.0 and run start.cmd again.'
}

$connectionString = if ($config) {
        $saved = New-Object Data.SqlClient.SqlConnectionStringBuilder $config.ConnectionString
        if ($Server) { $saved['Data Source'] = $Server }
        if ($PSBoundParameters.ContainsKey('Database')) { $saved['Initial Catalog'] = $Database }
        $saved.ConnectionString
    }
    elseif ($Server) { New-ConnectionString $Server $Database }
    else { New-ConnectionString (Find-SqlServer $Database) $Database }
Confirm-Database $connectionString

@{ ConnectionString = $connectionString } | ConvertTo-Json | Set-Content $configPath -Encoding UTF8

$url = "http://localhost:$Port"
if ([Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port -contains $Port) {
    throw "Port $Port is already in use. Close the other program, or run: start.cmd -Port 5300"
}
$env:ASPNETCORE_ENVIRONMENT = 'Production'
$env:ASPNETCORE_URLS = $url
$env:ConnectionStrings__DefaultConnection = $connectionString
$env:ITI_ADMIN_PASSWORD_HASH = $adminPasswordHash

$app = Start-Process (Join-Path $appDir 'ITIExamSystem.Web.exe') -WorkingDirectory $appDir -NoNewWindow -PassThru
try {
    $ready = $false
    for ($i = 0; $i -lt 60 -and -not $ready -and -not $app.HasExited; $i++) {
        Start-Sleep -Milliseconds 500
        try { $ready = (Invoke-WebRequest "$url/Account/Login" -UseBasicParsing -TimeoutSec 5).StatusCode -eq 200 } catch { }
    }
    if (-not $ready) { throw 'The site did not start. See the messages above.' }

    Write-Host "`nReady: $url" -ForegroundColor Green
    Write-Host 'Emails and passwords are in ACCOUNTS.txt'
    Write-Host 'Keep this window open. Press Ctrl+C to stop.'
    Start-Process $url
    $app.WaitForExit()
}
finally { if (-not $app.HasExited) { $app.Kill() } }
