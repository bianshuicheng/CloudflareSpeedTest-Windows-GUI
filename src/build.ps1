param(
    [string] $OutputDirectory = (Split-Path -Parent $PSScriptRoot)
)

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The Windows x64 .NET Framework C# compiler was not found.'
}

$targetDir = [IO.Directory]::CreateDirectory($OutputDirectory).FullName
$outputExe = Join-Path $targetDir 'CFST-GUI.exe'
$compilerOptions = @(
    '/nologo', '/target:winexe', '/platform:x64', '/optimize+', '/codepage:65001',
    '/reference:System.dll', '/reference:System.Core.dll', '/reference:System.Xml.dll',
    '/reference:System.Drawing.dll', '/reference:System.Windows.Forms.dll', '/reference:Microsoft.VisualBasic.dll',
    ('/win32manifest:' + (Join-Path $PSScriptRoot 'app.manifest')),
    ('/win32icon:' + (Join-Path $PSScriptRoot 'app.ico')),
    ('/out:' + $outputExe)
)
$sourceFiles = Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File |
    Sort-Object Name | Select-Object -ExpandProperty FullName
& $compiler @compilerOptions @sourceFiles
if ($LASTEXITCODE -ne 0) { throw "Compiler exited with code $LASTEXITCODE." }
Write-Output $outputExe
