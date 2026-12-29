$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
function Invoke-DesktopDocker {
    & docker --context desktop-linux @args
    if ($LASTEXITCODE -ne 0) { throw "Docker failed ($LASTEXITCODE)" }
}
Invoke-DesktopDocker info --format '{{.ServerVersion}}'
if (!(Test-Path .env)) {
    $bytes = New-Object byte[] 24
    $rng = [Security.Cryptography.RandomNumberGenerator]::Create()
    try { $rng.GetBytes($bytes) } finally { $rng.Dispose() }
    'POSTGRES_PASSWORD=' + ([BitConverter]::ToString($bytes) -replace '-','') |
        Set-Content .env -Encoding ascii
}
Invoke-DesktopDocker compose build
Invoke-DesktopDocker compose up -d --no-build --pull never
$url = 'http://127.0.0.1:18080/'
for ($attempt = 0; $attempt -lt 45; $attempt++) {
    try {
        $result = Invoke-RestMethod ($url + 'api/House/House') -Method Post -ContentType 'application/json' -Body '{"skip":0,"limit":1}' -TimeoutSec 4
        if ($null -ne $result.total) {
            Write-Host "LightBilling ready at $url"
            Start-Process $url
            return
        }
    } catch { Start-Sleep -Seconds 2 }
}
Invoke-DesktopDocker compose ps -a
throw 'Check docker compose logs api migrate web'
