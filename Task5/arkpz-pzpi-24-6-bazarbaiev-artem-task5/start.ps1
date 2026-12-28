$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
function New-ScaleSecret {
    return [guid]::NewGuid().ToString('N') + [guid]::NewGuid().ToString('N')
}
if (-not (Test-Path .env)) {
    @("DB_PASSWORD=$(New-ScaleSecret)", "ADMIN_KEY=$(New-ScaleSecret)", "BACKUP_KEY=$(New-ScaleSecret)") | Set-Content -Encoding ASCII .env
}
docker compose up --build -d
if ($LASTEXITCODE -ne 0) { throw 'Check Docker Desktop and port 5182.' }
$ready = $false
foreach ($i in 1..45) {
    try {
        $ready = (Invoke-RestMethod 'http://127.0.0.1:5182/api/health' -TimeoutSec 2) -eq 'ready'
        if ($ready) { break }
    } catch {}
    Start-Sleep 2
}
if (-not $ready) { docker compose logs --tail 30 api; throw 'API did not start' }
Start-Process 'http://127.0.0.1:5182/'
Write-Host 'SmartScale is running. ADMIN_KEY is in .env. Keep this file private.'
