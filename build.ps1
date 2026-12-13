param([string] $OutputDirectory = (Join-Path $PSScriptRoot 'bin'))

$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319/csc.exe'
$output = (New-Item -ItemType Directory -Path $OutputDirectory -Force).FullName
$exe = Join-Path $output 'SFPlus-Setup.exe'
$manifest = Join-Path $PSScriptRoot 'app.manifest'
$inventory = Join-Path $PSScriptRoot 'ModFiles.tsv'
$sources = (Get-ChildItem -LiteralPath $PSScriptRoot -Filter '*.cs' -File).FullName
$libraries = 'System.dll', 'System.Core.dll', 'System.Windows.Forms.dll', 'System.Drawing.dll',
             'System.IO.Compression.dll', 'System.IO.Compression.FileSystem.dll', 'System.Web.Extensions.dll'

& $compiler /nologo /target:winexe /platform:x64 /optimize+ "/out:$exe" "/win32manifest:$manifest" "/resource:$inventory,ModFiles.tsv" "/reference:$($libraries -join ',')" $sources
if ($LASTEXITCODE -ne 0) { throw "C# compilation failed with exit code $LASTEXITCODE." }
Write-Output $exe
