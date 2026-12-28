# Installs the two programs GuitarChords runs: FFmpeg (reads audio) and yt-dlp (YouTube).
# Uses winget, so each one keeps receiving updates (see update-dependencies.ps1).
# Run: right click > "Ejecutar con PowerShell", or
#   powershell -ExecutionPolicy Bypass -File install-dependencies.ps1
# Works with Windows PowerShell 5.1 and PowerShell 7.

$ErrorActionPreference = 'Stop'

$packages = @(
    @{ Id = 'Gyan.FFmpeg';   Command = 'ffmpeg'; Purpose = 'leer el audio (obligatorio)' },
    @{ Id = 'yt-dlp.yt-dlp'; Command = 'yt-dlp'; Purpose = 'links de YouTube' }
)

function Update-SessionPath {
    $env:Path = [Environment]::GetEnvironmentVariable('Path', 'Machine') + ';' +
                [Environment]::GetEnvironmentVariable('Path', 'User')
}

function Test-WingetPackage([string]$Id) {
    winget list --id $Id --exact --disable-interactivity *> $null
    return $LASTEXITCODE -eq 0
}

function Wait-BeforeClosing {
    # Opened with "Ejecutar con PowerShell" from Explorer, the window would close at once; keep the result readable.
    $parentId = (Get-CimInstance Win32_Process -Filter "ProcessId = $PID").ParentProcessId
    $parent = Get-Process -Id $parentId -ErrorAction SilentlyContinue
    if ($parent -and $parent.ProcessName -eq 'explorer') { Read-Host 'Pulsa Enter para cerrar' | Out-Null }
}

if (-not (Get-Command winget -ErrorAction SilentlyContinue)) {
    Write-Host 'No se encontró winget. Instala o actualiza "Instalador de aplicación" desde Microsoft Store y vuelve a ejecutar este script.' -ForegroundColor Red
    Wait-BeforeClosing
    exit 1
}

$failed = 0
foreach ($package in $packages) {
    if (Test-WingetPackage $package.Id) {
        Write-Host "$($package.Command): ya está instalado." -ForegroundColor Green
        continue
    }
    Write-Host "Instalando $($package.Command), para $($package.Purpose)..." -ForegroundColor Cyan
    winget install --id $package.Id --exact --source winget
    if ($LASTEXITCODE -ne 0) {
        Write-Host "No se pudo instalar $($package.Command) (código $LASTEXITCODE)." -ForegroundColor Red
        $failed++
    }
}

Update-SessionPath
Write-Host ''
foreach ($package in $packages) {
    $found = Get-Command $package.Command -ErrorAction SilentlyContinue
    if ($found) { Write-Host "$($package.Command): listo ($($found.Source))" -ForegroundColor Green }
    else { Write-Host "$($package.Command): no se encuentra en el PATH." -ForegroundColor Yellow; $failed++ }
}

Write-Host ''
if ($failed -eq 0) {
    Write-Host 'Todo listo. Si GuitarChords estaba abierto, ciérralo y ábrelo de nuevo para que encuentre los programas.'
} else {
    Write-Host 'Faltan programas. Revisa los mensajes de arriba; a veces basta con cerrar la sesión de Windows y volver a entrar.' -ForegroundColor Yellow
}
Wait-BeforeClosing
exit $failed
