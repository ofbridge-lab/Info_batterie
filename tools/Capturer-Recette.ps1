<#
.SYNOPSIS
  Captures de recette : la fenêtre réelle (données du PC) en sombre et en clair, graphiques repliés et dépliés.
  Ne modifie pas la préférence d'apparence (option --theme = session seulement).
.PARAMETER Exe     BatteryMonitor.exe à tester (par défaut : build Debug).
.PARAMETER Sortie  Dossier des PNG (par défaut : tests\captures).
#>
[CmdletBinding()]
param([string]$Exe = '', [string]$Sortie = '')
$ErrorActionPreference = 'Stop'
$here = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$root = Split-Path $here -Parent
if (-not $Exe) { $Exe = Join-Path $root 'src\OfbridgeLab.BatteryMonitor.App\bin\Debug\net48\BatteryMonitor.exe' }
if (-not $Sortie) { $Sortie = Join-Path $root 'tests\captures' }
[void][IO.Directory]::CreateDirectory($Sortie)
$cas = @(
    @{ Nom = 'sombre';            Args = @('--theme', 'Dark') },
    @{ Nom = 'clair';             Args = @('--theme', 'Light') },
    @{ Nom = 'sombre_historique'; Args = @('--theme', 'Dark', '--expand', 'timeline') },
    @{ Nom = 'clair_usure';       Args = @('--theme', 'Light', '--expand', 'wear') }
)
foreach ($c in $cas) {
    $png = Join-Path $Sortie ($c.Nom + '.png')
    $p = Start-Process -FilePath $Exe -ArgumentList ($c.Args + @('--capture', ('"' + $png + '"'))) -PassThru
    if (-not $p.WaitForExit(90000)) { $p.Kill(); Write-Warning "$($c.Nom) : délai dépassé" ; continue }
    if (Test-Path -LiteralPath $png) { Write-Host "$($c.Nom) : $png" } else { Write-Warning "$($c.Nom) : pas d'image (code $($p.ExitCode))" }
}
