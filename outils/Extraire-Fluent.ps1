# Extrait la couche de pinceaux du thème Fluent de dotnet/wpf et la découpe en
# fragments réutilisables par le système de thèmes de Clypher.
#
# POURQUOI CE SCRIPT EXISTE
# Le dictionnaire Fluent (Resources/Theme/{Dark,Light}.xaml) est en deux couches :
# ~91 <Color> brutes, puis ~521 pinceaux qui les référencent en {StaticResource}.
# Un StaticResource NE FRANCHIT PAS la frontière de fichier (verrouillé par
# ThemePaletteTests) : impossible de surcharger les couleurs depuis un
# dictionnaire mergé à côté. La seule parade est de reconstituer un
# document unique — nos couleurs PUIS les pinceaux Fluent — et de le parser d'un
# coup. D'où des FRAGMENTS (.xml, sans élément racine) que ThemeService concatène.
#
# Ce script est aussi la documentation de la provenance du code vendorisé : pour
# resynchroniser sur une nouvelle version de .NET, le relancer, rien d'autre.
#
# Licence du code extrait : MIT (Microsoft + WPF UI Contributors) — l'en-tête de
# copyright est reporté dans chaque fragment produit.
#
# Piège PowerShell 5.1 : $ErrorActionPreference reste à 'Continue' (cf. les autres
# scripts d'outils/) ; les erreurs bloquantes sont levées explicitement.
[CmdletBinding()]
param(
    # Réf git dans dotnet/wpf (branche ou tag) d'où extraire le thème.
    [string] $Ref = 'main'
)

$ErrorActionPreference = 'Continue'
try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }

$racine = Split-Path $PSScriptRoot -Parent
$sortie = Join-Path $racine 'Clypher\Themes\Fragments'
$base = "https://raw.githubusercontent.com/dotnet/wpf/$Ref/src/Microsoft.DotNet.Wpf/src/Themes/PresentationFramework.Fluent/Resources/Theme"

# La rampe d'accent de Fluent est branchée sur l'accent Windows (des <DynamicResource>
# vers SystemColors.AccentColorKey). On la remplace par trois emplacements neutres que
# chaque thème fournit. Les noms de Fluent trahissent sa polarité (un thème sombre
# éclaircit l'accent, un thème clair l'assombrit) : les nôtres décrivent le RÔLE, pas
# la luminosité, pour qu'un fichier de thème soit lisible dans les deux polarités.
$renommageAccent = @{
    Dark  = [ordered]@{
        'SystemAccentColorLight3' = 'ClypherAccentText'   # texte d'accent : contraste le plus fort
        'SystemAccentColorLight2' = 'ClypherAccentFill'   # remplissage dominant (boutons, cases)
        'SystemAccentColorLight1' = 'ClypherAccentFill'
        'SystemAccentColorDark1'  = 'ClypherAccentFill'
        'SystemAccentColorDark2'  = 'ClypherAccentText'
        'SystemAccentColorDark3'  = 'ClypherAccentText'
        'SystemAccentColor'       = 'ClypherAccent'       # accent nu (fonds de sélection)
    }
    Light = [ordered]@{
        'SystemAccentColorDark3'  = 'ClypherAccentText'
        'SystemAccentColorDark2'  = 'ClypherAccentText'
        'SystemAccentColorDark1'  = 'ClypherAccentFill'
        'SystemAccentColorLight1' = 'ClypherAccentFill'
        'SystemAccentColorLight2' = 'ClypherAccentFill'
        'SystemAccentColorLight3' = 'ClypherAccentText'
        'SystemAccentColor'       = 'ClypherAccent'
    }
}

$enTete = @'
<!-- ATTENTION : FICHIER GÉNÉRÉ — ne pas éditer à la main.
     Produit par outils/Extraire-Fluent.ps1 depuis dotnet/wpf, réf « {0} »,
     fichier Resources/Theme/{1}.xaml.

     Fragment XML SANS élément racine : ThemeService le concatène avec les couleurs
     du thème pour former un document unique, seule forme où les {{StaticResource}}
     des pinceaux se résolvent (cf. l'en-tête d'Extraire-Fluent.ps1).

     This Source Code Form is subject to the terms of the MIT License.
     Copyright (C) Leszek Pomianowski and WPF UI Contributors. All Rights Reserved.
     Based on Microsoft XAML for Win UI — Copyright (c) Microsoft Corporation. -->
'@

# Les clés que CHAQUE THÈME fournit. Tout le reste part dans les voiles de polarité.
#
# Le critère est le RÔLE, pas la représentation : un premier jet partitionnait sur
# « opaque vs alpha », ce qui classait TextFillColorPrimary comme couleur de thème en
# sombre (#FFFFFF) et comme voile en clair (#E4000000) — sept clés se retrouvaient
# ainsi des deux côtés selon la polarité. Une liste explicite règle le problème et
# survit aux montées de version de .NET (l'écart est signalé, pas subi).
#
# N'y figurent que les couleurs à fort impact visuel. Les remplissages translucides
# (ControlFill*, SubtleFill*, *AltFill*, Smoke*, Mica*) restent des voiles : ce sont
# des couches posées SUR le fond du thème, elles n'ont pas à être redéfinies.
$clefsDuTheme = @(
    # Fonds et surfaces
    'ApplicationBackgroundColor'
    'SolidBackgroundFillColorBase'
    'SolidBackgroundFillColorBaseAlt'
    'SolidBackgroundFillColorSecondary'
    'SolidBackgroundFillColorTertiary'
    'SolidBackgroundFillColorQuarternary'
    'ControlSolidFillColorDefault'
    'AcrylicBackgroundFillColorDefault'
    'LayerOnMicaBaseAltFillColorTertiary'
    # Textes
    'TextFillColorPrimary'
    'TextFillColorSecondary'
    'TextFillColorTertiary'
    'TextFillColorDisabled'
    'TextFillColorInverse'
    'TextOnAccentFillColorPrimary'
    'TextOnAccentFillColorSecondary'
    'TextOnAccentFillColorDisabled'
    'TextOnAccentFillColorSelectedText'
    # Contours
    'CardStrokeColorDefaultSolid'
    'FocusStrokeColorOuter'
    # Couleurs sémantiques (succès / avertissement / erreur)
    'SystemFillColorSuccess'
    'SystemFillColorCaution'
    'SystemFillColorCritical'
    'SystemFillColorSolidNeutral'
    'SystemFillColorSuccessBackground'
    'SystemFillColorCautionBackground'
    'SystemFillColorCriticalBackground'
    'SystemFillColorSolidAttentionBackground'
    'SystemFillColorSolidNeutralBackground'
)

function Get-ThemeXaml([string] $polarite) {
    $url = "$base/$polarite.xaml"
    Write-Host "Téléchargement de $url"
    $reponse = Invoke-WebRequest -Uri $url -UseBasicParsing
    if (-not $reponse -or -not $reponse.Content) { throw "Téléchargement vide : $url" }
    return [xml] $reponse.Content
}

# OuterXml recopie les déclarations d'espace de noms sur CHAQUE élément extrait (518
# fois, soit près de la moitié du poids du fichier). La racine que ThemeService pose
# autour des fragments les déclare déjà : on les retire ici.
function Remove-Xmlns([string] $xml) {
    $xml = $xml -replace ' xmlns:x="http://schemas\.microsoft\.com/winfx/2006/xaml"', ''
    return $xml -replace ' xmlns="http://schemas\.microsoft\.com/winfx/2006/xaml/presentation"', ''
}

function Get-Hex([System.Xml.XmlElement] $noeud) {
    if ($noeud.LocalName -ne 'Color') { return $null }
    return $noeud.InnerText.Trim()
}

New-Item -ItemType Directory -Force -Path $sortie | Out-Null

$clefsDeTheme = @{}

foreach ($polarite in @('Dark', 'Light')) {
    $doc = Get-ThemeXaml $polarite
    $ns = 'http://schemas.microsoft.com/winfx/2006/xaml'

    $voiles = [System.Collections.Generic.List[string]]::new()
    $pinceaux = [System.Collections.Generic.List[string]]::new()
    $duTheme = [System.Collections.Generic.List[string]]::new()

    foreach ($noeud in $doc.DocumentElement.ChildNodes) {
        if ($noeud.NodeType -ne [System.Xml.XmlNodeType]::Element) { continue }

        $clef = $noeud.GetAttribute('Key', $ns)
        $hex = Get-Hex $noeud

        # La rampe d'accent de Fluent : remplacée par nos emplacements neutres, donc
        # écartée de la sortie.
        if ($noeud.LocalName -eq 'DynamicResource') { continue }

        if ($null -ne $hex) {
            if ($clefsDuTheme -contains $clef) {
                # Fournie par le fichier de thème : écartée du fragment de polarité.
                $duTheme.Add($clef)
            }
            else {
                # Voile : couche translucide (ou sentinelle high-contrast) posée sur le
                # fond du thème, identique pour tous les thèmes d'une même polarité.
                $voiles.Add((Remove-Xmlns $noeud.OuterXml))
            }
            continue
        }

        $pinceaux.Add((Remove-Xmlns $noeud.OuterXml))
    }

    $clefsDeTheme[$polarite] = $duTheme

    $xml = $pinceaux -join [Environment]::NewLine
    foreach ($paire in $renommageAccent[$polarite].GetEnumerator()) {
        $xml = $xml -replace "StaticResource $($paire.Key)\}", "StaticResource $($paire.Value)}"
    }

    $entetePinceaux = ($enTete -f $Ref, $polarite)
    Set-Content -Path (Join-Path $sortie "Fluent.Brushes.$polarite.xml") `
        -Value ($entetePinceaux + [Environment]::NewLine + $xml) -Encoding UTF8

    Set-Content -Path (Join-Path $sortie "Overlays.$polarite.xml") `
        -Value ($entetePinceaux + [Environment]::NewLine + ($voiles -join [Environment]::NewLine)) -Encoding UTF8

    Write-Host ("  {0} : {1} pinceaux, {2} voiles, {3} couleurs à fournir par le thème" -f `
        $polarite, $pinceaux.Count, $voiles.Count, $duTheme.Count)
}

# Détection de dérive amont : si une montée de .NET renomme ou retire une clé, elle
# manquera ici et les thèmes fourniraient une couleur que plus personne ne consomme.
$manquantes = $false
foreach ($polarite in @('Dark', 'Light')) {
    $absentes = $clefsDuTheme | Where-Object { $clefsDeTheme[$polarite] -notcontains $_ }
    if ($absentes) {
        Write-Host "Clés attendues introuvables dans $polarite.xaml :" -ForegroundColor Red
        $absentes | ForEach-Object { Write-Host "  $_" -ForegroundColor Red }
        $manquantes = $true
    }
}
if ($manquantes) {
    Write-Host 'Le thème Fluent amont a changé : ajuster $clefsDuTheme.' -ForegroundColor Red
    exit 1
}

Write-Host "`nFragments écrits dans $sortie" -ForegroundColor Green
Write-Host ("Chaque thème doit fournir {0} couleurs :" -f ($clefsDuTheme.Count + 3))
$clefsDuTheme | Sort-Object | ForEach-Object { Write-Host "  $_" }
Write-Host '  ClypherAccent / ClypherAccentFill / ClypherAccentText'
