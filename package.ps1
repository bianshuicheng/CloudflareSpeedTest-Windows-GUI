param(
    [string] $Go = 'go.exe'
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = $PSScriptRoot
$stage = [IO.Directory]::CreateDirectory((Join-Path $root '.build\portable')).FullName
$runtimeFiles = @('cfst.exe', 'ip.txt', 'ipv6.txt')
$core = Join-Path $root 'core'
$executable = Join-Path $stage 'cfst.exe'
$previousOS = $env:GOOS
$previousArch = $env:GOARCH
$previousCgo = $env:CGO_ENABLED
try {
    $env:GOOS = 'windows'
    $env:GOARCH = 'amd64'
    $env:CGO_ENABLED = '0'
    & $Go -C $core build -mod=readonly -trimpath -buildvcs=false -ldflags '-s -w -X main.version=v2.3.5' -o $executable .
    if ($LASTEXITCODE -ne 0) { throw 'The Windows engine build failed.' }
} finally {
    $env:GOOS = $previousOS
    $env:GOARCH = $previousArch
    $env:CGO_ENABLED = $previousCgo
}
foreach ($name in @('ip.txt', 'ipv6.txt')) {
    Copy-Item -LiteralPath (Join-Path $core $name) -Destination (Join-Path $stage $name) -Force
}
& (Join-Path $root 'src\build.ps1') -OutputDirectory $stage

$entries = [ordered]@{}
foreach ($name in (@('CFST-GUI.exe') + $runtimeFiles)) { $entries[$name] = Join-Path $stage $name }
$entries['使用说明.txt'] = Join-Path $root '使用说明.txt'
foreach ($name in @('README.md', 'LICENSE', 'package.ps1', 'docs/advanced-settings.png', 'docs/regions.png')) {
    $entries[$name] = Join-Path $root $name
}
foreach ($file in (Get-ChildItem -LiteralPath (Join-Path $root 'src') -File |
                  Where-Object { $_.Extension -in '.cs','.ico','.manifest','.ps1' } | Sort-Object Name)) {
    $entries['src/' + $file.Name] = $file.FullName
}
foreach ($file in (Get-ChildItem -LiteralPath $core -File -Recurse | Sort-Object FullName)) {
    $relative = $file.FullName.Substring($core.Length + 1).Replace('\', '/')
    if ($relative -match '^(LICENSE|go\.mod|go\.sum|ip\.txt|ipv6\.txt|main\.go|(task|utils)/[\w-]+\.go)$') {
        $entries['core/' + $relative] = $file.FullName
    }
}

$target = Join-Path $root 'CFST-GUI-Windows-x64.zip'
$pending = Join-Path $root ('.build\' + [Guid]::NewGuid().ToString('N') + '.zip')
try {
    $package = [IO.Compression.ZipFile]::Open($pending, 'Create')
    try {
        foreach ($item in $entries.GetEnumerator()) {
            [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($package, $item.Value,
                $item.Key, [IO.Compression.CompressionLevel]::Optimal) | Out-Null
        }
    } finally { $package.Dispose() }
    if ([IO.File]::Exists($target)) {
        [IO.File]::Replace($pending, $target, [System.Management.Automation.Language.NullString]::Value)
    } else {
        [IO.File]::Move($pending, $target)
    }
} finally { if ([IO.File]::Exists($pending)) { [IO.File]::Delete($pending) } }
Get-Item -LiteralPath $target | Format-List FullName,Length
