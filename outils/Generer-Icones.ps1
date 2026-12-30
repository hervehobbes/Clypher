#Requires -Version 7
# Génère le .ico multi-tailles et l'aperçu 64 px de chaque Clypher/Assets/clypher*.svg.
$ErrorActionPreference = 'Stop'

if (-not (Get-Command magick -ErrorAction SilentlyContinue)) {
    Write-Error "ImageMagick (magick) est introuvable dans le PATH."
    exit 1
}

$assets = Join-Path $PSScriptRoot '..\Clypher\Assets'
foreach ($svgFile in Get-ChildItem -Path $assets -Filter 'clypher*.svg') {
    $svg = $svgFile.FullName
    $name = $svgFile.BaseName
    $ico = Join-Path $assets "$name.ico"
    $png = Join-Path $assets "$name-64.png"

    magick -background none -density 384 $svg -define icon:auto-resize=16,24,32,48,64,128,256 $ico
    if ($LASTEXITCODE -ne 0) { Write-Error "Échec de la génération de $ico (code $LASTEXITCODE)."; exit 1 }

    magick -background none -density 384 $svg -resize 64x64 $png
    if ($LASTEXITCODE -ne 0) { Write-Error "Échec de la génération de $png (code $LASTEXITCODE)."; exit 1 }

    Write-Host "OK : $name"
}
