[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$WorkspaceRoot
)

$ErrorActionPreference = 'Stop'

$debugDirectory = [IO.Path]::GetFullPath(
    (Join-Path $WorkspaceRoot 'artifacts\bin\CorviCode\debug'))
$debugExecutable = Join-Path $debugDirectory 'CorviCode.exe'
$debugAssembly = Join-Path $debugDirectory 'CorviCode.dll'
$tuiAssembly = Join-Path $WorkspaceRoot 'artifacts\bin\Tui.TerminalGui\debug\CorviCode.Tui.dll'

function Test-DebugProcess {
    param(
        [Parameter(Mandatory = $true)]
        $Process
    )

    if (-not [string]::IsNullOrWhiteSpace($Process.ExecutablePath)) {
        $executablePath = [IO.Path]::GetFullPath($Process.ExecutablePath)
        if ($executablePath.Equals(
                $debugExecutable,
                [StringComparison]::OrdinalIgnoreCase)) {
            return $true
        }

        if (
            [IO.Path]::GetFileName($executablePath).Equals(
                'dotnet.exe',
                [StringComparison]::OrdinalIgnoreCase) -and
            -not [string]::IsNullOrWhiteSpace($Process.CommandLine)
        ) {
            foreach ($assembly in @($debugAssembly, $tuiAssembly)) {
                if ($Process.CommandLine.IndexOf(
                        $assembly,
                        [StringComparison]::OrdinalIgnoreCase) -ge 0) {
                    return $true
                }
            }
        }
    }

    return $false
}

$processes = @(
    Get-CimInstance Win32_Process -Filter "Name = 'CorviCode.exe' OR Name = 'dotnet.exe'" |
        Where-Object { Test-DebugProcess $_ }
)

if ($processes.Count -eq 0) {
    Write-Host 'Nenhuma instancia Debug anterior do CorviCode encontrada.'
    exit 0
}

$parentIds = @($processes | Select-Object -ExpandProperty ParentProcessId -Unique)
$orderedProcesses = $processes | Sort-Object {
    if ($parentIds -contains $_.ProcessId) { 1 } else { 0 }
}

foreach ($process in $orderedProcesses) {
    $currentProcess = Get-CimInstance Win32_Process -Filter "ProcessId = $($process.ProcessId)"
    if (-not $currentProcess -or -not (Test-DebugProcess $currentProcess)) {
        continue
    }

    Stop-Process -Id $currentProcess.ProcessId -Force -ErrorAction Stop
    Write-Host "Instancia Debug anterior encerrada (PID $($currentProcess.ProcessId))."
}
