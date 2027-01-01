<#
.SYNOPSIS
  Contrôle de parité sur matériel réel : moteur PowerShell (projet\Battery_Monitor.ps1) contre moteur C# (OfbridgeLab.Battery.Engine),
  sur le MÊME rapport powercfg et les mêmes lectures WMI du PC.

.DESCRIPTION
  1. Extrait du script PowerShell les blocs de calcul (rapport, extraction, garde-fou firmware, cycles, textes des cartes,
     timeline, courbe d'usure, consommation habituelle) — sans l'interface — et les exécute.
  2. Charge OfbridgeLab.Battery.Engine.dll et analyse les rapports que le moteur PowerShell vient de produire.
  3. Compare champ par champ. Code de sortie 0 = parité, 1 = écart.
  À lancer avec Windows PowerShell 5.1 (comme le pilote). Aucune écriture hors de %TEMP% (rapports powercfg, comme le moteur).

.PARAMETER Reference  Script PowerShell de référence (par défaut : ..\projet\Battery_Monitor.ps1).
.PARAMETER Engine     DLL du moteur C# (par défaut : build Debug).
#>
[CmdletBinding()]
param([string]$Reference = '', [string]$Engine = '')
$ErrorActionPreference = 'Stop'
$here = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$root = Split-Path $here -Parent
if (-not $Reference) { $Reference = Join-Path $root 'powershell\Battery_Monitor.ps1' }
if (-not $Engine) { $Engine = Join-Path $root 'src\OfbridgeLab.Battery.Engine\bin\Debug\net48\OfbridgeLab.Battery.Engine.dll' }
$src = [IO.File]::ReadAllText((Resolve-Path -LiteralPath $Reference).Path, [Text.Encoding]::UTF8)

function Get-Block([string]$text, [string]$from, [string]$to) {
    $i = $text.IndexOf($from); if ($i -lt 0) { throw "Repère introuvable dans la référence : $from" }
    $j = $text.IndexOf($to, $i + $from.Length); if ($j -lt 0) { throw "Repère introuvable dans la référence : $to" }
    return $text.Substring($i, $j - $i)
}
# Blocs de calcul uniquement (repères textuels du script PowerShell, pas de numéros de ligne)
$blocks = @(
    (Get-Block $src '$reportPath = "$env:TEMP\battery-report.html"' '# PALETTE — Cyber-HUD'),
    (Get-Block $src 'function Get-TimelineEvents {' '# LAYOUT'),
    (Get-Block $src '$script:typicalMw = 0; $script:typicalInfo = ""' '$script:acDischargeHits = 0'),
    (Get-Block $src '$wearPts = [System.Collections.Generic.List[object]]::new()' '[int]$WEAR_H')
)
# Sans les lignes « # ===… » de fin de bloc ; exécution dans cette portée (variables lisibles ensuite)
# PowerShell déballe les Nullable<T> du moteur C# : $a.Health vaut 85.2 ou $null (pas de .HasValue).
$code = ($blocks -join "`n")
. ([scriptblock]::Create($code))

Add-Type -Path (Resolve-Path -LiteralPath $Engine).Path
$html = if (Test-Path $reportPath) { [IO.File]::ReadAllText($reportPath, [Text.Encoding]::UTF8) } else { '' }
$xml = if (Test-Path $xmlPath) { [IO.File]::ReadAllText($xmlPath, [Text.Encoding]::UTF8) } else { $null }
$report = [OfbridgeLab.Battery.Engine.ReportParser]::Parse($html, $xml)
$snap = (New-Object OfbridgeLab.Battery.Engine.Sources.WmiReader).ReadStartup()
$exeDir = $PSScriptRoot
$paths = [string[]]@((Join-Path $env:ProgramData 'OfbridgeLab\Batterie\batterie-historique.json'), (Join-Path $exeDir 'Historique\batterie-historique.json'))
$shared = [Func[string, OfbridgeLab.Battery.Engine.SharedReference]] { param($k) [OfbridgeLab.Battery.Engine.Sources.SharedHistoryReader]::Read($k, $paths) }
$a = [OfbridgeLab.Battery.Engine.BatteryAnalyzer]::Analyze($report, $snap, $shared)

$fr = [Globalization.CultureInfo]::GetCultureInfo('fr-FR')
function Out-Val($v) { if ($null -eq $v) { '(null)' } elseif ($v -is [datetime]) { $v.ToString('yyyy-MM-dd HH:mm:ss') } elseif ($v -is [double]) { $v.ToString('R', [Globalization.CultureInfo]::InvariantCulture) } else { "$v" } }
function Strip-Volt([string]$t) { (($t -split "`n") | Where-Object { $_ -notmatch 'Tension actuelle' -and $_ -notmatch '^\S+ Batteries' }) -join "`n" }

$rows = [System.Collections.Generic.List[object]]::new()
function Add-Check([string]$name, $ps, $cs) {
    $p = Out-Val $ps; $c = Out-Val $cs
    $rows.Add([pscustomobject]@{ Champ = $name; PowerShell = $p; CSharp = $c; Resultat = $(if ($p -ceq $c) { 'OK' } else { 'ÉCART' }) })
}
Add-Check 'Modèle' $sysModel $a.SystemModel
Add-Check 'Nombre de batteries' $nbBatt $a.NbBatt
Add-Check 'Capacité d''origine (somme)' ([int64]$designCap) $a.DesignCap
Add-Check 'Capacité actuelle (somme)' ([int64]$fullCap) $a.FullCap
Add-Check 'Référence' ([int64]$refCap) $a.RefCap
Add-Check 'Origine variable dans l''historique' $designVaries $a.DesignVaries
Add-Check 'Santé estimée' $healthEstimated $a.HealthEstimated
Add-Check 'Santé (%)' $(if ($null -ne $health) { [double]$health } else { $null }) $a.Health
Add-Check 'Date de référence' $healthRefDate $a.HealthRefDate
Add-Check 'Plus haut relevé' ([int64]$histMax) $a.HistMax
Add-Check 'Cycles (texte)' $cycles $a.Cycles
Add-Check 'Cycles estimés' $cyclesEstimated $a.CyclesEstimated
Add-Check 'Énergie des cycles (mWh)' $(if ($cyclesEstimated) { [int64]$cyclesEnergy } else { 0 }) $a.CyclesEnergy
Add-Check 'Tension nominale (mV)' $(if ($nomMv) { [int64]$nomMv } else { $null }) $a.NominalMv
Add-Check 'Aucune batterie' $noBattery $a.NoBattery
Add-Check 'Fiche technique (hors tension actuelle)' (Strip-Volt $ficheText) (Strip-Volt ($a.FicheText($a.InitialVoltNowMv)))
Add-Check 'Carte Capacités' $capText $a.CapText()
Add-Check 'Jours de timeline' (@($tlDates) -join ',') (($a.Timeline | ForEach-Object { $_.Date.ToString('yyyy-MM-dd') }) -join ',')
Add-Check 'Segments de timeline' ((@($tlDates) | ForEach-Object { @($tlByDate[$_]).Count }) -join ',') (($a.Timeline | ForEach-Object { $_.Segments.Count }) -join ',')
Add-Check 'Relevés d''usure' $wearPts.Count $a.Wear.Count
Add-Check 'Référence d''usure' ([double]$wearRef) $a.WearRef
Add-Check 'Usure (%) relevé par relevé' (($wearPts | ForEach-Object { $_.Pct.ToString('R', [Globalization.CultureInfo]::InvariantCulture) }) -join ';') (($a.Wear | ForEach-Object { $_.Percent.ToString('R', [Globalization.CultureInfo]::InvariantCulture) }) -join ';')
Add-Check 'Chutes brutales' $wearDrops.Count $a.WearDrops.Count
Add-Check 'Consommation habituelle (mW)' ([double]$script:typicalMw) $a.TypicalMw
Add-Check 'Consommation habituelle (texte)' $script:typicalInfo $a.TypicalInfo

foreach ($r in $rows) {
    if ($r.Resultat -eq 'OK') { Write-Host ("OK      {0}" -f $r.Champ) }
    else { Write-Host ("ÉCART   {0}`n   PowerShell : {1}`n   C#         : {2}" -f $r.Champ, $r.PowerShell, $r.CSharp) }
}
$bad = @($rows | Where-Object { $_.Resultat -ne 'OK' }).Count
if ($bad -eq 0) { Write-Host "PARITÉ : $($rows.Count) contrôles identiques." ; exit 0 }
Write-Host "ÉCARTS : $bad sur $($rows.Count)." ; exit 1
