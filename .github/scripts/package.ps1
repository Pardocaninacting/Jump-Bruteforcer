param(
    [string]$Tag,
    [string]$OutputDirectory = 'obj/release'
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path -LiteralPath "$PSScriptRoot/../..").Path
$project = Join-Path $root 'Jump Bruteforcer.csproj'
$version = ([xml](Get-Content -LiteralPath $project -Raw)).Project.PropertyGroup.Version
if ($version -notmatch '^\d+\.\d+\.\d+$' -or ($Tag -and $Tag -cne "v$version")) {
    throw "Expected a stable tag matching project version v$version. Got '$Tag'."
}
$name = "Jump-Bruteforcer-v$version-win-x64.zip"
$notes = Join-Path $root "docs/releases/v$version.md"
if ($Tag -and !(Test-Path -LiteralPath $notes)) { throw "Missing release notes at $notes" }

# Always publish to an empty directory so a previous build cannot add files.
$publish = Join-Path $root "obj/package/$([guid]::NewGuid())"
dotnet publish $project -c Release -r win-x64 --self-contained false -o $publish -p:DebugType=none -p:DebugSymbols=false
if ($LASTEXITCODE -ne 0) { throw 'Windows publish failed.' }
foreach ($file in 'Jump Bruteforcer.exe', 'Jump Bruteforcer.dll', 'Jump Bruteforcer.runtimeconfig.json', 'Jump Bruteforcer.deps.json') {
    if (!(Test-Path -LiteralPath (Join-Path $publish $file))) { throw "Missing $file" }
}

$output = New-Item -ItemType Directory -Path $OutputDirectory -Force
$zip = Join-Path $output.FullName $name
Compress-Archive -Path "$publish/*" -DestinationPath $zip -Force
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath "$zip.sha256" -Value "$hash  $name" -Encoding ascii
if ($Tag) { Copy-Item -LiteralPath $notes -Destination $output.FullName }
Write-Host "$hash  $name"
