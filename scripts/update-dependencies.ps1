# Updates FFmpeg and yt-dlp. yt-dlp needs it often: when YouTube changes, old versions stop working.
# Run: right click > "Ejecutar con PowerShell", or
#   powershell -ExecutionPolicy Bypass -File update-dependencies.ps1
# Works with Windows PowerShell 5.1 and PowerShell 7.

$ErrorActionPreference = 'Stop'

$packages = @(
    @{ Id = 'Gyan.FFmpeg';   Command = 'ffmpeg' },
    @{ Id = 'yt-dlp.yt-dlp'; Command = 'yt-dlp' }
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

$hasWinget = [bool](Get-Command winget -ErrorAction SilentlyContinue)
$failed = 0

foreach ($package in $packages) {
    if ($hasWinget -and (Test-WingetPackage $package.Id)) {
        Write-Host "Actualizando $($package.Command)..." -ForegroundColor Cyan
        winget upgrade --id $package.Id --exact --source winget
        # winget returns a non-zero code when there is simply nothing newer; the version line below tells.
        continue
    }
    if ($package.Command -eq 'yt-dlp' -and (Get-Command yt-dlp -ErrorAction SilentlyContinue)) {
        # Installed without winget (for example, yt-dlp.exe copied by hand): it can update itself.
        Write-Host 'Actualizando yt-dlp con su propio actualizador...' -ForegroundColor Cyan
        yt-dlp -U
        if ($LASTEXITCODE -ne 0) { $failed++ }
        continue
    }
    Write-Host "$($package.Command) no está instalado con winget. Ejecuta install-dependencies.ps1." -ForegroundColor Yellow
    $failed++
}

Update-SessionPath
Write-Host ''
if (Get-Command ffmpeg -ErrorAction SilentlyContinue) {
    $line = (ffmpeg -hide_banner -version 2>$null | Select-Object -First 1)
    Write-Host "ffmpeg: $line" -ForegroundColor Green
}
if (Get-Command yt-dlp -ErrorAction SilentlyContinue) {
    Write-Host "yt-dlp: versión $(yt-dlp --version)" -ForegroundColor Green
}
Write-Host ''
Write-Host 'Si GuitarChords estaba abierto, ciérralo y ábrelo de nuevo.'
Wait-BeforeClosing
exit $failed
