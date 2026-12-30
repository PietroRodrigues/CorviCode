# Ensures Ollama and the configured model are ready before CorviCode starts.
# Fast path: a single GET /api/tags when everything is already available.
$ErrorActionPreference = 'Stop'

$baseUrl = $env:OLLAMA_BASE_URL
if ([string]::IsNullOrWhiteSpace($baseUrl)) { $baseUrl = 'http://127.0.0.1:11434' }
$baseUrl = $baseUrl.Trim().TrimEnd('/')

$model = $env:CORVICODE_MODEL
if ([string]::IsNullOrWhiteSpace($model)) { $model = $env:PI_MODEL }
if ([string]::IsNullOrWhiteSpace($model)) { $model = 'qwen2.5:3b' }
$model = $model.Trim()

$tagsUrl = $baseUrl + '/api/tags'

function Fail([string]$message) {
    [Console]::Error.WriteLine($message)
    exit 1
}

function Test-IsLocalBaseUrl([string]$url) {
    $uri = $null
    if (-not [Uri]::TryCreate($url, [UriKind]::Absolute, [ref]$uri)) { return $false }
    return $uri.Host -in @('127.0.0.1', 'localhost', '::1', '[::1]')
}

function Get-TagsResponse {
    try {
        return Invoke-RestMethod -Uri $tagsUrl -TimeoutSec 2 -ErrorAction Stop
    } catch {
        return $null
    }
}

function Normalize-Tag([string]$tag) {
    if ([string]::IsNullOrWhiteSpace($tag)) { return '' }
    $value = $tag.Trim().ToLowerInvariant()
    $at = $value.IndexOf('@')
    if ($at -gt 0) { $value = $value.Substring(0, $at) }
    if (-not $value.Contains(':')) { $value = $value + ':latest' }
    return $value
}

function Test-ModelPresent($tags, [string]$wanted) {
    if ($null -eq $tags -or $null -eq $tags.models) { return $false }
    $expected = Normalize-Tag $wanted
    foreach ($entry in $tags.models) {
        foreach ($field in @($entry.name, $entry.model)) {
            if ((Normalize-Tag $field) -eq $expected) { return $true }
        }
    }
    return $false
}

function Find-Ollama {
    $configured = $env:OLLAMA_EXECUTABLE
    if (-not [string]::IsNullOrWhiteSpace($configured)) {
        if (Test-Path -LiteralPath $configured -PathType Leaf) { return $configured }
        return $null
    }

    $command = Get-Command ollama.exe -CommandType Application -ErrorAction SilentlyContinue |
        Select-Object -First 1
    if ($command -and $command.Source) { return $command.Source }

    $candidates = @(
        (Join-Path $env:LOCALAPPDATA 'Programs\Ollama\ollama.exe'),
        (Join-Path ${env:ProgramFiles} 'Ollama\ollama.exe'),
        (Join-Path ${env:ProgramFiles(x86)} 'Ollama\ollama.exe')
    )
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path -LiteralPath $candidate -PathType Leaf)) { return $candidate }
    }
    return $null
}

$installHint = 'Install Ollama from https://ollama.com/download or set OLLAMA_EXECUTABLE to ollama.exe.'

$tags = Get-TagsResponse
if ($null -eq $tags) {
    if (-not (Test-IsLocalBaseUrl $baseUrl)) {
        Fail "Ollama at $baseUrl did not respond at /api/tags. Check the remote server and OLLAMA_BASE_URL."
    }

    if ($env:OLLAMA_AUTO_START -eq '0') {
        Fail "Ollama at $baseUrl is not responding and OLLAMA_AUTO_START=0. Start it manually or remove OLLAMA_AUTO_START=0."
    }

    $ollama = Find-Ollama
    if (-not $ollama) {
        $winget = Get-Command winget.exe -CommandType Application -ErrorAction SilentlyContinue |
            Select-Object -First 1
        if (-not $winget) {
            Fail "Ollama is not installed and winget was not found. $installHint"
        }

        Write-Host 'Ollama not found. Installing via winget...'
        & $winget.Source install --id Ollama.Ollama -e --accept-source-agreements --accept-package-agreements
        if ($LASTEXITCODE -ne 0) {
            Fail "winget install failed (exit code $LASTEXITCODE). $installHint"
        }

        $ollama = Find-Ollama
        if (-not $ollama) {
            Fail "Ollama was installed but ollama.exe was not found in this session. Open a new terminal or $installHint"
        }
    }

    Write-Host "Starting Ollama server for $baseUrl..."
    Start-Process -FilePath $ollama -ArgumentList 'serve' -WindowStyle Hidden | Out-Null

    for ($attempt = 0; $attempt -lt 30; $attempt++) {
        Start-Sleep -Seconds 1
        $tags = Get-TagsResponse
        if ($null -ne $tags) { break }
    }
    if ($null -eq $tags) {
        Fail "Ollama server did not become accessible at $baseUrl within 30 seconds. Check 'ollama serve' and free disk space."
    }
}

if (Test-ModelPresent $tags $model) {
    exit 0
}

$ollama = Find-Ollama
if (-not $ollama) {
    Fail "Model '$model' is missing from $baseUrl and ollama.exe was not found to download it. $installHint"
}

$env:OLLAMA_HOST = $baseUrl
Write-Host "Downloading model '$model' from $baseUrl..."
& $ollama pull $model
if ($LASTEXITCODE -ne 0) {
    Fail "Failed to pull model '$model' (exit code $LASTEXITCODE). Check your connection and free disk space, then run 'ollama pull $model'."
}

Write-Host "Model '$model' is ready."
exit 0
