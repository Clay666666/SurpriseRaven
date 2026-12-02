[CmdletBinding()]
param(
    [string]$OutputDirectory,
    [string]$RavenAssetsDir
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$tool = Join-Path $PSScriptRoot 'raven-preview'
$dotnet = Join-Path $PSScriptRoot 'dotnet/dotnet.exe'
$config = Join-Path $root 'assets/raven/raven-frontend.json'
if (!$OutputDirectory) { $OutputDirectory = Join-Path $root 'artifacts/inspection/raven-beta2-perch-march' }
$output = (New-Item -ItemType Directory -Force $OutputDirectory).FullName
$work = Join-Path $root ('artifacts/inspection/preview-build-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
[void](New-Item -ItemType Directory $work)
function Export-Poses([string]$Name, [string[]]$Properties) {
    $bin = Join-Path $work $Name
    $obj = (Join-Path $work "$Name-obj").Replace('\','/') + '/'
    & $dotnet build (Join-Path $tool 'RavenPreview.csproj') -c Release -o $bin "-p:BaseIntermediateOutputPath=$obj" @Properties
    if ($LASTEXITCODE) { throw "$Name preview compile failed ($LASTEXITCODE)" }
    & $dotnet (Join-Path $bin 'RavenPreview.dll') $config (Join-Path $work "$Name.b64")
    if ($LASTEXITCODE) { throw "$Name pose export failed ($LASTEXITCODE)" }
}
# Git source archives may omit project history. The current preview also works on its own.
$base = '74fb3b0'
$hasBaseline = $false
if ((Test-Path (Join-Path $root '.git')) -and (Get-Command git -ErrorAction SilentlyContinue)) {
    & git -C $root rev-parse --verify --quiet "$base^{commit}" | Out-Null
    $hasBaseline = $LASTEXITCODE -eq 0
}
if ($hasBaseline) {
    $zip = Join-Path $work 'baseline.zip'
    & git -C $root archive --format=zip -o $zip $base src/Hooks/Raven/Frontend
    if ($LASTEXITCODE) { throw 'Could not read the 0.4.9 baseline assets.' }
    Expand-Archive -LiteralPath $zip -DestinationPath $work
    $source = Join-Path $work 'src/Hooks/Raven/Frontend'
    Export-Poses 'before' @('-p:Before=true', "-p:Frontend=$source")
}
Export-Poses 'beta' @()

if (!$RavenAssetsDir) { $RavenAssetsDir = $env:RAVEN_ASSETS_DIR }
if (!$RavenAssetsDir -and (Test-Path (Join-Path $root '.env'))) {
    foreach ($line in Get-Content -LiteralPath (Join-Path $root '.env')) {
        if ($line -match '^\s*RAVEN_ASSETS_DIR\s*=(.*)$') { $RavenAssetsDir = $Matches[1].Trim().Trim('"') }
    }
}
if (!$RavenAssetsDir) { $RavenAssetsDir = Join-Path $root 'artifacts/artifact' }
if (![IO.Path]::IsPathRooted($RavenAssetsDir)) { $RavenAssetsDir = Join-Path $root $RavenAssetsDir }
$spec = Get-Content -Raw -Encoding utf8 (Join-Path $root 'assets/raven/raven-assets.json') | ConvertFrom-Json
$data = [ordered]@{
    before = $null
    beta = [IO.File]::ReadAllText((Join-Path $work 'beta.b64'))
}
if ($hasBaseline) { $data.before = [IO.File]::ReadAllText((Join-Path $work 'before.b64')) }
$textures = @('starfield','smoke','flame','ground','stairs')
if ($hasBaseline) { $textures += 'sky' }
foreach ($id in $textures) {
    $entry = $spec.assets | Where-Object id -eq "tex.$id"
    $sourceDir = if ($entry.origin -eq 'project') { Join-Path $root 'assets/raven' } else { $RavenAssetsDir }
    $asset = Join-Path $sourceDir $entry.source
    $mime = 'image/' + $entry.kind
    $data[$id] = "data:$mime;base64," + [Convert]::ToBase64String([IO.File]::ReadAllBytes($asset))
}
$template = [IO.File]::ReadAllText((Join-Path $tool 'index.html'))
$scripts = foreach ($name in @('flames.js','perch.js','viewer.js')) {
    $source = [IO.File]::ReadAllText((Join-Path $tool $name))
    '<script>' + $source + '</script>'
}
$embedded = '<script id="raven-data" type="application/json">' + ($data | ConvertTo-Json -Compress) + '</script>'
$still = [IO.File]::ReadAllText((Join-Path $work 'first-frame.svg'))
foreach ($id in @('starfield','ground','stairs')) { $still = $still.Replace('__RAVEN_' + $id.ToUpperInvariant() + '__', $data[$id]) }
$template = $template.Replace('<!-- RAVEN_FIRST_FRAME -->', $still)
$page = $template.Replace('<!-- RAVEN_PREVIEW -->', $embedded + [Environment]::NewLine + ($scripts -join [Environment]::NewLine))
$destination = Join-Path $output 'index.html'
[IO.File]::WriteAllText($destination, $page)
Write-Output $destination
