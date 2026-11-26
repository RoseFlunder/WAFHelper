# Builds a self-contained single-file release of the co-trainer (no .NET installation needed).
# Usage:  .\tools\publish.ps1            → publish\WafHelper.App.exe
param([string]$Output = "$PSScriptRoot\..\publish")

$ErrorActionPreference = 'Stop'
dotnet publish "$PSScriptRoot\..\src\WafHelper.App\WafHelper.App.csproj" `
    -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none `
    -o $Output
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

# native debug symbols of SkiaSharp / HarfBuzz (≈ 100 MB) are not needed to run the app
Get-ChildItem $Output -Filter *.pdb | Remove-Item

Get-ChildItem $Output | Select-Object Name, @{ n = 'MB'; e = { [math]::Round($_.Length / 1MB, 1) } } | Format-Table -AutoSize
