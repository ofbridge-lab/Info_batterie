<#
.SYNOPSIS
  Construit un paquet portable Release : dist\BatteryMonitor_NET_<VERSION>\ (exe unique + dossier licenses). Depuis la 3.0.005, le moteur et la bibliothèque OLDS sont embarqués dans l'exe (Costura.Fody).
  Lance d'abord les tests du moteur ; s'arrête s'ils échouent. Ne touche à aucune autre version.
#>
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$here = if ($PSScriptRoot) { $PSScriptRoot } else { Split-Path -Parent $MyInvocation.MyCommand.Path }
$root = Split-Path $here -Parent
$version = ([IO.File]::ReadAllText((Join-Path $root 'VERSION'))).Trim()
Push-Location $root
try {
    dotnet test tests\OfbridgeLab.Battery.Engine.Tests\OfbridgeLab.Battery.Engine.Tests.csproj -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'Tests du moteur en échec : paquet non construit.' }
    dotnet build src\OfbridgeLab.BatteryMonitor.App\OfbridgeLab.BatteryMonitor.App.csproj -c Release -nologo -v q
    if ($LASTEXITCODE -ne 0) { throw 'Compilation Release en échec.' }
    $bin = Join-Path $root 'src\OfbridgeLab.BatteryMonitor.App\bin\Release\net48'
    $dest = Join-Path $root "dist\BatteryMonitor_NET_$version"
    if (Test-Path -LiteralPath $dest) { throw "Le paquet $dest existe déjà : changer VERSION ou le supprimer à la main." }
    [void][IO.Directory]::CreateDirectory($dest)
    # Exe unique : plus de .dll à côté (Costura les embarque) ; le .config ne contient que supportedRuntime net48, inutile à livrer.
    Copy-Item -LiteralPath (Join-Path $bin 'BatteryMonitor.exe') -Destination $dest
    foreach ($d in @('OfbridgeLab.Battery.Engine.dll', 'OfbridgeLab.Olds.Wpf.dll')) {
        if (Test-Path -LiteralPath (Join-Path $bin $d)) { throw "$d est à côté de l'exe : Costura n'a pas embarqué la bibliothèque, l'exe n'est pas unique." }
    }
    Copy-Item -LiteralPath (Join-Path $bin 'licenses') -Destination $dest -Recurse
    Get-ChildItem -LiteralPath $dest -Recurse -File | ForEach-Object {
        '{0}  {1}' -f (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant(), $_.FullName.Substring($dest.Length + 1)
    } | Set-Content -LiteralPath (Join-Path $dest 'SHA256SUMS.txt') -Encoding ASCII
    Write-Host "Paquet : $dest"
}
finally { Pop-Location }
