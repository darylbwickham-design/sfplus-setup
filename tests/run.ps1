param([string] $Cache, [string] $FactoryLiveArchive)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$bin = (New-Item -ItemType Directory -Path (Join-Path $root 'bin') -Force).FullName
$inventory = Join-Path $root 'ModFiles.tsv'
$manifest = Join-Path $root 'app.manifest'
$exe = Join-Path $bin 'Tests.exe'
$sources = (Get-ChildItem -LiteralPath $root,$PSScriptRoot -Filter '*.cs' -File).FullName
$libs = 'System.dll','System.Core.dll','System.Windows.Forms.dll','System.Drawing.dll','System.IO.Compression.dll','System.IO.Compression.FileSystem.dll','System.Web.Extensions.dll'
& $compiler /nologo /target:exe /main:Tests /platform:x64 /optimize+ "/resource:$inventory,ModFiles.tsv" "/win32manifest:$manifest" "/out:$exe" "/reference:$($libs -join ',')" $sources
if ($LASTEXITCODE -ne 0) { throw 'Test compilation failed.' }
if ($Cache -or $FactoryLiveArchive) {
    if (!$Cache -or !$FactoryLiveArchive) { throw 'Specify both the ZIP cache and Factory Live archive.' }
    & $exe (Resolve-Path -LiteralPath $Cache).Path (Resolve-Path -LiteralPath $FactoryLiveArchive).Path
} else {
    & $exe
}
if ($LASTEXITCODE -ne 0) { throw 'Test failure.' }
