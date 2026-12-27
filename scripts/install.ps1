# Installs the portable payload into %LOCALAPPDATA%\Programs\CorviCode and adds
# that folder to the user PATH (HKCU\Environment) without duplicates.
# Generate the payload with: scripts/package-release.ps1 -SkipInstaller
$ErrorActionPreference = 'Stop'

$Root = Split-Path -Parent $PSScriptRoot
$Source = Join-Path $Root 'artifacts\release\payload'
$Target = Join-Path $env:LOCALAPPDATA 'Programs\CorviCode'

if (-not (Test-Path -LiteralPath (Join-Path $Source 'corvi.cmd'))) {
    throw "Payload not found in $Source. Run scripts/package-release.ps1 -SkipInstaller first."
}

# Instalação limpa: remove a pasta anterior por completo para não deixar
# resquícios de releases antigas (ex.: payload tui/ e scripts obsoletos).
if (Test-Path -LiteralPath $Target) {
    Remove-Item -LiteralPath $Target -Recurse -Force
}
New-Item -ItemType Directory -Path $Target -Force | Out-Null
foreach ($item in (Get-ChildItem -LiteralPath $Source -Force)) {
    Copy-Item -LiteralPath $item.FullName -Destination $Target -Recurse -Force
}

$normalizedTarget = $Target.TrimEnd('\')
$pathKey = 'HKCU:\Environment'
$currentPath = (Get-ItemProperty -LiteralPath $pathKey -Name 'Path' -ErrorAction SilentlyContinue).Path

$exists = @($currentPath -split ';' | Where-Object { $_ }) |
    Where-Object { $_.Trim().TrimEnd('\').Equals($normalizedTarget, [StringComparison]::OrdinalIgnoreCase) } |
    Select-Object -First 1

if (-not $exists) {
    if ([string]::IsNullOrEmpty($currentPath)) {
        New-ItemProperty -LiteralPath $pathKey -Name 'Path' -Value $Target -PropertyType ExpandString | Out-Null
    } else {
        $separator = if ($currentPath.EndsWith(';')) { '' } else { ';' }
        Set-ItemProperty -LiteralPath $pathKey -Name 'Path' -Value ($currentPath + $separator + $Target)
    }

    # Notify open windows to reload the environment; new windows read HKCU directly.
    try {
        Add-Type -Namespace CorviCode.Install -Name EnvironmentNotifier -MemberDefinition @'
[DllImport("user32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
public static extern IntPtr SendMessageTimeout(
    IntPtr hWnd, uint Msg, UIntPtr wParam, string lParam,
    uint fuFlags, uint uTimeout, out UIntPtr lpdwResult);
'@
        $result = [UIntPtr]::Zero
        [void][CorviCode.Install.EnvironmentNotifier]::SendMessageTimeout(
            [IntPtr]0xffff, 0x001A, [UIntPtr]::Zero, 'Environment', 0x0002, 5000, [ref]$result)
    } catch {
        Write-Warning "Could not notify PATH update: $($_.Exception.Message)"
    }
    Write-Host "User PATH updated: $Target"
} else {
    Write-Host "User PATH already contains: $Target"
}

Write-Host "CorviCode installed in: $Target"
Write-Host "Open a new terminal window and run 'corvi' from any folder."
