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
if (!$OutputDirectory) { $OutputDirectory = Join-Path $root 'artifacts/inspection/raven-0.4.9-beta1' }
$output = (New-Item -ItemType Directory -Force $OutputDirectory).FullName
$work = Join-Path $root ('artifacts/inspection/preview-build-' + [Guid]::NewGuid().ToString('N').Substring(0, 8))
[void](New-Item -ItemType Directory $work)
function Export-Poses([string]$Name, [string[]]$Properties) {
    $bin = Join-Path $work $Name
    $obj = (Join-Path $work "$Name-obj").Replace('\','/') + '/'
    & $dotnet build (Join-Path $tool 'RavenPreview.csproj') -c Release -o $bin "-p:BaseIntermediateOutputPath=$obj" @Properties
    if ($LASTEXITCODE) { throw "$Name preview compile failed ($LASTEXITCODE)" }
    & $dotnet (Join-Path $bin 'RavenPreview.dll') $config (Join-Path $output "$Name.js")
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
} else {
    [IO.File]::WriteAllText((Join-Path $output 'before.js'), 'window.beforeData=null;')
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
$atlases = @{}
foreach ($id in @('sky','smoke','flame')) {
    $entry = $spec.assets | Where-Object id -eq "tex.$id"
    $asset = Join-Path $RavenAssetsDir $entry.source
    if ($id -eq 'sky') {
        Copy-Item -LiteralPath $asset -Destination (Join-Path $output 'sky.webp')
    } else {
        $atlases[$id] = 'data:image/png;base64,' + [Convert]::ToBase64String([IO.File]::ReadAllBytes($asset))
    }
}
[IO.File]::WriteAllText((Join-Path $output 'atlases.js'), 'window.ravenAtlases=' + ($atlases | ConvertTo-Json -Compress) + ';')
Copy-Item -LiteralPath (Join-Path $tool 'viewer.js'),(Join-Path $tool 'flames.js'),(Join-Path $tool 'index.html') -Destination $output
Write-Output (Join-Path $output 'index.html')
