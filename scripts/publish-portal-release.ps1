param(
    [Parameter(Mandatory = $true)][ValidatePattern('^https?://')][string]$PortalUrl,
    [Parameter(Mandatory = $true)][ValidateSet('windows', 'android')][string]$Platform,
    [Parameter(Mandatory = $true)][ValidateSet('local', 'lan-server', 'lan-client', 'Local', 'LanServer', 'LanClient')][string]$Role,
    [Parameter(Mandatory = $true)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory = $true)][ValidateRange(1, 999999)][int]$Build,
    [Parameter(Mandatory = $true)][string]$FilePath,
    [string]$AdminToken = $env:POS_PORTAL_ADMIN_TOKEN,
    [string]$ReleaseNotes = '',
    [ValidateSet('', 'installer', 'update')][string]$Kind = ''
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path -LiteralPath $FilePath)) {
    throw "File does not exist: $FilePath"
}
if ([string]::IsNullOrWhiteSpace($AdminToken)) {
    throw 'AdminToken or POS_PORTAL_ADMIN_TOKEN environment variable is required.'
}

$endpoint = $PortalUrl.TrimEnd('/') + '/api/releases/upload'
$normalizedRole = switch ($Role.ToLowerInvariant()) {
    'local' { 'local' }
    'lanserver' { 'lan-server' }
    'lan-server' { 'lan-server' }
    'lanclient' { 'lan-client' }
    'lan-client' { 'lan-client' }
}

Add-Type -AssemblyName System.Net.Http
$handler = [System.Net.Http.HttpClientHandler]::new()
$client = [System.Net.Http.HttpClient]::new($handler)
$client.Timeout = [TimeSpan]::FromMinutes(15)
$client.DefaultRequestHeaders.Add('X-Admin-Token', $AdminToken)

try {
    $form = [System.Net.Http.MultipartFormDataContent]::new()
    $form.Add([System.Net.Http.StringContent]::new($Platform), 'platform')
    $form.Add([System.Net.Http.StringContent]::new($normalizedRole), 'role')
    $form.Add([System.Net.Http.StringContent]::new($Version), 'version')
    $form.Add([System.Net.Http.StringContent]::new($Build.ToString()), 'build')
    $form.Add([System.Net.Http.StringContent]::new($ReleaseNotes), 'releaseNotes')
    if (-not [string]::IsNullOrWhiteSpace($Kind)) {
        $form.Add([System.Net.Http.StringContent]::new($Kind), 'kind')
    }

    $stream = [System.IO.File]::OpenRead((Resolve-Path -LiteralPath $FilePath).Path)
    try {
        $fileContent = [System.Net.Http.StreamContent]::new($stream)
        $fileContent.Headers.ContentType = [System.Net.Http.Headers.MediaTypeHeaderValue]::Parse('application/octet-stream')
        $form.Add($fileContent, 'file', [System.IO.Path]::GetFileName($FilePath))

        Write-Host "Uploading $FilePath -> $endpoint ($Platform/$normalizedRole v$Version.$Build)..."
        $response = $client.PostAsync($endpoint, $form).GetAwaiter().GetResult()
        $body = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
        if (-not $response.IsSuccessStatusCode) {
            throw "Upload failed with HTTP $([int]$response.StatusCode): $body"
        }
        Write-Host "Upload succeeded: $body"
    }
    finally {
        $stream.Dispose()
    }
}
finally {
    $client.Dispose()
    $handler.Dispose()
}
