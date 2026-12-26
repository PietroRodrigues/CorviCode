param(
    [Parameter(Mandatory = $true)]
    [string]$Version,

    [string]$Root,

    [string]$OutputDir,

    [switch]$SkipInstaller,

    [switch]$Zip
)

$ErrorActionPreference = "Stop"

if (-not $Root) {
    $scriptPath = $MyInvocation.MyCommand.Path
    if (-not $scriptPath) {
        $scriptPath = Join-Path $PSScriptRoot "package-release.ps1"
    }
    $Root = (Resolve-Path (Join-Path (Split-Path -Parent $scriptPath) "..")).Path
}

if ($Version -notmatch '^\d+\.\d+\.\d+(-[0-9A-Za-z.-]+)?$') {
    throw "Versão inválida: $Version"
}

if (-not $OutputDir) {
    $OutputDir = Join-Path $Root "artifacts\release"
}

$expectedRoot = Join-Path $Root "artifacts\release"
$fullOutput = [IO.Path]::GetFullPath($OutputDir)
$fullExpected = [IO.Path]::GetFullPath($expectedRoot)
if (
    $fullOutput -ne $fullExpected -and
    -not $fullOutput.StartsWith(
        $fullExpected + [IO.Path]::DirectorySeparatorChar,
        [StringComparison]::OrdinalIgnoreCase
    )
) {
    throw "OutputDir deve ficar dentro de $fullExpected. Recebido: $fullOutput"
}

$payload = Join-Path $fullOutput "payload"
if (Test-Path -LiteralPath $payload) {
    Remove-Item -LiteralPath $payload -Recurse -Force
}

$backendDir = Join-Path $payload "backend"
$tuiDir = Join-Path $payload "tui"
New-Item -ItemType Directory -Path $backendDir, $tuiDir -Force | Out-Null

Write-Host "Publicando launcher win-x64 self-contained..."
dotnet publish (Join-Path $Root "src\CorviCode.csproj") `
    --configuration Release `
    --runtime win-x64 `
    --self-contained true `
    -p:Version=$Version `
    --output $backendDir
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish falhou com código $LASTEXITCODE"
}

Write-Host "Publicando TUI (.NET) win-x64 self-contained..."
dotnet publish (Join-Path $Root "src\Tui.TerminalGui\Tui.TerminalGui.csproj") `
    --configuration Release `
    --runtime win-x64 `
    --self-contained true `
    -p:Version=$Version `
    --output $tuiDir
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish da TUI falhou com código $LASTEXITCODE"
}

Copy-Item -Path (Join-Path $Root "bootstrap-ollama.ps1") -Destination (Join-Path $payload "bootstrap-ollama.ps1") -Force
Copy-Item -Path (Join-Path $Root "README.md") -Destination (Join-Path $payload "README.md") -Force
Copy-Item -Path (Join-Path $Root ".env.example") -Destination (Join-Path $payload ".env.example") -Force
Copy-Item -Path (Join-Path $Root "installer\START_HERE.md") -Destination (Join-Path $payload "START_HERE.md") -Force
Copy-Item -Path (Join-Path $Root "installer\THIRD_PARTY_NOTICES.md") -Destination (Join-Path $payload "THIRD_PARTY_NOTICES.md") -Force

$launcher = @'
@echo off
setlocal
set "PI_BACKEND_DLL=%~dp0backend\CorviCode.exe"
set "PI_HOST_LOG=%~dp0artifacts\debug\pi-host.log"
if not defined PI_WORKSPACE set "PI_WORKSPACE=%CD%"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0bootstrap-ollama.ps1"
if errorlevel 1 exit /b 1
"%~dp0tui\CorviCode.Tui.exe" %*
endlocal
'@
Set-Content -LiteralPath (Join-Path $payload "corvi.cmd") -Value $launcher -Encoding ascii

$launcherService = @'
@echo off
setlocal
set "PI_BACKEND_DLL=%~dp0backend\CorviCode.exe"
set "PI_HOST_LOG=%~dp0artifacts\debug\pi-host.log"
if not defined PI_WORKSPACE set "PI_WORKSPACE=%CD%"
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0bootstrap-ollama.ps1"
if errorlevel 1 exit /b 1
"%~dp0backend\CorviCode.exe" --serve
endlocal
'@
Set-Content -LiteralPath (Join-Path $payload "corvi-service.cmd") -Value $launcherService -Encoding ascii

if (-not $SkipInstaller) {
    $iscc = Join-Path ${env:ProgramFiles(x86)} "Inno Setup 6\ISCC.exe"
    if (-not (Test-Path -LiteralPath $iscc)) {
        $found = Get-Command ISCC.exe -CommandType Application -ErrorAction SilentlyContinue
        if ($found) {
            $iscc = $found.Source
        } else {
            throw "ISCC.exe não encontrado. Instale o Inno Setup 6 ou use -SkipInstaller."
        }
    }

    Copy-Item -Path (Join-Path $Root "installer\CorviCode.iss") -Destination (Join-Path $fullOutput "CorviCode.iss") -Force

    $previous = Get-Location
    try {
        Set-Location $fullOutput
        & $iscc "/DAppVersion=$Version" "CorviCode.iss"
        if ($LASTEXITCODE -ne 0) {
            throw "ISCC falhou com código $LASTEXITCODE"
        }
    } finally {
        Set-Location $previous
    }

    $installerName = "CorviCode-setup-$Version-win-x64.exe"
    $installerPath = Join-Path (Join-Path $fullOutput "installer") $installerName
    $installer = Get-Item -LiteralPath $installerPath -ErrorAction SilentlyContinue
    if (-not $installer) {
        throw "Instalador não encontrado: $installerPath"
    }

    Write-Host "Instalador: $($installer.FullName)"
}

if ($Zip) {
    $zipName = "CorviCode-$Version-win-x64.zip"
    $zipPath = Join-Path $fullOutput $zipName

    if (Test-Path -LiteralPath $zipPath) {
        Remove-Item -LiteralPath $zipPath -Force
    }

    Add-Type -AssemblyName System.IO.Compression.FileSystem
    [IO.Compression.ZipFile]::CreateFromDirectory(
        $payload,
        $zipPath,
        [IO.Compression.CompressionLevel]::Optimal,
        $false)

    $zipFile = Get-Item -LiteralPath $zipPath
    Write-Host "Pacote portátil: $($zipFile.FullName) ($($zipFile.Length) bytes)"
}

Write-Host "Pacote pronto em: $payload"
