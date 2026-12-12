param(
    [Parameter(Mandatory = $true)]
    [string] $EngineArchive
)

$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = $PSScriptRoot
$stage = [IO.Directory]::CreateDirectory((Join-Path $root '.build\portable')).FullName
$archivePath = (Resolve-Path -LiteralPath $EngineArchive).Path
# The source archive and manual below correspond to this upstream Windows x64 release.
$expectedHash = 'F8B38BBC265E8906D0F8549C84CC70653D8D798319DB63790FC57D018216702A'
$runtimeFiles = @('cfst.exe', 'ip.txt', 'ipv6.txt')
$inputZip = [IO.Compression.ZipFile]::OpenRead($archivePath)
try {
    foreach ($fileName in $runtimeFiles) {
        $entry = $inputZip.GetEntry($fileName)
        if (-not $entry) { throw "Missing file in core archive: $fileName" }
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, (Join-Path $stage $fileName), $true)
    }
} finally { $inputZip.Dispose() }
if ((Get-FileHash -LiteralPath (Join-Path $stage 'cfst.exe') -Algorithm SHA256).Hash -ne $expectedHash) {
    throw 'The engine version does not match the packaged upstream source.'
}
& (Join-Path $root 'src\build.ps1') -OutputDirectory $stage

$entries = [ordered]@{}
foreach ($name in (@('CFST-GUI.exe') + $runtimeFiles)) { $entries[$name] = Join-Path $stage $name }
$entries['使用说明.txt'] = Join-Path $root '使用说明.txt'
foreach ($name in @('README.md', 'LICENSE', 'package.ps1', 'docs/advanced-settings.png')) {
    $entries[$name] = Join-Path $root $name
}
foreach ($file in (Get-ChildItem -LiteralPath (Join-Path $root 'src') -File |
                  Where-Object { $_.Extension -in '.cs','.ico','.manifest','.ps1' } | Sort-Object Name)) {
    $entries['src/' + $file.Name] = $file.FullName
}
foreach ($name in @('LICENSE.txt','CloudflareSpeedTest-v2.3.5-source.zip')) {
    $entries['upstream/' + $name] = Join-Path $root ('upstream\' + $name)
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
