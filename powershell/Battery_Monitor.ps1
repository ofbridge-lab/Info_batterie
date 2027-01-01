# ============================================================
# Info Batterie — ofbridge_lab
# Style : Cyber-HUD Tech-Noir (réf. Palette.cs — TechFixerHub.NET)
# ============================================================
# Source de vérité de version : fichier VERSION à la racine du projet.
# Garder $ScriptVersion synchronisé avec VERSION à chaque bump (convention §1).
$ScriptVersion = "2.7.003"

try { [Console]::OutputEncoding = [System.Text.Encoding]::UTF8 } catch { }
Add-Type -AssemblyName System.Windows.Forms
Add-Type -AssemblyName System.Drawing

# ============================================================
# RAPPORT
# ============================================================
$reportPath = "$env:TEMP\battery-report.html"
# Version XML du même rapport : un nœud <Battery> par batterie, valeurs brutes (pas de séparateurs de milliers)
$xmlPath = "$env:TEMP\battery-report.xml"
# Suppression préalable : si powercfg échoue, on ne relit JAMAIS le rapport d'un lancement précédent
Remove-Item $reportPath, $xmlPath -Force -ErrorAction SilentlyContinue

$content = ""
powercfg /batteryreport /output $reportPath | Out-Null
if (Test-Path $reportPath) { $content = Get-Content $reportPath -Raw -Encoding UTF8 }
$reportXml = $null
try {
    powercfg /batteryreport /xml /output $xmlPath | Out-Null
    if (Test-Path $xmlPath) { [xml]$reportXml = Get-Content $xmlPath -Raw -Encoding UTF8 }
} catch { }

# ============================================================
# EXTRACTION  (support mono ET multi-batterie)
# ============================================================
function Get-SystemModel {
    if ($content -match "SYSTEM PRODUCT NAME\s*</td><td>(.*?)</td>") { return $Matches[1].Trim() }
    return "Unknown Device"
}

$sysModel = Get-SystemModel

function Get-XmlText($v) {
    $t = "$v".Trim()
    if ($t -eq "" -or $t -eq "-") { return "—" } else { return $t }
}
function Get-XmlInt($v) {
    [int64]$n = 0
    if ([int64]::TryParse("$v".Trim(), [ref]$n) -and $n -gt 0) { return $n } else { return [int64]0 }
}

# Une entrée par nœud <Battery> : chaque champ est lu DANS son propre nœud, donc une valeur
# absente reste vide pour cette batterie sans décaler les suivantes (≠ ancien appariement par position).
$batteries = [System.Collections.Generic.List[PSObject]]::new()
$xmlBatts  = @(if ($reportXml) { $reportXml.BatteryReport.Batteries.Battery | Where-Object { $_ } })   # @( if ) : voir Update-Charge
[int]$k = 1
foreach ($xb in $xmlBatts) {
    $cyc = Get-XmlInt $xb.CycleCount   # 0 = non communiqué par le firmware (HP : 0 dans tout l'historique), jamais « 0 cycle »
    $batteries.Add([PSCustomObject]@{
        Name      = $(if ("$($xb.Id)".Trim()) { "$($xb.Id)".Trim() } else { "Batterie $k" })
        Mfg       = Get-XmlText $xb.Manufacturer
        Chemistry = Get-XmlText $xb.Chemistry
        DesignCap = Get-XmlInt  $xb.DesignCapacity
        FullCap   = Get-XmlInt  $xb.FullChargeCapacity
        Cycles    = $(if ($cyc -gt 0) { "$cyc" } else { "n.c." })
        Health    = 0.0
        # Garde-fou firmware (voir plus bas) : capacité de référence retenue pour l'usure
        RefCap    = [int64]0; Estimated = $false; RefDate = $null
        RawId     = "$($xb.Id)"; RawMfg = "$($xb.Manufacturer)"; RawSerial = "$($xb.SerialNumber)"
    })
    $k++
}
# Rapport XML indisponible : une batterie générique par batterie vue par Windows (min. 1 pour l'affichage)
if ($batteries.Count -eq 0) {
    $nbWin = [math]::Max(1, @(Get-CimInstance -ClassName Win32_Battery -ErrorAction SilentlyContinue).Count)
    for ([int]$i = 1; $i -le $nbWin; $i++) {
        $batteries.Add([PSCustomObject]@{
            Name = "Batterie $i"; Mfg = "—"; Chemistry = "—"
            DesignCap = [int64]0; FullCap = [int64]0; Cycles = "n.c."; Health = 0.0
            RefCap = [int64]0; Estimated = $false; RefDate = $null; RawId = ""; RawMfg = ""; RawSerial = ""
        })
    }
}
$nbBatt = $batteries.Count

# Repli WMI si le rapport n'a pas fourni les capacités (firmware incomplet).
# Appariement par NOM d'appareil (BatteryStaticData.DeviceName = Id du rapport) puis par InstanceName
# entre classes WMI ; la position n'est utilisée que si les deux listes ont le même nombre de batteries.
$wmiStatic = @(Get-CimInstance -Namespace root\wmi -ClassName BatteryStaticData          -ErrorAction SilentlyContinue)
$wmiFull   = @(Get-CimInstance -Namespace root\wmi -ClassName BatteryFullChargedCapacity -ErrorAction SilentlyContinue)
$sameCount = ($wmiStatic.Count -eq $batteries.Count)
for ([int]$i = 0; $i -lt $batteries.Count; $i++) {
    $b = $batteries[$i]
    if ($b.DesignCap -gt 0 -and $b.FullCap -gt 0) { continue }
    $s = @($wmiStatic | Where-Object { "$($_.DeviceName)".Trim() -eq $b.Name }) | Select-Object -First 1
    if (-not $s -and $sameCount) { $s = $wmiStatic[$i] }
    if ($b.DesignCap -le 0 -and $s -and $s.DesignedCapacity -gt 0) { $b.DesignCap = [int64]$s.DesignedCapacity }
    if ($b.FullCap -le 0) {
        $f = if ($s) { @($wmiFull | Where-Object { $_.InstanceName -eq $s.InstanceName }) | Select-Object -First 1 }
        if (-not $f -and $wmiFull.Count -eq $batteries.Count) { $f = $wmiFull[$i] }
        if ($f -and $f.FullChargedCapacity -gt 0) { $b.FullCap = [int64]$f.FullChargedCapacity }
    }
}
# ============================================================
# GARDE-FOU FIRMWARE : CAPACITÉ D'ORIGINE NON FIABLE
# ============================================================
# Mesuré sur un HP Spectre x360 13-w0XX (BIOS F.52, 24/11/2026) : le firmware RECOPIE la capacité actuelle dans
# DesignCapacity — 85 relevés sur 85 avec DesignCapacity = FullChargeCapacity, valeur « d'origine » allant de 47 020 à
# 58 965 mWh. Calcul brut : santé 100 % ; réalité : ≤ 86,5 %. Une vraie capacité d'origine ne varie jamais : si elle vaut
# la capacité actuelle ET varie dans l'historique, elle est rejetée et la référence devient le PLUS HAUT relevé connu
# (historique du rapport + fichier partagé ofbridge.battery-history/1 écrit par CyclObs). L'usure est alors un MINIMUM.
$histEntries = @(if ($reportXml) { $reportXml.BatteryReport.History.HistoryEntry | Where-Object { $_ } })   # @( if ) : un seul relevé resterait un tableau
# Relevés partiels : capacité d'origine < moitié de la médiane de l'historique (batterie présente une partie du jour seulement,
# capacités moyennées par Windows : ZenBook UX325EA, 20 405 au lieu de 67 292 mWh). Écartés des calculs, gardés sur la courbe.
# Au moins 3 relevés avec capacité d'origine pour parler de médiane (mêmes règles que BatteryAnalyzer.FindPartial du .NET).
function Get-PartialFlags($entries) {
    $flags = New-Object 'bool[]' @($entries).Count
    $d = @(@($entries) | ForEach-Object { Get-XmlInt $_.DesignCapacity } | Where-Object { $_ -gt 0 } | Sort-Object)
    if ($d.Count -lt 3) { return ,$flags }
    [double]$median = if ($d.Count % 2 -eq 1) { $d[[int][math]::Floor($d.Count / 2)] } else { ($d[$d.Count / 2 - 1] + $d[$d.Count / 2]) / 2.0 }
    for ([int]$i = 0; $i -lt @($entries).Count; $i++) {
        [int64]$v = Get-XmlInt @($entries)[$i].DesignCapacity
        $flags[$i] = ($v -gt 0 -and $v -lt $median * 0.5)
    }
    return ,$flags
}
$histPartial = Get-PartialFlags $histEntries
$histDesign  = @(for ($pi0 = 0; $pi0 -lt $histEntries.Count; $pi0++) { if (-not $histPartial[$pi0]) { Get-XmlInt $histEntries[$pi0].DesignCapacity } }) | Where-Object { $_ -gt 0 }
$designVaries = @($histDesign | Select-Object -Unique).Count -gt 1
# Plus haut relevé de l'historique (capacité d'origine déclarée OU pleine charge), avec sa date
$histMax = [int64]0; $histMaxDate = $null
for ([int]$hx = 0; $hx -lt $histEntries.Count; $hx++) {
    if ($histPartial[$hx]) { continue }
    $h = $histEntries[$hx]
    foreach ($v in @((Get-XmlInt $h.DesignCapacity), (Get-XmlInt $h.FullChargeCapacity))) {
        if ($v -gt $histMax) {
            $histMax = $v
            $histMaxDate = try { [datetime]::Parse("$($h.StartDate)", [Globalization.CultureInfo]::InvariantCulture) } catch { $null }
        }
    }
}

# Fichier partagé avec CyclObs (contrat : CONTRAT_batterie-historique_ofbridge.md).
# Clé = SHA-256 de « FABRICANT_PC|MODELE_PC|SERIE_PC|ID|FABRICANT|SERIE » (majuscules) : aucun numéro de série en clair.
function Get-BatteryHistoryKey($b) {
    try {
        $cs  = Get-CimInstance Win32_ComputerSystem -ErrorAction Stop
        $ser = "$((Get-CimInstance Win32_BIOS -ErrorAction Stop).SerialNumber)"
    } catch { return $null }
    $norm = { param($s) (("$s") -replace '\s+', ' ').Trim().ToUpperInvariant() }
    $serN = & $norm $ser
    if (-not $serN -or $serN -in @('TO BE FILLED BY O.E.M.', 'DEFAULT STRING', '0', 'SYSTEM SERIAL NUMBER', 'NONE', 'N/A')) { return $null }
    $raw = (@($cs.Manufacturer, $cs.Model, $ser, $b.RawId, $b.RawMfg, $b.RawSerial) | ForEach-Object { & $norm $_ }) -join '|'
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return ([BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($raw))) -replace '-', '').ToLowerInvariant() }
    finally { $sha.Dispose() }
}
function Get-SharedBatteryReference([string]$key) {
    # Référence = maximum des referenceMWh de la clé, dans les deux emplacements. Lecture tolérante : tout échec = aucune référence.
    $best = [PSCustomObject]@{ MWh = [int64]0; Date = $null }
    if (-not $key) { return $best }
    $exeDir = try { Split-Path ([System.Diagnostics.Process]::GetCurrentProcess().MainModule.FileName) } catch { $null }
    if ($exeDir -and $exeDir -match '(?i)\\(WindowsPowerShell|PowerShell)\\') { $exeDir = $PSScriptRoot }
    $paths = @((Join-Path $env:ProgramData 'OfbridgeLab\Batterie\batterie-historique.json'))
    if ($exeDir) { $paths += (Join-Path $exeDir 'Historique\batterie-historique.json') }
    foreach ($p in $paths) {
        try {
            if (-not (Test-Path -LiteralPath $p)) { continue }
            $j = [IO.File]::ReadAllText($p, [Text.Encoding]::UTF8) | ConvertFrom-Json
            if ($j.schema -ne 'ofbridge.battery-history/1' -or -not $j.batteries) { continue }
            $entries = @($j.batteries.$key)
            foreach ($e in $entries) {
                $v = Get-XmlInt $e.referenceMWh
                if ($v -gt $best.MWh) {
                    $best.MWh  = $v
                    $best.Date = try { [datetime]::Parse("$($e.referenceDate)", [Globalization.CultureInfo]::InvariantCulture) } catch { $null }
                }
            }
        } catch { }
    }
    return $best
}

foreach ($b in $batteries) {
    if ($b.FullCap -le 0) { continue }
    $unreliable = ($b.DesignCap -le 0) -or ($b.DesignCap -eq $b.FullCap -and $designVaries)
    if (-not $unreliable) { $b.RefCap = $b.DesignCap; continue }
    # Candidats : capacité actuelle, fichier partagé, et l'historique du rapport (valeurs du PACK : 1 batterie seulement)
    $ref = $b.FullCap; $refDate = $null
    $shared = Get-SharedBatteryReference (Get-BatteryHistoryKey $b)
    if ($shared.MWh -gt $ref) { $ref = $shared.MWh; $refDate = $shared.Date }
    if ($nbBatt -eq 1 -and $histMax -gt $ref) { $ref = $histMax; $refDate = $histMaxDate }
    if ($ref -gt $b.FullCap -or $b.DesignCap -gt 0) { $b.RefCap = $ref; $b.Estimated = $true; $b.RefDate = $refDate }
}

# Santé = $null quand elle ne peut pas être calculée (≠ 0 %, qui signifierait une batterie morte)
foreach ($b in $batteries) {
    $b.Health = if ($b.RefCap -gt 0 -and $b.FullCap -gt 0) { [math]::Min(100.0, [math]::Round(($b.FullCap / $b.RefCap) * 100, 1)) } else { $null }
}

# Agrégats pack (santé globale calculée sur les totaux — correct pour 1 ou N batteries)
$battName  = $batteries[0].Name
$mfg       = $batteries[0].Mfg
$chemistry = $batteries[0].Chemistry
$designCap = ($batteries | Measure-Object -Property DesignCap -Sum).Sum
$fullCap   = ($batteries | Measure-Object -Property FullCap   -Sum).Sum
$refCap    = ($batteries | Measure-Object -Property RefCap    -Sum).Sum
$healthEstimated = @($batteries | Where-Object { $_.Estimated }).Count -gt 0
$healthRefDate   = @($batteries | Where-Object { $_.RefDate } | ForEach-Object { $_.RefDate }) | Select-Object -First 1
# Plusieurs batteries : l'historique du rapport est celui du PACK — son plus haut relevé borne aussi la référence totale
if ($nbBatt -gt 1 -and $healthEstimated -and $histMax -gt $refCap) { $refCap = $histMax; $healthRefDate = $histMaxDate }
$cyclesList = ($batteries | ForEach-Object { $_.Cycles })
$cycles    = if (@($cyclesList | Where-Object { $_ -ne 'n.c.' }).Count -eq 0) { "non communiqué (firmware)" } else { ($cyclesList -join " / ") }

# Drapeau BatteryChanged confirmé = changement réel de batterie : par rapport au relevé précédent, la capacité à pleine charge
# remonte d'au moins 10 % (une batterie neuve récupère de la capacité) ou la capacité d'origine change d'au moins 10 %.
# Une baisse seule ne confirme pas (relevé partiel possible). Sans relevé précédent exploitable : non confirmé.
# (mêmes règles que BatteryAnalyzer.IsChangeConfirmed du .NET)
function Test-ChangeConfirmed($entries, [int]$index, $partial) {
    $cur = $entries[$index]
    if ($partial[$index]) { return $false }
    for ([int]$i = $index - 1; $i -ge 0; $i--) {
        if ($partial[$i]) { continue }
        [int64]$pf = Get-XmlInt $entries[$i].FullChargeCapacity; [int64]$pd = Get-XmlInt $entries[$i].DesignCapacity
        if ($pf -le 0 -and $pd -le 0) { continue }
        [int64]$cf = Get-XmlInt $cur.FullChargeCapacity; [int64]$cd = Get-XmlInt $cur.DesignCapacity
        $fullUp = ($pf -gt 0 -and $cf -gt 0 -and $cf -ge $pf * 1.10)
        $designMoved = ($pd -gt 0 -and $cd -gt 0 -and [math]::Abs($cd - $pd) -ge $pd * 0.10)
        return ($fullUp -or $designMoved)
    }
    return $false
}
# ── Cycles estimés (firmware muet) ──────────────────────────
# Un cycle = une capacité pleine consommée, même en plusieurs fois. Chaque relevé de l'historique du rapport donne l'énergie
# consommée sur batterie pendant sa période (ActiveDcEnergy en marche + CsDcEnergy en veille moderne) : cycles ≈ Σ énergie /
# capacité pleine de la période. Valeur du PACK (l'historique est global). C'est un MINIMUM : rien n'est connu avant le début
# de l'historique, qui n'est PAS la date d'installation de Windows (PC HP, 24/11/2026 : Windows installé le 07/05/2022, mis à
# niveau le 25/02/2026, historique batterie à partir du 26/01/2024). BatteryChanged confirmé (saut de capacité ≥ 10 %) → on repart de zéro.
# Mesuré sur ce PC : ≈ 137 cycles sur 1 033 jours ; recoupé sur 3 jours avec RecentUsage (même ordre, ±20 %) → indicatif.
$cyclesEstimated = $false; $cyclesEst = $null; $cyclesFrom = $null; $cyclesBattChanged = $false
if ($cycles -eq "non communiqué (firmware)" -and $histEntries.Count -gt 0) {
    [double]$sumCyc = 0; [int64]$sumE = 0; $from = $null
    for ([int]$hi = 0; $hi -lt $histEntries.Count; $hi++) {
        if ($histPartial[$hi]) { continue }   # capacités moyennées sur un jour incomplet : cycles = énergie ÷ capacité faussés
        $h = $histEntries[$hi]
        # BatteryChanged signale aussi une simple déconnexion : remise à zéro seulement si le drapeau est confirmé (Test-ChangeConfirmed)
        if ("$($h.BatteryChanged)".Trim() -notin @('', '0') -and (Test-ChangeConfirmed $histEntries $hi $histPartial)) { $sumCyc = 0; $sumE = 0; $from = $null; $cyclesBattChanged = $true }
        if (-not $from) {
            $from = try { [datetime]::Parse("$($h.LocalStartDate)", [Globalization.CultureInfo]::InvariantCulture) } catch { $null }
        }
        [int64]$e = (Get-XmlInt $h.ActiveDcEnergy) + (Get-XmlInt $h.CsDcEnergy)
        [int64]$f = Get-XmlInt $h.FullChargeCapacity
        if ($e -gt 0 -and $f -gt 0) { $sumCyc += $e / $f; $sumE += $e }
    }
    if ($sumE -gt 0 -and $from) {
        $cyclesEstimated = $true
        $cyclesEst  = [int][math]::Floor($sumCyc)      # « au moins » : arrondi par défaut
        $cyclesFrom = $from
        $cyclesEnergy = $sumE
        $cycles = if ($cyclesEst -lt 1) { "< 1 depuis le {0}" -f $from.ToString('dd/MM/yyyy') }   # jamais « ≥ 0 »
                  else { "≥ {0} depuis le {1}" -f $cyclesEst, $from.ToString('dd/MM/yyyy') }
    }
}
# Santé pack : uniquement si TOUTES les batteries ont des capacités exploitables (sinon total faussé)
$capsOK    = @($batteries | Where-Object { $null -eq $_.Health }).Count -eq 0
$health    = if ($capsOK -and $refCap -gt 0) { [math]::Min(100.0, [math]::Round(($fullCap / $refCap) * 100, 1)) } else { $null }
$battWMI   = @(Get-CimInstance -ClassName Win32_Battery -ErrorAction SilentlyContinue)   # une seule requête (avant : 3)
$noBattery = $battWMI.Count -eq 0

# ── Tension ─────────────────────────────────────────────────
# Win32_Battery.DesignVoltage était affichée comme « Voltage » : c'est en réalité la tension ACTUELLE (identique à
# BatteryStatus.Voltage, variable : 12,77 / 12,37 / 12,34 V d'une capture à l'autre sur le HP). La vraie tension NOMINALE
# n'est donnée que par BatteryStaticData, lisible en administrateur seulement → affichée seulement si elle existe.
$nomMv = @($wmiStatic | Where-Object { $_.DesignVoltage -gt 0 } | ForEach-Object { [int64]$_.DesignVoltage }) | Select-Object -First 1
# Repli sans droits admin : Win32_PortableBattery.DesignVoltage = vraie tension NOMINALE (11 550 mV sur le HP le 25/11,
# fixe, ≠ Win32_Battery.DesignVoltage qui suit la tension actuelle)
if (-not $nomMv) {
    $nomMv = @(Get-CimInstance -ClassName Win32_PortableBattery -ErrorAction SilentlyContinue |
               Where-Object { $_.DesignVoltage -gt 0 } | ForEach-Object { [int64]$_.DesignVoltage }) | Select-Object -First 1
}
$script:voltNowMv = @($battWMI | Where-Object { $_.DesignVoltage -gt 0 } | ForEach-Object { [int64]$_.DesignVoltage }) | Select-Object -First 1
function Format-Volt($mv) {   # toujours 2 décimales (« 12.90 V », pas « 12.9 V » qui sautait d'une largeur à l'autre)
    if ($mv -gt 0) { ($mv / 1000).ToString('0.00', [Globalization.CultureInfo]::InvariantCulture) + " V" } else { "—" }
}

# ── Contenu des cartes (adapté au nombre de batteries) ──────
# Fiche reconstruite à chaque nouvelle tension lue (Update-Charge, toutes les 5 s)
function Get-FicheText {
    if ($nbBatt -le 1) {
        $t = "• Fabricant : $mfg`n• Modèle : $battName`n• Chimie : $chemistry"
        if ($nomMv) { $t += "`n• Tension nominale : $(Format-Volt $nomMv)" }
        return $t + "`n• Tension actuelle : $(Format-Volt $script:voltNowMv)"
    }
    $sbF = "• Batteries : $nbBatt   ·   $(Format-Volt $script:voltNowMv)`n"
    [int]$i = 1
    foreach ($b in $batteries) { $sbF += "• B$i : $($b.Mfg) · $($b.Chemistry)`n"; $i++ }
    return $sbF.TrimEnd("`n")
}
$ficheText = Get-FicheText
if ($nbBatt -le 1) {
    $fmtCap    = { param($v) if ($v -gt 0) { '{0:N0} mWh' -f $v } else { 'non communiquée' } }
    if ($healthEstimated) {
        # Capacité d'origine rejetée : on montre ce que dit le firmware ET la référence réellement utilisée
        # Jamais le chiffre du firmware : c'est une COPIE de la capacité actuelle (HP), l'afficher faisait croire que
        # l'usine et l'actuelle étaient égales. L'explication détaillée est dans la bulle « i » du bloc Santé.
        $usine   = if ($designCap -gt 0) { 'inconnue (firmware)' } else { 'non communiquée' }
        $capText = "• Usine : {0}`n• Référence : {1}`n• Actuelle : {2}`n• Cycles : {3}" -f $usine, (& $fmtCap $refCap), (& $fmtCap $fullCap), $cycles
    } else {
        $capText = "• Usine : {0}`n• Actuelle : {1}`n• Cycles : {2}" -f (& $fmtCap $designCap), (& $fmtCap $fullCap), $cycles
    }
} else {
    # Valeur manquante → « ? » dans le détail, et total marqué incomplet (jamais une somme partielle muette)
    $fmtDet = { param($v) if ($v -gt 0) { '{0:N0}' -f $v } else { '?' } }
    $fmtTot = { param($sum, $prop)
        if (@($batteries | Where-Object { $_.$prop -le 0 }).Count -gt 0) { 'incomplet' } else { '{0:N0} mWh' -f $sum } }
    $detD = ($batteries | ForEach-Object { & $fmtDet $_.DesignCap }) -join " / "
    $detF = ($batteries | ForEach-Object { & $fmtDet $_.FullCap })   -join " / "
    $capText = "• Usine (tot.) : {0}`n• Actuelle (tot.) : {1}`n• Détail usine : {2}`n• Détail act. : {3}`n• Cycles : {4}" -f `
        (& $fmtTot $designCap 'DesignCap'), (& $fmtTot $fullCap 'FullCap'), $detD, $detF, $cycles
}

# ============================================================
# PALETTE — Cyber-HUD Tech-Noir (réf. Palette.cs — TechFixerHub.NET)
# ============================================================
$cBG        = [System.Drawing.ColorTranslator]::FromHtml("#0B0C14")   # Bg     Deep Space Black
$cPanel     = [System.Drawing.ColorTranslator]::FromHtml("#0F1020")   # Panel
$cPanelB    = [System.Drawing.ColorTranslator]::FromHtml("#0D0E1C")   # Panel2
$cBorder    = [System.Drawing.ColorTranslator]::FromHtml("#1F2A33")   # Border
$cAccent    = [System.Drawing.ColorTranslator]::FromHtml("#00D4FF")   # Cyan
$cAccent2   = [System.Drawing.ColorTranslator]::FromHtml("#7B4FFF")   # Violet
$cGreen     = [System.Drawing.ColorTranslator]::FromHtml("#41B375")   # Green  OK / sain
$cAmber     = [System.Drawing.ColorTranslator]::FromHtml("#FF8C00")   # Amber  Avertissement
$cRed       = [System.Drawing.ColorTranslator]::FromHtml("#FF3B3B")   # Red    Danger
$cText      = [System.Drawing.ColorTranslator]::FromHtml("#C8E4FF")   # corps
$cTextMid   = [System.Drawing.ColorTranslator]::FromHtml("#4A7A8C")   # Muted
$cTextDim   = [System.Drawing.ColorTranslator]::FromHtml("#2A4A55")   # Dim
$cWhite     = [System.Drawing.Color]::White

$clrAC      = $cAccent                                                # AC / secteur → Cyan
$clrBatt    = $cAmber                                                 # Batterie     → Amber
$clrSuspend = [System.Drawing.ColorTranslator]::FromHtml("#14202A")  # Veille (teinte Border sombre)
$clrInact   = [System.Drawing.ColorTranslator]::FromHtml("#0D0E1C")  # fond piste inactive (Panel2)
$clrUnknown = [System.Drawing.ColorTranslator]::FromHtml("#333355")  # source inconnue (timeline)

# ============================================================
# RESSOURCES GDI PARTAGÉES
# ============================================================
# Créées UNE fois et libérées à la fermeture. Les recréer dans chaque Paint (bloc charge redessiné
# toutes les 5 s) accumulait des handles GDI non libérés sur les sessions longues.
$gdi = @{
    PenViolet = New-Object System.Drawing.Pen($cAccent2, 1)
    PenCyan   = New-Object System.Drawing.Pen($cAccent, 1)
    PenBorder = New-Object System.Drawing.Pen($cBorder, 1)
    PenMark   = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(35, 38, 65), 1)
    PenNoon   = New-Object System.Drawing.Pen([System.Drawing.Color]::FromArgb(55, 58, 95), 1)
    BrCyan    = New-Object System.Drawing.SolidBrush($cAccent)
    BrViolet  = New-Object System.Drawing.SolidBrush($cAccent2)
    BrWhite   = New-Object System.Drawing.SolidBrush($cWhite)
    BrText    = New-Object System.Drawing.SolidBrush($cText)
    BrMuted   = New-Object System.Drawing.SolidBrush($cTextMid)
    BrDim     = New-Object System.Drawing.SolidBrush($cTextDim)
    BrPanelB  = New-Object System.Drawing.SolidBrush($cPanelB)
    BrInact   = New-Object System.Drawing.SolidBrush($clrInact)
    BrFill    = New-Object System.Drawing.SolidBrush($cWhite)   # pinceau réutilisable : on change .Color
    F9        = New-Object System.Drawing.Font("Consolas", 9)
    F10       = New-Object System.Drawing.Font("Consolas", 10, [System.Drawing.FontStyle]::Regular)
    F10B      = New-Object System.Drawing.Font("Consolas", 10, [System.Drawing.FontStyle]::Bold)
    F11B      = New-Object System.Drawing.Font("Consolas", 11, [System.Drawing.FontStyle]::Bold)
    F12B      = New-Object System.Drawing.Font("Consolas", 12, [System.Drawing.FontStyle]::Bold)
    F22B      = New-Object System.Drawing.Font("Consolas", 22, [System.Drawing.FontStyle]::Bold)
    F28B      = New-Object System.Drawing.Font("Consolas", 28, [System.Drawing.FontStyle]::Bold)
}

# ============================================================
# TIMELINE DATA
# ============================================================
function Get-TimelineEvents {
    # 3e cellule class="acdc" obligatoire : seul le tableau « Recent usage » l'a. Le tableau « Battery usage »
    # a la même structure mais une DURÉE à cette place — sans ce filtre ses lignes s'intercalaient (blocs gris).
    # [^<]* et non (.*?) : avec Singleline, .*? déborde sur les lignes suivantes quand le filtre échoue
    # → retour arrière catastrophique (mesuré : 62 s au lieu de 1 ms).
    $rows = [regex]::Matches($content,
        '<tr[^>]*>\s*<td[^>]*class="dateTime"[^>]*><span[^>]*class="date"[^>]*>([^<]*)</span>\s*<span[^>]*class="time"[^>]*>([^<]*)</span></td>\s*<td[^>]*class="state"[^>]*>([^<]*)</td>\s*<td[^>]*class="acdc"[^>]*>([^<]*)</td>\s*<td[^>]*>([^<]*)</td>',
        [System.Text.RegularExpressions.RegexOptions]::Singleline)

    $events = [System.Collections.Generic.List[PSObject]]::new()
    $currentDate = ""
    foreach ($row in $rows) {
        $rawDate = $row.Groups[1].Value.Trim()
        $time    = $row.Groups[2].Value.Trim()
        $state   = ($row.Groups[3].Value -replace '<[^>]+>','').Trim()
        $source  = ($row.Groups[4].Value -replace '<[^>]+>','').Trim()
        $cap     = ($row.Groups[5].Value -replace '<[^>]+>','').Trim()
        if ($rawDate -match '\d{4}-\d{2}-\d{2}') { $currentDate = $rawDate.Trim() }
        if ($currentDate -eq "" -or $time -eq "") { continue }
        try { $dt = [datetime]::ParseExact("$currentDate $time", "yyyy-MM-dd HH:mm:ss", $null) }
        catch { continue }
        $events.Add([PSCustomObject]@{ DateTime=$dt; Date=$currentDate; Time=$time; State=$state; Source=$source; Capacity=$cap })
    }
    return $events
}

$tlEvents = Get-TimelineEvents
$tlByDate = [System.Collections.Generic.Dictionary[string, System.Collections.Generic.List[PSObject]]]::new()
foreach ($ev in $tlEvents) {
    if (-not $tlByDate.ContainsKey($ev.Date)) { $tlByDate[$ev.Date] = [System.Collections.Generic.List[PSObject]]::new() }
    $tlByDate[$ev.Date].Add($ev)
}
$tlDates = ($tlByDate.Keys | Sort-Object | Select-Object -Last 3)

# ============================================================
# LAYOUT
# ============================================================
[int]$W = 580

[int]$Y_HEADER   = 0
[int]$Y_CARDS    = 58
[int]$Y_HEALTH   = 186   # cartes ramenées de 140 à 116 px (2.7.000) : tout ce qui suit remonte de 24
[int]$Y_CHARGE   = 280   # bloc Santé ramené à 80 px (2.3.001), cartes à 116 px (2.7.000)
[int]$Y_TL_TITLE = 388
[int]$Y_TL_PANEL = 410

[int]$ROW_H   = 82
[int]$BAR_H   = 34
[int]$LEGEND_H = 32
[int]$nbDays  = $tlDates.Count
[int]$panelH  = $nbDays * $ROW_H + $LEGEND_H

[int]$BAR_L   = 88
[int]$BAR_R   = 558
[int]$BAR_W   = $BAR_R - $BAR_L

[int]$Y_BTNS  = $Y_TL_PANEL + $panelH + 14
[int]$Y_SIG   = $Y_BTNS + 44
[int]$FORM_H  = $Y_SIG + 22

# ============================================================
# FORMULAIRE
# ============================================================
# Chrome de fenêtre repris de TechCheck (Theme\CyberChrome.xaml) : pas de cadre Windows, barre de titre custom
# #08090F de 34 px (titre cyan Consolas 12 gras, filet bas Border), bouton fermer 46×34 « ✕ » rouge #FF3B3B → survol
# plein rouge / croix Bg, bordure 1 px Border autour de la fenêtre, aucun radius. Le contenu vit dans $body, sous la barre.
[int]$TITLE_H = 34
$form = New-Object System.Windows.Forms.Form
$form.Text            = "Battery Monitor  ·  $sysModel"
$form.ClientSize      = New-Object System.Drawing.Size(($W + 22), ($FORM_H + $TITLE_H + 2))
$form.StartPosition   = "CenterScreen"
$form.BackColor       = $cBorder                  # visible sur 1 px autour de la barre et du contenu = bordure
$form.FormBorderStyle = "None"
$form.MaximizeBox     = $false

$titleBar = New-Object System.Windows.Forms.Panel
$titleBar.Location  = New-Object System.Drawing.Point(1, 1)
$titleBar.Size      = New-Object System.Drawing.Size(($W + 20), $TITLE_H)
$titleBar.BackColor = [System.Drawing.ColorTranslator]::FromHtml("#08090F")
$titleBar.Add_Paint({
    param($s, $e)
    $e.Graphics.DrawLine($gdi.PenBorder, 0, ($s.Height - 1), $s.Width, ($s.Height - 1))
    # Zone de texte arrêtée avant les 2 boutons (réduire + fermer = 92 px) : « … » si le nom du PC est trop long
    $rTitle = New-Object System.Drawing.Rectangle(12, 0, ($s.Width - 92 - 20), ($s.Height - 1))
    [System.Windows.Forms.TextRenderer]::DrawText($e.Graphics, $form.Text, $gdi.F12B, $rTitle, $cAccent,
        ([System.Windows.Forms.TextFormatFlags]::VerticalCenter -bor [System.Windows.Forms.TextFormatFlags]::EndEllipsis -bor
         [System.Windows.Forms.TextFormatFlags]::SingleLine -bor [System.Windows.Forms.TextFormatFlags]::NoPrefix))
})
# Déplacement de la fenêtre en tirant la barre (sans P/Invoke : pas de compilation C# au démarrage)
$script:dragFrom = $null
$titleBar.Add_MouseDown({ param($s, $e) if ($e.Button -eq 'Left') { $script:dragFrom = $e.Location } })
$titleBar.Add_MouseMove({
    param($s, $e)
    if ($script:dragFrom) {
        $form.Location = New-Object System.Drawing.Point(($form.Left + $e.X - $script:dragFrom.X), ($form.Top + $e.Y - $script:dragFrom.Y))
    }
})
$titleBar.Add_MouseUp({ $script:dragFrom = $null })

$btnClose = New-Object System.Windows.Forms.Label
$btnClose.Text      = [string][char]0x2715
$btnClose.Font      = New-Object System.Drawing.Font("Consolas", 14, [System.Drawing.FontStyle]::Bold)
$btnClose.ForeColor = $cRed
$btnClose.BackColor = [System.Drawing.Color]::Transparent
$btnClose.TextAlign = "MiddleCenter"
$btnClose.Size      = New-Object System.Drawing.Size(46, ($TITLE_H - 1))
$btnClose.Location  = New-Object System.Drawing.Point(($titleBar.Width - 46), 0)
$btnClose.Cursor    = [System.Windows.Forms.Cursors]::Hand
$btnClose.Add_MouseEnter({ $this.BackColor = $cRed; $this.ForeColor = $cBG })
$btnClose.Add_MouseLeave({ $this.BackColor = [System.Drawing.Color]::Transparent; $this.ForeColor = $cRed })
$btnClose.Add_Click({ $form.Close() })
(New-Object System.Windows.Forms.ToolTip).SetToolTip($btnClose, "Fermer")
$titleBar.Controls.Add($btnClose)

# Bouton réduire (2.7.000) : perdu avec le cadre TechCheck (sans cadre Windows, ni bouton ni clic dans la barre des tâches
# ne réduisaient la fenêtre). Même gabarit que la croix, à sa gauche ; « ─ » cyan, survol plein cyan / trait Bg.
# Un clic sur l'icône de la barre des tâches restaure la fenêtre réduite.
$btnMin = New-Object System.Windows.Forms.Label
$btnMin.Text      = ""   # trait dessiné (le « ─ » de Consolas sortait court et trop haut, mesuré à l'écran le 26/11)
$btnMin.ForeColor = $cAccent
$btnMin.Add_Paint({
    param($s, $e)
    $gdi.BrFill.Color = $s.ForeColor
    $e.Graphics.FillRectangle($gdi.BrFill, [int](($s.Width - 14) / 2), [int]($s.Height / 2), 14, 2)
})
$btnMin.BackColor = [System.Drawing.Color]::Transparent
$btnMin.TextAlign = "MiddleCenter"
$btnMin.Size      = New-Object System.Drawing.Size(46, ($TITLE_H - 1))
$btnMin.Location  = New-Object System.Drawing.Point(($titleBar.Width - 92), 0)
$btnMin.Cursor    = [System.Windows.Forms.Cursors]::Hand
$btnMin.Add_MouseEnter({ $this.BackColor = $cAccent; $this.ForeColor = $cBG })
$btnMin.Add_MouseLeave({ $this.BackColor = [System.Drawing.Color]::Transparent; $this.ForeColor = $cAccent })
$btnMin.Add_Click({
    $this.BackColor = [System.Drawing.Color]::Transparent; $this.ForeColor = $cAccent   # pas d'état survol au retour
    $form.WindowState = [System.Windows.Forms.FormWindowState]::Minimized
})
(New-Object System.Windows.Forms.ToolTip).SetToolTip($btnMin, "Réduire")
$titleBar.Controls.Add($btnMin)
$form.Controls.Add($titleBar)

# Zone de contenu : mêmes coordonnées qu'avant (0,0 = coin haut-gauche sous la barre de titre)
$body = New-Object System.Windows.Forms.Panel
$body.Location  = New-Object System.Drawing.Point(1, ($TITLE_H + 1))
$body.Size      = New-Object System.Drawing.Size(($W + 20), $FORM_H)
$body.BackColor = $cBG
$form.Controls.Add($body)
$form.KeyPreview = $true
$form.Add_KeyDown({ param($s, $e) if ($e.KeyCode -eq 'Escape') { $form.Close() } })   # plus de croix système : Échap ferme aussi

# Icône embarquée en base64
$iconB64 = @"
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
"@
try {
    $iconBytes  = [System.Convert]::FromBase64String($iconB64)
    $iconStream = New-Object System.IO.MemoryStream(,$iconBytes)
    $form.Icon  = New-Object System.Drawing.Icon($iconStream)
    $iconStream.Dispose()
} catch { }

# ============================================================
# HELPER : panneau GDI avec bord néon
# ============================================================
function Add-GlowPanel {
    param([int]$X, [int]$Y, [int]$W, [int]$H, [System.Drawing.Color]$BorderColor)
    $p = New-Object System.Windows.Forms.Panel
    $p.Location  = New-Object System.Drawing.Point($X, $Y)
    $p.Size      = New-Object System.Drawing.Size($W, $H)
    $p.BackColor = $cPanelB
    $p.Add_Paint({
        param($s, $e)
        $e.Graphics.DrawRectangle($s.Tag, 0, 0, ($s.Width - 1), ($s.Height - 1))
    })
    $p.Tag = New-Object System.Drawing.Pen($BorderColor, 1)   # stylo propre au panneau, créé une fois
    $p.Add_Disposed({ $this.Tag.Dispose() })
    return $p
}

# ============================================================
# HEADER
# ============================================================
$headerPanel = New-Object System.Windows.Forms.Panel
$headerPanel.Location  = New-Object System.Drawing.Point(0, 0)
$headerPanel.Size      = New-Object System.Drawing.Size(600, 56)
$headerPanel.BackColor = $cPanel
$headerPanel.Add_Paint({
    param($s, $e)
    $g = $e.Graphics
    $g.DrawLine($gdi.PenViolet, 0, 55, 600, 55)
    $g.FillRectangle($gdi.BrCyan, 20, 20, 3, 18)
})
$body.Controls.Add($headerPanel)

$lblDevice = New-Object System.Windows.Forms.Label
$lblDevice.Text      = $sysModel.ToUpper()
$lblDevice.Font      = New-Object System.Drawing.Font("Consolas", 10, [System.Drawing.FontStyle]::Bold)
$lblDevice.ForeColor = $cAccent
$lblDevice.Location  = New-Object System.Drawing.Point(32, 10)
$lblDevice.Size      = New-Object System.Drawing.Size(500, 18)
$headerPanel.Controls.Add($lblDevice)

$lblSub = New-Object System.Windows.Forms.Label
$lblSub.Text      = "BATTERY MONITOR  ·  OFBRIDGE LAB  ·  v$ScriptVersion"
$lblSub.Font      = New-Object System.Drawing.Font("Consolas", 7, [System.Drawing.FontStyle]::Regular)
$lblSub.ForeColor = $cTextDim
$lblSub.Location  = New-Object System.Drawing.Point(32, 30)
$lblSub.Size      = New-Object System.Drawing.Size(400, 14)
$headerPanel.Controls.Add($lblSub)

# ============================================================
# CARTE FICHE TECHNIQUE
# ============================================================
$cardFiche = Add-GlowPanel 10 $Y_CARDS 278 116 $cAccent2   # 5 lignes max (≈ 104 px avec le titre)
$body.Controls.Add($cardFiche)

$lblFicheTitle = New-Object System.Windows.Forms.Label
$lblFicheTitle.Text      = if ($nbBatt -le 1) { "Fiche Technique" } else { "Fiche Technique · $nbBatt batt." }
$lblFicheTitle.Font      = New-Object System.Drawing.Font("Consolas", 10, [System.Drawing.FontStyle]::Bold)
$lblFicheTitle.ForeColor = $cAccent2
$lblFicheTitle.Location  = New-Object System.Drawing.Point(12, 10)
$lblFicheTitle.AutoSize  = $true
$cardFiche.Controls.Add($lblFicheTitle)

$lblFicheContent = New-Object System.Windows.Forms.Label
$lblFicheContent.Text      = $ficheText
$lblFicheContent.Font      = New-Object System.Drawing.Font("Consolas", 9)
$lblFicheContent.ForeColor = $cText
$lblFicheContent.Location  = New-Object System.Drawing.Point(12, 34)
$lblFicheContent.Size      = New-Object System.Drawing.Size(252, 76)
$cardFiche.Controls.Add($lblFicheContent)

# ============================================================
# CARTE CAPACITÉS
# ============================================================
$cardCap = Add-GlowPanel 296 $Y_CARDS 294 116 $cAccent
$body.Controls.Add($cardCap)

$lblCapTitle = New-Object System.Windows.Forms.Label
$lblCapTitle.Text      = "Capacités"
$lblCapTitle.Font      = New-Object System.Drawing.Font("Consolas", 10, [System.Drawing.FontStyle]::Bold)
$lblCapTitle.ForeColor = $cAccent
$lblCapTitle.Location  = New-Object System.Drawing.Point(12, 10)
$lblCapTitle.AutoSize  = $true
$cardCap.Controls.Add($lblCapTitle)

$lblCapContent = New-Object System.Windows.Forms.Label
$lblCapContent.Text      = $capText
$lblCapContent.Font      = New-Object System.Drawing.Font("Consolas", 9)
$lblCapContent.ForeColor = $cText
$lblCapContent.Location  = New-Object System.Drawing.Point(12, 34)
$lblCapContent.Size      = New-Object System.Drawing.Size(268, 76)
$cardCap.Controls.Add($lblCapContent)

# ============================================================
# BLOC SANTÉ
# ============================================================
$healthPanel = New-Object System.Windows.Forms.Panel
$healthPanel.Location  = New-Object System.Drawing.Point(10, $Y_HEALTH)
$healthPanel.Size      = New-Object System.Drawing.Size(580, 80)
$healthPanel.BackColor = $cPanelB
$healthPanel.Add_Paint({
    param($s, $e)
    $g = $e.Graphics
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias

    $g.DrawRectangle($gdi.PenViolet, 0, 0, ($s.Width-1), ($s.Height-1))
    $g.DrawString("Santé de la batterie", $gdi.F12B, $gdi.BrViolet, [float]14, [float]10)

    if ($null -eq $health) {
        # Donnée absente : on l'affiche comme telle, jamais comme « 0 % »
        $g.DrawString("N/D", $gdi.F22B, $gdi.BrMuted, [float]14, [float]32)
        $msg = if ($noBattery) { "Aucune batterie détectée par Windows." }
               else { "Capacité nominale ou actuelle non fournie par le firmware.`nSanté non calculable — voir le rapport détaillé." }
        $g.DrawString($msg, $gdi.F9, $gdi.BrText, [float]130, [float]38)
        return
    }

    if ($healthEstimated) {
        # Référence = plus haut relevé connu : la santé réelle est AU PLUS cette valeur (usure au moins 100 − santé)
        # Valeur seule : l'explication est dans la bulle d'info (icône « i » à droite du titre, survol)
        $g.DrawString("≤ $health %", $gdi.F22B, $gdi.BrWhite, [float]14, [float]34)
    } else {
        $g.DrawString("$health %", $gdi.F28B, $gdi.BrWhite, [float]14, [float]28)
    }

    [int]$bx = 175; [int]$by = 42; [int]$bw = 380; [int]$bh = 18
    [int]$segments = 20
    [int]$filled   = [int]([math]::Round($health / 100 * $segments))
    [int]$segW     = ($bw - $segments + 1) / $segments

    for ([int]$seg = 0; $seg -lt $segments; $seg++) {
        [int]$sx = $bx + $seg * ($segW + 1)
        if ($seg -lt $filled) {
            # gradient rouge → violet sur les segments remplis
            [int]$r  = [int](255 + (100 - 255) * $seg / $segments)
            [int]$gv = [int](20  + (30  - 20)  * $seg / $segments)
            [int]$b  = [int](80  + (255 - 80)  * $seg / $segments)
            $clrSeg  = [System.Drawing.Color]::FromArgb($r, $gv, $b)
        } else {
            $clrSeg = $clrInact
        }
        $gdi.BrFill.Color = $clrSeg
        $g.FillRectangle($gdi.BrFill, $sx, $by, $segW, $bh)
    }
})
$body.Controls.Add($healthPanel)

# ── Bulles d'info (santé estimée, cycles estimés) ───────────
# Icône carrée « i » (zéro radius) à droite d'un titre, cyan ; survol = inversion comme les boutons HUD, et bulle dessinée
# aux couleurs Cyber-HUD (fond Panel, bord cyan, Consolas) au lieu de l'infobulle jaune de Windows. Une seule bulle partagée.
$tipInfo = New-Object System.Windows.Forms.ToolTip
$tipInfo.OwnerDraw    = $true
$tipInfo.InitialDelay = 80
$tipInfo.ReshowDelay  = 80
$tipInfo.AutoPopDelay = 30000
$tipInfo.Add_Popup({
    param($s, $e)
    $sz = [System.Windows.Forms.TextRenderer]::MeasureText($s.GetToolTip($e.AssociatedControl), $gdi.F9)
    $e.ToolTipSize = New-Object System.Drawing.Size(($sz.Width + 24), ($sz.Height + 20))
})
$tipInfo.Add_Draw({
    param($s, $e)
    $gdi.BrFill.Color = $cPanel
    $e.Graphics.FillRectangle($gdi.BrFill, $e.Bounds)
    $e.Graphics.DrawRectangle($gdi.PenCyan, 0, 0, ($e.Bounds.Width - 1), ($e.Bounds.Height - 1))
    $lines = $e.ToolTipText -split "`n"
    [int]$y = 10
    foreach ($ln in $lines) {
        # 1re ligne = titre cyan gras ; lignes chiffrées à retenir (Usure / Santé / Cycles) en ambre ; le reste en texte courant
        $font = if ($y -eq 10) { $gdi.F10B } else { $gdi.F9 }
        $clr  = if ($y -eq 10) { $cAccent } elseif ($ln -match '^(Usure|Santé réelle|Cycles :)') { $cAmber } else { $cText }
        [System.Windows.Forms.TextRenderer]::DrawText($e.Graphics, $ln, $font, (New-Object System.Drawing.Point(12, $y)), $clr)
        $y += [System.Windows.Forms.TextRenderer]::MeasureText($(if ($ln) { $ln } else { ' ' }), $gdi.F9).Height
    }
})
function Add-InfoIcon($parent, [int]$x, [int]$y, [string]$text) {
    $l = New-Object System.Windows.Forms.Label
    $l.Text      = "i"
    $l.Font      = $gdi.F10B
    $l.ForeColor = $cAccent
    $l.BackColor = $cPanelB
    $l.TextAlign = "MiddleCenter"
    $l.Size      = New-Object System.Drawing.Size(18, 18)
    $l.Location  = New-Object System.Drawing.Point($x, $y)
    $l.Cursor    = [System.Windows.Forms.Cursors]::Help
    $l.Add_Paint({ param($s, $e) $e.Graphics.DrawRectangle($(if ($s.BackColor -eq $cAccent) { $gdi.PenBorder } else { $gdi.PenCyan }), 0, 0, ($s.Width - 1), ($s.Height - 1)) })
    $l.Add_MouseEnter({ $this.BackColor = $cAccent; $this.ForeColor = $cBG })
    $l.Add_MouseLeave({ $this.BackColor = $cPanelB; $this.ForeColor = $cAccent })
    $parent.Controls.Add($l)
    $tipInfo.SetToolTip($l, $text)
    return $l
}

if ($cyclesEstimated) {
    $cycTip = @(
        "CYCLES ESTIMÉS",
        "",
        "Le firmware ne communique pas le nombre de cycles.",
        "Estimation : énergie consommée sur batterie",
        "÷ capacité pleine (1 cycle = 1 batterie pleine",
        "consommée, même en plusieurs fois).",
        "",
        ("Énergie consommée sur batterie : {0:N0} mWh" -f $cyclesEnergy),
        $(if ($cyclesEst -lt 1) { "Cycles : moins de 1" } else { "Cycles : au moins {0}" -f $cyclesEst }),
        "",
        ("Historique Windows à partir du " + $cyclesFrom.ToString('dd/MM/yyyy') + $(if ($cyclesBattChanged) { " (batterie changée ou reconnectée)" } else { "" }) + " :"),
        "les cycles d'avant ne sont pas connus.",
        "Valeur indicative, pas au cycle près."
    ) -join "`n"
    # À droite du titre « Capacités » (Consolas 10 gras ≈ 80 px)
    $lblCycInfo = Add-InfoIcon $cardCap 100 10 $cycTip
}

if ($healthEstimated) {
    $refWhen = if ($healthRefDate) { "plus haut relevé connu, le " + $healthRefDate.ToString('dd/MM/yyyy') } else { "plus haut relevé connu" }
    $origin  = if ($designCap -gt 0) {
        @("La capacité d'origine déclarée par le firmware",
          ("({0:N0} mWh) est égale à la capacité actuelle :" -f $designCap),
          "elle n'est pas fiable.")
    } else { @("Le firmware ne communique pas la capacité", "d'origine de la batterie.") }
    $healthTip = @(
        "SANTÉ ESTIMÉE",
        "") + $origin + @(
        "",
        ("Référence : {0:N0} mWh" -f $refCap),
        $refWhen,
        ("Capacité actuelle : {0:N0} mWh" -f $fullCap),
        "",
        "Usure : au moins $([math]::Round(100 - $health, 1)) %",
        "Santé réelle : au plus $health %"
    ) -join "`n"

    # À droite du titre « Santé de la batterie » (Consolas 12 gras)
    $lblInfo = Add-InfoIcon $healthPanel 212 12 $healthTip
}

# ── Verdict atelier ─────────────────────────────────────────
# Seuils du brief (21/11) : ≥ 80 % BONNE (vert), 60-79 % USÉE (ambre), < 60 % À REMPLACER (rouge).
# Santé ESTIMÉE = un MAXIMUM (la santé réelle est au plus cette valeur) : on ne conclut que ce qui est prouvé.
#   ≤ 59 → À REMPLACER (certain) ; ≤ 79 → USÉE au minimum ; ≥ 80 → À CONFIRMER (une santé ≥ 80 % n'est pas prouvée).
$verdict = $null
if ($null -ne $health) {
    $rules = @("Seuils (capacité actuelle ÷ capacité d'origine) :", "  Bonne : 80 % et plus", "  Usée : 60 à 79 %", "  À remplacer : moins de 60 %", "")
    if (-not $healthEstimated) {
        if     ($health -ge 80) { $verdict = @{ T = "BONNE";        C = $cGreen } }
        elseif ($health -ge 60) { $verdict = @{ T = "USÉE";         C = $cAmber } }
        else                    { $verdict = @{ T = "À REMPLACER";  C = $cRed } }
        $vTip = @("VERDICT : $($verdict.T)", "") + $rules + @("Santé réelle : $health %")
    } else {
        if     ($health -lt 60) { $verdict = @{ T = "À REMPLACER";  C = $cRed } }
        elseif ($health -lt 80) { $verdict = @{ T = "USÉE";         C = $cAmber } }
        else                    { $verdict = @{ T = "À CONFIRMER";  C = $cAccent } }
        $vTip = @("VERDICT : $($verdict.T)", "") + $rules + @("Santé réelle : au plus $health %")
        if ($health -ge 80) {
            $vTip += @("", "La capacité d'origine n'est pas fiable : une santé",
                       "d'au moins 80 % ne peut pas être confirmée.",
                       "Tester l'autonomie réelle (décharge complète).")
        } elseif ($health -ge 60) {
            $vTip += @("", "Usée au minimum : la santé réelle peut être", "plus basse (capacité d'origine non fiable).")
        }
    }
    $lblVerdict = New-Object System.Windows.Forms.Label
    $lblVerdict.Text      = "[ $($verdict.T) ]"
    $lblVerdict.Font      = $gdi.F10B
    $lblVerdict.ForeColor = $verdict.C
    $lblVerdict.BackColor = $cPanelB
    $lblVerdict.TextAlign = "MiddleRight"
    $lblVerdict.Size      = New-Object System.Drawing.Size(170, 20)
    $lblVerdict.Location  = New-Object System.Drawing.Point(($healthPanel.Width - 14 - 170), 11)
    $lblVerdict.Cursor    = [System.Windows.Forms.Cursors]::Help
    $healthPanel.Controls.Add($lblVerdict)
    $tipInfo.SetToolTip($lblVerdict, ($vTip -join "`n"))
}

# ============================================================
# BLOC CHARGE DYNAMIQUE
# ============================================================
$chargePanel = New-Object System.Windows.Forms.Panel
$chargePanel.Location  = New-Object System.Drawing.Point(10, $Y_CHARGE)
$chargePanel.Size      = New-Object System.Drawing.Size(580, 92)
$chargePanel.BackColor = $cPanelB
$chargePanel.Add_Paint({
    param($s, $e)
    $g = $e.Graphics
    $g.DrawRectangle($gdi.PenCyan, 0, 0, ($s.Width-1), ($s.Height-1))
    $g.DrawString("CHARGE LEVEL", $gdi.F10B, $gdi.BrCyan, [float]20, [float]10)
})
$body.Controls.Add($chargePanel)

$chargeLabel = New-Object System.Windows.Forms.Label
$chargeLabel.Text      = "···"
$chargeLabel.Font      = New-Object System.Drawing.Font("Consolas", 22, [System.Drawing.FontStyle]::Bold)
$chargeLabel.ForeColor = $cWhite
$chargeLabel.Location  = New-Object System.Drawing.Point(1, 30)    # 1 px de retrait : ne masque pas le cadre
$chargeLabel.Size      = New-Object System.Drawing.Size(578, 52)
$chargeLabel.TextAlign = "MiddleCenter"
$chargePanel.Controls.Add($chargeLabel)

$stateBar = New-Object System.Windows.Forms.Panel
$stateBar.Location  = New-Object System.Drawing.Point(14, 28)
$stateBar.Size      = New-Object System.Drawing.Size(3, 52)
$stateBar.BackColor = $cTextDim
$chargePanel.Controls.Add($stateBar)
# Au premier plan : ajouté APRÈS $chargeLabel (qu'il chevauche), il était dessous à l'écran et seuls ses 2 px du haut
# dépassaient (DrawToBitmap, utilisé pour les captures de test, ne respecte pas cet ordre et le montrait entier).
$stateBar.BringToFront()

# ── Bascule son (bip de fin de charge) ─────────────────────
# État en mémoire uniquement : rien n'est écrit sur le PC client, retour à ACTIVÉ au prochain lancement.
$script:soundOn = $true
$lblSound = New-Object System.Windows.Forms.Label
$lblSound.Font      = New-Object System.Drawing.Font("Consolas", 8, [System.Drawing.FontStyle]::Bold)
$lblSound.Location  = New-Object System.Drawing.Point(430, 8)
$lblSound.Size      = New-Object System.Drawing.Size(140, 16)
$lblSound.TextAlign = "MiddleRight"
$lblSound.Cursor    = [System.Windows.Forms.Cursors]::Hand
function Update-SoundLabel {
    if ($script:soundOn) { $lblSound.Text = "[ SON : ACTIVÉ ]"; $lblSound.ForeColor = $cAccent }
    else                 { $lblSound.Text = "[ SON : COUPÉ ]";  $lblSound.ForeColor = $cTextMid }
}
$lblSound.Add_Click({ $script:soundOn = -not $script:soundOn; Update-SoundLabel })
$lblSound.Add_MouseEnter({ $this.ForeColor = $cWhite })
$lblSound.Add_MouseLeave({ Update-SoundLabel })
Update-SoundLabel
$chargePanel.Controls.Add($lblSound)
(New-Object System.Windows.Forms.ToolTip).SetToolTip($lblSound, "Activer / couper le bip de fin de charge")

# ── Puissance / autonomie / temps de charge (2.6.000) ──────
# Ligne du titre, entre « CHARGE LEVEL » et « [ SON ] » : ▲ puissance de charge + temps jusqu'à la charge complète,
# ou ▼ puissance de décharge + autonomie restante. Vide quand le firmware ne donne pas la puissance (jamais « 0 W »).
$lblPower = New-Object System.Windows.Forms.Label
$lblPower.Font      = $gdi.F9
$lblPower.ForeColor = $cText
$lblPower.BackColor = $cPanelB
$lblPower.Location  = New-Object System.Drawing.Point(135, 8)
$lblPower.Size      = New-Object System.Drawing.Size(325, 18)   # « ▼ ≈ 9.2 W habituels · autonomie ≈ 5 h 28 » ≈ 300 px
$lblPower.TextAlign = "MiddleLeft"
$chargePanel.Controls.Add($lblPower)

# ============================================================
# TIMER
# ============================================================
# Portée script obligatoire : une affectation simple dans le handler créerait une variable
# locale perdue à chaque tick (le bip se rejouerait toutes les 5 s).
$script:hasBeeped = $false
[int]$FULL_THRESHOLD = 97   # beaucoup de firmwares plafonnent à 97-99 % en fin de charge

# Tailles de police décroissantes pour que le texte d'état tienne dans le bloc (ex. « BRANCHÉ · NE CHARGE PAS
# · 2 batt. » ≈ 700 px en 22 pt pour 580 px disponibles). Créées une fois (cf. ressources GDI partagées).
$chargeFonts = @(22, 19, 16, 14 | ForEach-Object { New-Object System.Drawing.Font("Consolas", $_, [System.Drawing.FontStyle]::Bold) })
[int]$CHARGE_TEXT_MAX_W = 580 - 2 * 24   # marge pour la barre d'état à gauche

function Set-ChargeDisplay([string]$text, [System.Drawing.Color]$color, [string]$tip = "") {
    # Bulle Cyber-HUD sur le texte d'état quand il demande une explication (vide = pas de bulle)
    if ($tip -ne $script:chargeTip) { $tipInfo.SetToolTip($chargeLabel, $tip); $script:chargeTip = $tip }
    $chargeLabel.Cursor = if ($tip) { [System.Windows.Forms.Cursors]::Help } else { [System.Windows.Forms.Cursors]::Default }
    if (-not $text -or $text -notmatch '^\d') {   # AUCUNE BATTERIE / INDISPONIBLE / NON DÉTECTÉE : pas de puissance
        $lblPower.Text = ""
        if ($script:powerTip) { $tipInfo.SetToolTip($lblPower, ""); $script:powerTip = ""; $lblPower.Cursor = [System.Windows.Forms.Cursors]::Default }
    }
    $font = $chargeFonts[-1]
    foreach ($f in $chargeFonts) {
        if ([System.Windows.Forms.TextRenderer]::MeasureText($text, $f).Width -le $CHARGE_TEXT_MAX_W) { $font = $f; break }
    }
    $chargeLabel.Font      = $font
    $chargeLabel.Text      = $text
    $chargeLabel.ForeColor = $color
    $stateBar.BackColor    = $color
    $chargePanel.Invalidate()
}

# Capacités à pleine charge : ne varient pas en cours de session → lues une seule fois
# (chaque requête WMI bloque l'interface ; le rafraîchissement faisait 3 requêtes / 5 s ≈ 175 ms).
$script:fcCache = @(Get-CimInstance -Namespace root\wmi -ClassName BatteryFullChargedCapacity -ErrorAction SilentlyContinue)

# Lecture isolée dans une fonction : les tests la remplacent pour simuler des états impossibles à provoquer sur le PC
# de dev (sur batterie, décharge sur secteur, limite de charge).
function Get-BatteryStatusReadings {
    @(Get-CimInstance -Namespace root\wmi -ClassName BatteryStatus -ErrorAction SilentlyContinue |
      Where-Object { $_.Active -ne $false })
}
# Puissance en mW, ou $null si inconnue. Windows renvoie -2147483648 (0x80000000) pour « inconnu » (mesuré sur le HP :
# DischargeRate = -2147483648 sur secteur) ; on écarte aussi 0x7FFFFFFF et tout négatif.
function Get-ValidRate($v) { if ($null -ne $v -and [int64]$v -ge 0 -and [int64]$v -lt 2147483647) { [int64]$v } else { $null } }
function Format-Duration([double]$h) {
    if ($h -le 0 -or $h -gt 24) { return $null }
    $m = [int][math]::Round($h * 60); return "{0} h {1:00}" -f [math]::Floor($m / 60), ($m % 60)
}
$script:rateHist = [System.Collections.Generic.List[double]]::new()   # 3 dernières puissances (+ charge / − décharge)
$script:stepLog  = [System.Collections.Generic.List[object]]::new()   # paliers de la jauge { T ; R } pour mesurer la puissance

# Consommation habituelle sur batterie (repli quand le firmware ne donne pas la puissance) : sessions ACTIVES sur batterie
# du rapport (RecentUsage, Ac = 0) → Σ énergie consommée / Σ durée. Duration en unités de 100 ns. Exigé : ≥ 30 min cumulées.
# Mesuré sur le HP le 25/11 : 204 755 mWh sur 22,25 h → 9,2 W.
$script:typicalMw = 0; $script:typicalInfo = ""
if ($reportXml) {
    $ruBat = @($reportXml.BatteryReport.RecentUsage.UsageEntry | Where-Object { $_ -and "$($_.Ac)" -eq '0' -and "$($_.EntryType)" -eq 'Active' })
    [double]$eSum = 0; [double]$hSum = 0
    foreach ($u in $ruBat) {
        [int64]$d = 0; [int64]$e = 0
        if ([int64]::TryParse("$($u.Duration)", [ref]$d) -and [int64]::TryParse("$($u.Discharge)", [ref]$e) -and $d -gt 0 -and $e -gt 0) {
            $eSum += $e; $hSum += $d / 36e9
        }
    }
    if ($hSum -ge 0.5) {
        $script:typicalMw = $eSum / $hSum
        $script:typicalInfo = "{0:N0} mWh sur {1:N1} h de batterie" -f $eSum, $hSum
    }
}
$script:acDischargeHits = 0                                           # lectures consécutives « secteur + décharge »

# ── Alertes tirées de « Recent usage » (2.7.002, identique à Battery Monitor .NET 3.0.004) ──
# Cas réel (Asus ZenBook UX325EA, 01/12/2026, batterie HS) : charge figée à 45 % / 7 654 mWh sur secteur du 24/11 au 01/12,
# alors que Windows peut continuer à dire « en charge » ; 4 événements « Battery changed » en 7 jours ; puis plus de batterie.
$STALL_HIST_H = 3; $STALL_LIVE_MIN = 10; $DISC_DAYS = 7; $DISC_MIN = 2
function Test-LimitZone([int]$c) { ($c -ge 55 -and $c -le 61) -or ($c -ge 77 -and $c -le 81) }
function Get-Now { [datetime]::Now }   # remplacée par les tests (horloge simulée)
$script:ua = [pscustomobject]@{ StallPct = $null; StallSince = $null; Disc = 0; LastDisc = $null; LastSeen = $null; LastSeenPct = $null }
if ($reportXml) {
    $uaRows = @(foreach ($u in @($reportXml.BatteryReport.RecentUsage.UsageEntry | Where-Object { $_ })) {
        $ut = try { [datetime]::Parse("$($u.LocalTimestamp)", [Globalization.CultureInfo]::InvariantCulture) } catch { $null }
        if ($ut) {
            [pscustomobject]@{ T = $ut; Type = ("$($u.EntryType)" -replace ' ', '').ToLowerInvariant(); Ac = ("$($u.Ac)".Trim() -eq '1')
                               C = (Get-XmlInt $u.ChargeCapacity); F = (Get-XmlInt $u.FullChargeCapacity) }
        }
    }) | Sort-Object T   # Sort-Object est stable : l'ordre du rapport est gardé à heure égale
    $uaRows = @($uaRows)
    if ($uaRows.Count -gt 0) {
        $uaEnd = $uaRows[-1].T
        $uaChg = @($uaRows | Where-Object { $_.Type -eq 'batterychanged' -and $_.T -ge $uaEnd.AddDays(-$DISC_DAYS) })
        $script:ua.Disc = $uaChg.Count
        if ($uaChg.Count -gt 0) { $script:ua.LastDisc = $uaChg[-1].T }
        # Relevé valide : capacités présentes et cohérentes (le ZenBook a renvoyé 255 % : 43 421 / 17 030 mWh)
        $uaValid = @($uaRows | Where-Object { $_.C -gt 0 -and $_.F -gt 0 -and $_.C -le $_.F })
        if ($uaValid.Count -gt 0) { $script:ua.LastSeen = $uaValid[-1].T; $script:ua.LastSeenPct = [int][math]::Round(100.0 * $uaValid[-1].C / $uaValid[-1].F) }
        # Charge figée : en remontant depuis la fin, même capacité restante, toujours sur secteur. Les relevés sans batterie
        # ou incohérents ne coupent pas la série ; une mise en veille ne dit rien du secteur.
        # ChargeCapacity est la capacité au DÉBUT de chaque relevé : la durée d'un relevé seul ne prouve rien. La série doit
        # compter au moins deux relevés égaux, espacés de 3 h. « Report generated » porte la capacité au moment du rapport :
        # il compte (HP, 06/12/2026 : 74 % à 11:46 puis 100 % au rapport → pas de charge figée).
        $uaStarted = $false; $uaC = 0; $uaF = 0; $uaStart = $uaEnd; $uaRunEnd = $uaEnd
        for ([int]$ui = $uaRows.Count - 1; $ui -ge 0; $ui--) {
            $x = $uaRows[$ui]
            if ($x.Type -eq 'batterychanged') { continue }
            if (-not ($x.C -gt 0 -and $x.F -gt 0 -and $x.C -le $x.F)) { continue }
            $uaSusp = $x.Type -in @('suspend', 'suspended')
            if (-not $uaStarted) {
                if ($uaSusp) { continue }
                if (-not $x.Ac) { break }
                $uaStarted = $true; $uaC = $x.C; $uaF = $x.F; $uaStart = $x.T; $uaRunEnd = $x.T; continue
            }
            if ($x.C -ne $uaC) { break }
            if (-not $x.Ac -and -not $uaSusp) { break }
            $uaStart = $x.T
        }
        if ($uaStarted -and ($uaRunEnd - $uaStart).TotalHours -ge $STALL_HIST_H) {
            [int]$uaPct = [math]::Round(100.0 * $uaC / $uaF)
            if ($uaPct -lt $FULL_THRESHOLD -and -not (Test-LimitZone $uaPct)) { $script:ua.StallPct = $uaPct; $script:ua.StallSince = $uaStart }
        }
    }
}
function Get-DisconnectSentence {
    if ($script:ua.Disc -lt $DISC_MIN) { return "" }
    "Windows a vu la batterie se déconnecter $($script:ua.Disc) fois en $DISC_DAYS jours" +
        $(if ($script:ua.LastDisc) { " (dernière fois le " + $script:ua.LastDisc.ToString('dd/MM/yyyy') + " à " + $script:ua.LastDisc.ToString('HH:mm') + ")." } else { "." })
}
$script:remRef = $null; $script:remRefTime = $null; $script:firstRem = $null; $script:histStallOff = $false

function Update-Charge {
    # Source principale : root\wmi\BatteryStatus (distingue secteur / charge réelle)
    $st  = @(Get-BatteryStatusReadings)
    # Charge pondérée par capacité (mWh restants / mWh pleins) sur les MÊMES batteries (appariées par
    # InstanceName) : une batterie inactive ne doit pas gonfler le dénominateur. Repli : moyenne Win32.
    $ids     = @($st | ForEach-Object { $_.InstanceName })
    $remSum  = [double](($st | Measure-Object -Property RemainingCapacity -Sum).Sum)
    $fullSum = [double]((@($script:fcCache | Where-Object { $ids -contains $_.InstanceName }) |
                         Measure-Object -Property FullChargedCapacity -Sum).Sum)
    # Win32_Battery en repli dès que le calcul pondéré est impossible : pas de BatteryStatus, pas de capacité restante,
    # OU capacité pleine absente / non appariée (2.4.001 — avant, ce dernier cas affichait « NIVEAU DE CHARGE
    # INDISPONIBLE » alors que Win32_Battery.EstimatedChargeRemaining donnait le pourcentage).
    # @( if … ) et non « if … { @(…) } » : l'affectation depuis un if DÉROULE un tableau à 1 élément → $wmi devenait la
    # batterie elle-même, dont .Count vaut $null (objet CIM) → « $wmi.Count -gt 0 » faux → repli JAMAIS utilisé sur un
    # PC mono-batterie (mesuré le 25/11, défaut présent depuis l'origine du repli).
    $wmi = @(if (-not ($remSum -gt 0 -and $fullSum -gt 0)) {
        Get-CimInstance -ClassName Win32_Battery -ErrorAction SilentlyContinue
    })

    # Tension EN DIRECT (BatteryStatus.Voltage, sinon Win32_Battery.DesignVoltage qui, malgré son nom, est la tension
    # actuelle : mesuré identique à BatteryStatus.Voltage au mV près, et variable, le 25/11 sur le HP)
    $mv = @($st | Where-Object { $_.Voltage -gt 0 } | ForEach-Object { [int64]$_.Voltage }) | Select-Object -First 1
    if (-not $mv) { $mv = @($wmi | Where-Object { $_.DesignVoltage -gt 0 } | ForEach-Object { [int64]$_.DesignVoltage }) | Select-Object -First 1 }
    if ($mv -and $mv -ne $script:voltNowMv) { $script:voltNowMv = $mv; $lblFicheContent.Text = Get-FicheText }

    if ($st.Count -eq 0 -and $wmi.Count -eq 0) {
        # Batterie vue dans les 7 derniers jours de l'historique : ce n'est pas un PC sans batterie, elle a disparu
        if ($script:ua.LastSeen -and $script:ua.LastSeen -ge (Get-Now).AddDays(-$DISC_DAYS)) {
            $lostTip = @("BATTERIE NON DÉTECTÉE", "",
                "Windows ne voit plus la batterie, alors qu'elle était",
                ("présente le " + $script:ua.LastSeen.ToString('dd/MM/yyyy') + " à " + $script:ua.LastSeen.ToString('HH:mm') +
                    $(if ($null -ne $script:ua.LastSeenPct) { " ($($script:ua.LastSeenPct) %)." } else { "." })), "",
                "Causes possibles : batterie hors service coupée par sa",
                "protection interne, connecteur ou nappe débranchés.")
            $ds = Get-DisconnectSentence; if ($ds) { $lostTip += @("", $ds) }
            Set-ChargeDisplay "BATTERIE NON DÉTECTÉE" $cRed ($lostTip -join "`n")
            return
        }
        Set-ChargeDisplay "AUCUNE BATTERIE DÉTECTÉE" $cTextMid
        return
    }
    $nb     = [math]::Max($st.Count, $wmi.Count)
    $suffix = if ($nb -gt 1) { "  ·  $nb batt." } else { "" }

    if ($remSum -gt 0 -and $fullSum -gt 0) {
        $charge = [int][math]::Min(100.0, [math]::Round($remSum / $fullSum * 100))
    } elseif ($wmi.Count -gt 0) {
        $charge = [int][math]::Round((@($wmi | ForEach-Object { [int]$_.EstimatedChargeRemaining }) |
                                      Measure-Object -Average).Average)
    } else {
        Set-ChargeDisplay "NIVEAU DE CHARGE INDISPONIBLE" $cTextMid
        return
    }

    # Secteur et charge réelle : deux informations distinctes
    $chgRate = $null; $disRate = $null; $isDischarging = $false
    if ($st.Count -gt 0) {
        $onAC       = @($st | Where-Object { $_.PowerOnline }).Count -gt 0
        $isCharging = @($st | Where-Object { $_.Charging -or (Get-ValidRate $_.ChargeRate) -gt 0 }).Count -gt 0
        # Puissances (somme des batteries) : $null si AUCUNE batterie ne la donne
        $cr = @($st | ForEach-Object { Get-ValidRate $_.ChargeRate }    | Where-Object { $null -ne $_ })
        $dr = @($st | ForEach-Object { Get-ValidRate $_.DischargeRate } | Where-Object { $null -ne $_ })
        if ($cr.Count -gt 0) { $chgRate = ($cr | Measure-Object -Sum).Sum }
        if ($dr.Count -gt 0) { $disRate = ($dr | Measure-Object -Sum).Sum }
        $isDischarging = (@($st | Where-Object { $_.Discharging }).Count -gt 0) -or ($disRate -ge 1000)
        # Fin de charge : beaucoup de firmwares laissent « Charging » vrai avec 0 W une fois pleins (mesuré sur le HP à
        # 99 % : Charging = vrai, ChargeRate = 0) → l'app restait sur « 99 % EN CHARGE » sans jamais biper.
        if ($isCharging -and $charge -ge $FULL_THRESHOLD -and $chgRate -eq 0) { $isCharging = $false }
    } else {
        # Repli Win32_Battery : 2 = secteur (charge NON garantie), 3 = pleine, 6-9 = en charge, 1 = décharge
        $codes      = @($wmi | ForEach-Object { [int]$_.BatteryStatus })
        $isCharging = @($codes | Where-Object { $_ -ge 6 -and $_ -le 9 }).Count -gt 0
        $onAC       = $isCharging -or @($codes | Where-Object { $_ -eq 2 -or $_ -eq 3 }).Count -gt 0
    }

    # Lissage sur les 3 dernières mesures ; remis à zéro quand on branche / débranche (sinon mélange charge et décharge)
    if ($script:lastOnAC -ne $onAC) { $script:rateHist.Clear(); $script:stepLog.Clear(); $script:acDischargeHits = 0; $script:lastOnAC = $onAC; $script:remRef = $null }

    # ── Charge bloquée (2.7.002) ──
    # Historique : charge figée depuis des heures au même niveau → annoncée dès l'ouverture, tant que rien ne bouge.
    # Direct : sur secteur, Windows dit « en charge » sans puissance donnée, et la capacité restante ne varie pas d'un mWh
    # pendant 10 min. La zone 60 / 80 % (préservation constructeur) n'est jamais signalée.
    $nowT = Get-Now
    if ($null -eq $script:firstRem) { $script:firstRem = $remSum }
    if ($remSum -ne $script:firstRem -or -not $onAC) { $script:histStallOff = $true }
    if ($null -eq $script:remRef -or $remSum -ne $script:remRef) { $script:remRef = $remSum; $script:remRefTime = $nowT }
    $frozenMin = ($nowT - $script:remRefTime).TotalMinutes
    $histStall = (-not $script:histStallOff) -and ($null -ne $script:ua.StallPct) -and ([math]::Abs($charge - $script:ua.StallPct) -le 1)
    $liveStall = ($remSum -gt 0) -and $isCharging -and -not ($chgRate -gt 0) -and ($frozenMin -ge $STALL_LIVE_MIN)
    $stalled = $onAC -and -not $isDischarging -and ($charge -lt $FULL_THRESHOLD) -and -not (Test-LimitZone $charge) -and ($histStall -or $liveStall)
    $signed = if ($isCharging -and $chgRate -gt 0) { [double]$chgRate } elseif (-not $isCharging -and $disRate -gt 0) { -[double]$disRate } else { $null }
    if ($null -ne $signed) { $script:rateHist.Add($signed); while ($script:rateHist.Count -gt 3) { $script:rateHist.RemoveAt(0) } }
    else { $script:rateHist.Clear() }
    $avg = if ($script:rateHist.Count -gt 0) { ($script:rateHist | Measure-Object -Average).Average } else { $null }
    $src = if ($null -ne $avg) { 'firmware' } else { $null }

    # Repli 1 — puissance MESURÉE par l'app : variation de la capacité restante dans le temps. Sur le HP, le firmware ne
    # donne aucune puissance (ChargeRate = 0, DischargeRate = « inconnu », sur secteur comme sur batterie : mesuré le 25/11)
    # et la jauge avance par paliers d'≈ 1 % (514 mWh) : on attend 2 paliers (≥ 2 min) pour ne pas mesurer du bruit.
    if ($remSum -gt 0 -and ($script:stepLog.Count -eq 0 -or $script:stepLog[-1].R -ne $remSum)) {
        $script:stepLog.Add([pscustomobject]@{ T = [datetime]::Now; R = $remSum })
        while ($script:stepLog.Count -gt 12) { $script:stepLog.RemoveAt(0) }
    }
    if ($null -eq $avg -and $script:stepLog.Count -ge 3) {
        # 1re entrée = 1re lecture (pas un changement) : on mesure du 1er au dernier CHANGEMENT
        $a = $script:stepLog[1]; $z = $script:stepLog[-1]
        $hrs = ($z.T - $a.T).TotalHours
        if ($hrs -ge (2 / 60)) {
            $p = ($z.R - $a.R) / $hrs   # mW, + charge / − décharge
            if (($isCharging -and $p -gt 0) -or (-not $isCharging -and $p -lt 0)) { $avg = $p; $src = 'mesure' }
        }
    }
    # Repli 2 — sur batterie, avant toute mesure : consommation HABITUELLE tirée du rapport (sessions sur batterie récentes)
    if ($null -eq $avg -and -not $onAC -and -not $isCharging -and $script:typicalMw -gt 0) { $avg = -$script:typicalMw; $src = 'habituel' }

    $pTxt = ""
    $approx = if ($src -eq 'firmware') { "" } else { "≈ " }
    if ($null -ne $avg -and $avg -gt 0 -and $isCharging) {
        $w = ($avg / 1000).ToString('0.0', [Globalization.CultureInfo]::InvariantCulture)
        $left = Format-Duration (($fullSum - $remSum) / $avg)
        $pTxt = "$([char]0x25B2) $approx$w W" + $(if ($fullSum -gt 0 -and $left) { "  ·  pleine dans ≈ $left" } else { "" })
    } elseif ($null -ne $avg -and $avg -lt 0) {
        $w = ((-$avg) / 1000).ToString('0.0', [Globalization.CultureInfo]::InvariantCulture)
        $left = Format-Duration ($remSum / (-$avg))
        $tag  = if ($src -eq 'habituel') { " habituels" } else { "" }
        $pTxt = "$([char]0x25BC) $approx$w W$tag" + $(if ($remSum -gt 0 -and $left -and -not $onAC) { "  ·  autonomie ≈ $left" } else { "" })
    }
    $tipP = if ($pTxt) {
        switch ($src) {
            'firmware' { "PUISSANCE`n`nDonnée par la batterie (firmware), moyenne des 3 dernières lectures (15 s)." }
            'mesure'   { "PUISSANCE MESURÉE`n`nLe firmware ne donne pas la puissance : elle est calculée à partir`nde la baisse (ou de la hausse) de la charge restante,`nentre deux paliers de la jauge. Valeur approchée." }
            'habituel' { "CONSOMMATION HABITUELLE`n`nLe firmware ne donne pas la puissance. En attendant une mesure`n(2 à 5 min sur batterie), l'autonomie est calculée avec la`nconsommation moyenne de ce PC sur batterie, tirée du rapport`nWindows ($script:typicalInfo).`n`nElle dépend de l'usage : valeur indicative." }
            default    { "" }
        }
    } else { "" }
    # Déconnexions répétées (2.7.002) : sur la ligne de puissance quand elle est libre, sinon dans sa bulle
    $ds = Get-DisconnectSentence
    if ($ds) {
        $dTip = "DÉCONNEXIONS DE LA BATTERIE`n`n$ds`n`nCauses possibles : connecteur ou nappe de la batterie,`nprotection interne qui coupe une batterie en fin de vie."
        if (-not $pTxt) { $pTxt = "$([char]0x26A0) Batterie déconnectée $($script:ua.Disc) fois en $DISC_DAYS jours"; $tipP = $dTip }
        else { $tipP = $(if ($tipP) { "$tipP`n`n" } else { "" }) + $dTip }
    }
    if ($pTxt -ne $lblPower.Text -or $tipP -ne $script:powerTip) {
        $lblPower.Text = $pTxt
        $tipInfo.SetToolTip($lblPower, $tipP); $script:powerTip = $tipP
        $lblPower.Cursor = if ($tipP) { [System.Windows.Forms.Cursors]::Help } else { [System.Windows.Forms.Cursors]::Default }
    }

    # Secteur + décharge 3 lectures de suite (≈ 15 s) : chargeur sous-dimensionné / défaillant, câble USB-C trop faible.
    # 3 lectures : une batterie pleine peut se décharger brièvement sur secteur avant de reprendre la charge.
    if ($onAC -and $isDischarging -and -not $isCharging) { $script:acDischargeHits++ } else { $script:acDischargeHits = 0 }

    if ($stalled -and $script:acDischargeHits -lt 3) {
        $stTip = @("CHARGE BLOQUÉE", "")
        if ($histStall -and $script:ua.StallSince) {
            $stTip += "La charge reste à $($script:ua.StallPct) % sur secteur depuis le " + $script:ua.StallSince.ToString('dd/MM/yyyy')
            $stTip += "à " + $script:ua.StallSince.ToString('HH:mm') + " (historique de Windows), sans varier d'un mWh."
        } else {
            $stTip += "La charge n'a pas bougé depuis $([int][math]::Floor($frozenMin)) min sur secteur,"
            $stTip += "alors que Windows indique « en charge »."
        }
        $stTip += @("",
            "Causes possibles : batterie hors service (cellules ou",
            "protection interne), circuit de charge défaillant.", "",
            "À vérifier : santé de la batterie, chargeur d'origine,",
            "et si la batterie a gonflé (coque ou pavé tactile bombés).",
            "Si une limite de charge est réglée sur cette valeur,",
            "ce n'est pas une panne.")
        $ds = Get-DisconnectSentence; if ($ds) { $stTip += @("", $ds) }
        Set-ChargeDisplay "$charge %   BRANCHÉ · CHARGE BLOQUÉE$suffix" $cRed ($stTip -join "`n")
        $script:hasBeeped = $false
    } elseif ($isCharging) {
        Set-ChargeDisplay "$charge %   EN CHARGE$suffix" $cAccent
        $script:hasBeeped = $false
    } elseif ($script:acDischargeHits -ge 3) {
        Set-ChargeDisplay "$charge %   SE DÉCHARGE SUR SECTEUR$suffix" $cRed (@(
            "SE DÉCHARGE SUR SECTEUR", "",
            "Le chargeur est branché mais la batterie se vide :",
            "il ne fournit pas assez de puissance pour le PC.", "",
            "À vérifier :",
            "  - chargeur d'origine (puissance en W suffisante)",
            "  - câble USB-C compatible charge rapide (PD)",
            "  - connecteur de charge du PC") -join "`n")
        $script:hasBeeped = $false
    } elseif ($onAC -and $charge -ge $FULL_THRESHOLD) {
        Set-ChargeDisplay "$charge %   CHARGÉE · SECTEUR$suffix" $cGreen
        if (-not $script:hasBeeped) {
            # hasBeeped passe à vrai même en muet : réactiver le son ne déclenche pas un bip tardif
            if ($script:soundOn) { [System.Media.SystemSounds]::Exclamation.Play() }
            $script:hasBeeped = $true
        }
    } elseif ($onAC -and (($charge -ge 55 -and $charge -le 61) -or ($charge -ge 77 -and $charge -le 81))) {
        # Branché, ne charge pas, et charge dans la zone d'un mode « conservation » constructeur (≈ 60 % ou 80 %) :
        # cas le plus fréquent et sans gravité → ambre, au lieu du rouge alarmiste d'avant (brief 21/11, point 12).
        Set-ChargeDisplay "$charge %   BRANCHÉ · LIMITE DE CHARGE ?$suffix" $cAmber (@(
            "LIMITE DE CHARGE PROBABLE", "",
            "Branché, la batterie ne charge pas et reste vers",
            "60 % ou 80 % : c'est en général un mode de",
            "préservation du constructeur (ex. HP Battery Care,",
            "Lenovo Conservation, Asus Battery Health Charging).", "",
            "Sans gravité. Si aucun mode n'est activé : vérifier",
            "le chargeur et la batterie.") -join "`n")
        $script:hasBeeped = $false
    } elseif ($onAC) {
        # Branché mais ne charge pas, hors zone 60 / 80 % : chargeur insuffisant, ou batterie / circuit de charge défaillant.
        Set-ChargeDisplay "$charge %   BRANCHÉ · NE CHARGE PAS$suffix" $cRed (@(
            "BRANCHÉ · NE CHARGE PAS", "",
            "Le chargeur est branché, la batterie ne se vide pas",
            "mais ne charge pas non plus.", "",
            "Causes possibles : chargeur trop faible, limite de",
            "charge du constructeur réglée sur une autre valeur,",
            "batterie ou circuit de charge défaillant.") -join "`n")
        $script:hasBeeped = $false
    } else {
        Set-ChargeDisplay "$charge %   SUR BATTERIE$suffix" $cAmber
        $script:hasBeeped = $false
    }
}

$timer = New-Object System.Windows.Forms.Timer
$timer.Interval = 5000
$timer.Add_Tick({ Update-Charge })
Update-Charge   # 1er affichage immédiat (sinon « ··· » pendant les 5 s du 1er intervalle)
$timer.Start()

# ============================================================
# TIMELINE GDI+
# ============================================================
$tlTitle = New-Object System.Windows.Forms.Label
$tlTitle.Text      = "$([char]0x25BA) USAGE TIMELINE  ·  3 DERNIERS JOURS"
$tlTitle.Font      = New-Object System.Drawing.Font("Consolas", 9, [System.Drawing.FontStyle]::Bold)
$tlTitle.ForeColor = $cAccent2
$tlTitle.Location  = New-Object System.Drawing.Point(14, $Y_TL_TITLE)
$tlTitle.AutoSize  = $true
$tlTitle.Cursor    = [System.Windows.Forms.Cursors]::Hand
$tlTitle.Add_Click({ $script:tlExpanded = -not $script:tlExpanded; if ($script:tlExpanded) { $script:wearExpanded = $false }; Update-Layout })   # accordéon avec la courbe d'usure
$tlTitle.Add_MouseEnter({ $this.ForeColor = $cAccent })
$tlTitle.Add_MouseLeave({ $this.ForeColor = $cAccent2 })
$body.Controls.Add($tlTitle)

$tlPanel = New-Object System.Windows.Forms.Panel
$tlPanel.Location  = New-Object System.Drawing.Point(10, $Y_TL_PANEL)
$tlPanel.Size      = New-Object System.Drawing.Size(580, $panelH)
$tlPanel.BackColor = $cBG

$script:tlHitZones = [System.Collections.Generic.List[PSObject]]::new()

$tlPanel.Add_Paint({
    param($sender, $e)
    $g = $e.Graphics
    $g.SmoothingMode     = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.TextRenderingHint = [System.Drawing.Text.TextRenderingHint]::ClearTypeGridFit

    $fDate   = $gdi.F11B
    $fSmall  = $gdi.F10
    $fLegend = $gdi.F11B

    $brDate  = $gdi.BrViolet
    $brDim   = $gdi.BrDim
    $brPanel = $gdi.BrPanelB
    $brInact = $gdi.BrInact

    $penBorder = $gdi.PenBorder
    $penMark   = $gdi.PenMark
    $penNoon   = $gdi.PenNoon

    $script:tlHitZones.Clear()

    [int]$rowIdx = 0
    foreach ($date in $tlDates) {
        $evs = ($tlByDate[$date] | Sort-Object DateTime)
        [int]$y = $rowIdx * $ROW_H + 4

        $g.FillRectangle($brPanel, ($BAR_L - 6), ($y - 2), ($BAR_W + 12), ($ROW_H - 6))
        $g.DrawRectangle($penBorder, ($BAR_L - 6), ($y - 2), ($BAR_W + 11), ($ROW_H - 7))

        $parts = $date -split '-'
        $g.DrawString("$($parts[2])/$($parts[1])", $fDate,  $brDate, [float]4,  [float]($y + 4))
        $g.DrawString($parts[0],                   $fSmall, $brDim,  [float]6,  [float]($y + 22))

        $dateBase = [datetime]::ParseExact($date, "yyyy-MM-dd", $null)
        [double]$span = 86400.0

        $g.FillRectangle($brInact, $BAR_L, $y, $BAR_W, $BAR_H)

        foreach ($h in @(6, 12, 18)) {
            [int]$xM = $BAR_L + [int](($h * 3600.0 / $span) * $BAR_W)
            $pen = if ($h -eq 12) { $penNoon } else { $penMark }
            $g.DrawLine($pen, $xM, ($y - 1), $xM, ($y + $BAR_H))
        }

        for ([int]$i = 0; $i -lt $evs.Count; $i++) {
            $ev     = $evs[$i]
            $tStart = $ev.DateTime
            $tEnd   = if ($i + 1 -lt $evs.Count) { $evs[$i+1].DateTime } else { $tStart.AddMinutes(15) }
            if ($tEnd -gt $dateBase.AddDays(1)) { $tEnd = $dateBase.AddDays(1) }

            [double]$xFrac = ($tStart - $dateBase).TotalSeconds / $span
            [double]$wFrac = ($tEnd   - $tStart).TotalSeconds   / $span
            [int]$xPx = $BAR_L + [int]($xFrac * $BAR_W)
            [int]$wPx = [int]($wFrac * $BAR_W)
            if ($wPx -lt 3) { $wPx = 3 }

            $clr = $clrUnknown
            if     ($ev.State -eq "Suspended")  { $clr = $clrSuspend }
            elseif ($ev.Source -eq "Battery")   { $clr = $clrBatt }
            elseif ($ev.Source -eq "AC")        { $clr = $clrAC }

            $gdi.BrFill.Color = $clr
            $g.FillRectangle($gdi.BrFill, $xPx, $y, $wPx, $BAR_H)

            [int]$durMin = [math]::Max(1, [int](($tEnd - $tStart).TotalMinutes))
            $durStr = if ($durMin -ge 60) { "$([int]($durMin/60))h $($durMin % 60)min" } else { "${durMin}min" }
            $script:tlHitZones.Add([PSCustomObject]@{
                X=$xPx; Y=$y; W=$wPx; H=$BAR_H
                Tip="$($ev.Time)  —  $($ev.State)`nSource : $($ev.Source)   Durée : $durStr`nCapacité : $($ev.Capacity)"
            })
        }

        [int]$lY = $y + $BAR_H + 4
        $g.DrawString("0h",  $fSmall, $brDim, [float]$BAR_L,                                    [float]$lY)
        $g.DrawString("6h",  $fSmall, $brDim, [float]($BAR_L + [int]($BAR_W * 0.25) - 5),      [float]$lY)
        $g.DrawString("12h", $fSmall, $brDim, [float]($BAR_L + [int]($BAR_W * 0.50) - 7),      [float]$lY)
        $g.DrawString("18h", $fSmall, $brDim, [float]($BAR_L + [int]($BAR_W * 0.75) - 7),      [float]$lY)
        $g.DrawString("24h", $fSmall, $brDim, [float]($BAR_R - 14),                             [float]$lY)

        $rowIdx++
    }

    [int]$legY = $rowIdx * $ROW_H + 8
    $items = @(
        [PSCustomObject]@{ C=$clrAC;      L="AC / Secteur" },
        [PSCustomObject]@{ C=$clrBatt;    L="Batterie" },
        [PSCustomObject]@{ C=$clrSuspend; L="Veille" }
    )
    [int]$lx = $BAR_L
    foreach ($it in $items) {
        $gdi.BrFill.Color = $it.C
        $g.FillRectangle($gdi.BrFill, $lx, ($legY + 2), 13, 13)
        $g.DrawString($it.L, $fLegend, $brDim, [float]($lx + 18), [float]($legY - 1))
        $lx += 150
    }
})

$tlTooltip = New-Object System.Windows.Forms.ToolTip
$tlTooltip.InitialDelay = 60; $tlTooltip.ReshowDelay = 60; $tlTooltip.AutoPopDelay = 6000

$tlPanel.Add_MouseMove({
    param($s, $e)
    $found = $false
    foreach ($z in $script:tlHitZones) {
        if ($e.X -ge $z.X -and $e.X -le ($z.X + $z.W) -and $e.Y -ge $z.Y -and $e.Y -le ($z.Y + $z.H)) {
            $tlTooltip.SetToolTip($tlPanel, $z.Tip); $found = $true; break
        }
    }
    if (-not $found) { $tlTooltip.SetToolTip($tlPanel, "") }
})
$body.Controls.Add($tlPanel)

# ============================================================
# COURBE D'USURE  (2.7.000 — brief du 21/11, point 5)
# ============================================================
# Capacité à pleine charge de chaque relevé de l'historique du rapport, en % de la RÉFÉRENCE de la santé ($refCap :
# capacité d'origine si fiable, sinon plus haut relevé connu). Repères 80 % / 60 % = seuils du verdict. Chute brutale =
# ≥ 10 points perdus en ≤ 31 jours entre deux relevés consécutifs. BatteryChanged = batterie remplacée → la courbe repart.
# Sur le HP (25/11) : 81 relevés, 58 965 → 47 434 (avril 2026) puis ≈ 51 500 mWh (jauge recalibrée).
$wearPts = [System.Collections.Generic.List[object]]::new()
for ([int]$wx = 0; $wx -lt $histEntries.Count; $wx++) {
    $h = $histEntries[$wx]
    # Noms propres à ce bloc : $d / $e / $f sont déjà typés [int64] plus haut (une contrainte de type reste sur la variable)
    [int64]$wCap = Get-XmlInt $h.FullChargeCapacity
    $wDate = try { [datetime]::Parse("$($h.LocalStartDate)", [Globalization.CultureInfo]::InvariantCulture) } catch { $null }
    if ($wCap -gt 0 -and $wDate) {
        $wearPts.Add([pscustomobject]@{ D = $wDate; C = $wCap; Pct = 0.0; Changed = ("$($h.BatteryChanged)".Trim() -notin @('', '0')); Drop = $false; Partial = [bool]$histPartial[$wx] })
    }
}
# Relevés partiels : visibles sur la courbe (cercle creux), jamais comparés ni pris pour référence
$wearValid = @($wearPts | Where-Object { -not $_.Partial })
$wearRef = if ($refCap -gt 0) { [double]$refCap } elseif ($wearValid.Count -gt 0) { [double](($wearValid | Measure-Object C -Maximum).Maximum) } else { 0 }
$wearDrops = [System.Collections.Generic.List[object]]::new()
if ($wearRef -gt 0) {
    foreach ($p in $wearPts) { $p.Pct = [math]::Round($p.C / $wearRef * 100, 1) }
    # Chute CONFIRMÉE : les 2 relevés suivants restent aussi ≥ 7 points sous le relevé d'avant la chute. Sans cette
    # condition, le bruit de jauge passait pour de l'usure (HP : 100 → 89 % le 05/03/2024, puis 93 et 98 % juste après).
    for ([int]$i = 1; $i -lt $wearValid.Count; $i++) {
        $a = $wearValid[$i - 1]; $b = $wearValid[$i]
        if (-not $b.Changed -and ($a.Pct - $b.Pct) -ge 10 -and ($b.D - $a.D).TotalDays -le 31) {
            $next = @($wearValid | Select-Object -Skip ($i + 1) -First 2)
            $kept = ($next.Count -eq 0) -or (@($next | Where-Object { ($a.Pct - $_.Pct) -lt 7 -or $_.Changed }).Count -eq 0)
            if ($kept) { $b.Drop = $true; $wearDrops.Add([pscustomobject]@{ From = $a; To = $b }) }
        }
    }
}
$wearOK = ($wearValid.Count -ge 2 -and $wearRef -gt 0)
[int]$WEAR_H = 214

$wearTitle = New-Object System.Windows.Forms.Label
$wearTitle.Font      = New-Object System.Drawing.Font("Consolas", 9, [System.Drawing.FontStyle]::Bold)
$wearTitle.ForeColor = $cAccent2
$wearTitle.AutoSize  = $true
$wearTitle.Cursor    = [System.Windows.Forms.Cursors]::Hand
$wearTitle.Visible   = $wearOK
# Accordéon avec la frise : les deux dépliées feraient > 1 100 px de haut (hors écran avec une mise à l'échelle de 150 %)
$wearTitle.Add_Click({ $script:wearExpanded = -not $script:wearExpanded; if ($script:wearExpanded) { $script:tlExpanded = $false }; Update-Layout })
$wearTitle.Add_MouseEnter({ $this.ForeColor = $cAccent })
$wearTitle.Add_MouseLeave({ $this.ForeColor = $cAccent2 })
$body.Controls.Add($wearTitle)

$wearPanel = New-Object System.Windows.Forms.Panel
$wearPanel.Size      = New-Object System.Drawing.Size(580, $WEAR_H)
$wearPanel.BackColor = $cPanelB
$script:wearHits = [System.Collections.Generic.List[object]]::new()
$wearPanel.Add_Paint({
    param($s, $e)
    $g = $e.Graphics
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    $g.DrawRectangle($gdi.PenBorder, 0, 0, ($s.Width - 1), ($s.Height - 1))
    [int]$L = 52; [int]$R = 562; [int]$T = 14; [int]$B = 156
    # Échelle verticale : de 100 % (ou plus haut) jusqu'au plus bas relevé, arrondie à 10, jamais au-dessus de 60 %
    $minP = ($wearValid | Measure-Object Pct -Minimum).Minimum; $maxP = ($wearValid | Measure-Object Pct -Maximum).Maximum
    [double]$yLo = [math]::Min(60, [math]::Floor(($minP - 5) / 10) * 10); [double]$yHi = [math]::Max(100, [math]::Ceiling($maxP / 10) * 10)
    # Étiquettes de remplacement en haut du tracé : garder une bande libre au-dessus de la courbe pour ne pas l'écrire dessus
    if (@($wearPts | Where-Object Changed).Count -gt 0) { $yHi = [math]::Max($yHi, [math]::Ceiling(($maxP + 6) / 10) * 10) }
    $t0 = $wearPts[0].D; $t1 = $wearPts[-1].D; [double]$span = [math]::Max(1, ($t1 - $t0).TotalSeconds)
    $toX = { param($d) $L + ($R - $L) * (($d - $t0).TotalSeconds / $span) }
    $toY = { param($pct) $B - ($B - $T) * (($pct - $yLo) / ($yHi - $yLo)) }
    # Grille tous les 10 %, libellés à gauche
    for ($v = $yLo; $v -le $yHi; $v += 10) {
        [float]$y = & $toY $v
        $g.DrawLine($gdi.PenMark, $L, $y, $R, $y)
        [System.Windows.Forms.TextRenderer]::DrawText($g, "$v %", $gdi.F9, (New-Object System.Drawing.Rectangle(0, ([int]$y - 8), ($L - 6), 16)), $cTextMid,
            ([System.Windows.Forms.TextFormatFlags]::Right -bor [System.Windows.Forms.TextFormatFlags]::VerticalCenter))
    }
    # Repères du verdict : 80 % ambre, 60 % rouge (pointillés)
    foreach ($th in @(@{ V = 80; C = $cAmber }, @{ V = 60; C = $cRed })) {
        if ($th.V -ge $yLo -and $th.V -le $yHi) {
            $pen = New-Object System.Drawing.Pen($th.C, 1); $pen.DashStyle = [System.Drawing.Drawing2D.DashStyle]::Dash
            [float]$y = & $toY $th.V; $g.DrawLine($pen, $L, $y, $R, $y); $pen.Dispose()
        }
    }
    # Dates : début, MILIEU DE LA PÉRIODE (pas le relevé du milieu : les relevés sont plus serrés en fin d'historique), fin
    $ticks = @(@{ D = $t0; P = 'L' }, @{ D = $t0.AddSeconds($span / 2); P = 'C' }, @{ D = $t1; P = 'R' })
    foreach ($tk in $ticks) {
        [int]$x = & $toX $tk.D
        $flags = switch ($tk.P) { 'L' { [System.Windows.Forms.TextFormatFlags]::Left } 'R' { [System.Windows.Forms.TextFormatFlags]::Right } default { [System.Windows.Forms.TextFormatFlags]::HorizontalCenter } }
        $rx    = switch ($tk.P) { 'L' { $x } 'R' { $x - 90 } default { $x - 45 } }
        $g.DrawLine($gdi.PenMark, $x, $B, $x, ($B + 3))
        [System.Windows.Forms.TextRenderer]::DrawText($g, $tk.D.ToString('dd/MM/yyyy'), $gdi.F9, (New-Object System.Drawing.Rectangle($rx, ($B + 4), 90, 16)), $cTextMid, $flags)
    }
    # Courbe (interrompue au remplacement de batterie) + points ; chutes brutales en rouge
    $script:wearHits.Clear()
    # Remplacements : un trait par relevé signalé, mais une seule étiquette par groupe de traits trop proches
    # (3.0.003 .NET / 2.7.001 : 4 changements en un mois écrivaient « batterie remplacée » ×4 superposés).
    $chX = @($wearPts | Where-Object Changed | ForEach-Object { [float](& $toX $_.D) })
    foreach ($cx in $chX) { $g.DrawLine($gdi.PenViolet, $cx, $T, $cx, $B) }
    $singleLabel = "batterie changée ou reconnectée"
    [int]$groupW = [math]::Max([System.Windows.Forms.TextRenderer]::MeasureText("99 changements de batterie", $gdi.F9).Width, [System.Windows.Forms.TextRenderer]::MeasureText($singleLabel, $gdi.F9).Width) + 6
    for ([int]$ci = 0; $ci -lt $chX.Count; ) {
        [int]$cj = $ci + 1
        while ($cj -lt $chX.Count -and ($chX[$cj] - $chX[$ci]) -lt $groupW) { $cj++ }
        [int]$cn = $cj - $ci
        $lbl = if ($cn -eq 1) { $singleLabel } else { "$cn changements de batterie" }
        [int]$lw = [System.Windows.Forms.TextRenderer]::MeasureText($lbl, $gdi.F9).Width
        [int]$lx = [math]::Max($L, [math]::Min(([int]$chX[$ci] + 3), ($R - $lw)))
        [System.Windows.Forms.TextRenderer]::DrawText($g, $lbl, $gdi.F9, (New-Object System.Drawing.Point($lx, $T)), $cAccent2)
        $ci = $cj
    }
    $prev = $null
    for ([int]$pi = 0; $pi -lt $wearPts.Count; $pi++) {
        $p = $wearPts[$pi]
        [float]$x = & $toX $p.D; [float]$y = & $toY ([math]::Max($yLo, $p.Pct))
        if ($p.Partial) {
            # Relevé partiel : cercle creux, jamais relié à la courbe (qui saute par-dessus)
            $g.DrawEllipse($gdi.PenMark, ($x - 3.5), ($y - 3.5), 7, 7)
            $script:wearHits.Add([pscustomobject]@{ X = $x; P = $p })
            continue
        }
        if ($p.Changed) { $prev = $null }
        if ($prev) {
            $penL = if ($p.Drop) { New-Object System.Drawing.Pen($cRed, 2) } else { $gdi.PenCyan }
            $g.DrawLine($penL, $prev.X, $prev.Y, $x, $y); if ($p.Drop) { $penL.Dispose() }
        }
        $gdi.BrFill.Color = if ($p.Drop) { $cRed } else { $cAccent }
        # Relevé isolé entre deux remplacements : aucun trait ne le relie, un point de 3 px passait inaperçu
        $isolated = (-not $prev) -and ($pi -eq $wearPts.Count - 1 -or $wearPts[$pi + 1].Changed)
        if ($isolated) { $g.FillRectangle($gdi.BrFill, ($x - 3), ($y - 3), 7, 7) }
        else { $g.FillRectangle($gdi.BrFill, ($x - 1.5), ($y - 1.5), 3, 3) }
        $script:wearHits.Add([pscustomobject]@{ X = $x; P = $p })
        $prev = [pscustomobject]@{ X = $x; Y = $y }
    }
    # Résumé sous le graphique
    $first = $wearValid[0]; $last = $wearValid[-1]
    $refTxt = if ($healthEstimated) { "réf. {0:N0} mWh (plus haut relevé)" -f $wearRef } else { "réf. {0:N0} mWh (capacité d'origine)" -f $wearRef }
    $nPart = $wearPts.Count - $wearValid.Count
    $partTxt = if ($nPart -gt 0) { " (dont $nPart partiel" + $(if ($nPart -gt 1) { 's' } else { '' }) + ")" } else { '' }
    $sum = "{0} · {1:N0} relevés{4} · {2} % → {3} %" -f $refTxt, $wearPts.Count, $first.Pct.ToString('0.0', [Globalization.CultureInfo]::InvariantCulture), $last.Pct.ToString('0.0', [Globalization.CultureInfo]::InvariantCulture), $partTxt
    [System.Windows.Forms.TextRenderer]::DrawText($g, $sum, $gdi.F9, (New-Object System.Drawing.Point(12, ($B + 24))), $cText)
    $dropTxt = if ($wearDrops.Count -gt 0) {
        $dd = $wearDrops[-1]
        $what = if ($wearDrops.Count -eq 1) { "Chute brutale" } else { "$($wearDrops.Count) chutes brutales, dernière" }
        "$([char]0x25BC) {0} : {1} → {2} (-{3} pts)" -f $what, $dd.From.D.ToString('dd/MM/yyyy'), $dd.To.D.ToString('dd/MM/yyyy'),
            ($dd.From.Pct - $dd.To.Pct).ToString('0', [Globalization.CultureInfo]::InvariantCulture)
    } else { "Aucune chute brutale (≥ 10 points perdus en moins d'un mois)" }
    [System.Windows.Forms.TextRenderer]::DrawText($g, $dropTxt, $gdi.F9, (New-Object System.Drawing.Point(12, ($B + 40))), $(if ($wearDrops.Count -gt 0) { $cRed } else { $cTextMid }))
})
# Survol : relevé le plus proche en X → bulle Cyber-HUD
$wearPanel.Add_MouseMove({
    param($s, $e)
    $best = $null; [double]$bd = 1e9
    foreach ($hz in $script:wearHits) { $dx = [math]::Abs($hz.X - $e.X); if ($dx -lt $bd) { $bd = $dx; $best = $hz } }
    $tip = if ($best -and $bd -le 8 -and $e.Y -le 160) {
        $p = $best.P
        if ($p.Partial) { ("RELEVÉ PARTIEL DU $($p.D.ToString('dd/MM/yyyy'))`n`nCapacité à pleine charge : {0:N0} mWh`n`nLa batterie n'était présente qu'une partie de la journée : Windows a moyenné ses capacités. Ce relevé est écarté de la référence, de la santé, des cycles et des chutes." -f $p.C) } else {
        "RELEVÉ DU $($p.D.ToString('dd/MM/yyyy'))`n`n" + ("Capacité à pleine charge : {0:N0} mWh`nSoit {1} % de la référence" -f $p.C, $p.Pct.ToString('0.0', [Globalization.CultureInfo]::InvariantCulture)) +
            $(if ($p.Drop) { "`n`nChute brutale depuis le relevé précédent" } else { "" }) +
            $(if ($p.Changed) { "`n`nWindows signale un changement de batterie à ce relevé :`nremplacement, ou batterie déconnectée puis reconnectée`n(connecteur, protection de la batterie)." } else { "" })
        }
    } else { "" }
    if ($tip -ne $script:wearTip) { $tipInfo.SetToolTip($wearPanel, $tip); $script:wearTip = $tip }
})
$body.Controls.Add($wearPanel)

# ============================================================
# SÉPARATEUR
# ============================================================
$sepPanel = New-Object System.Windows.Forms.Panel
$sepPanel.Size      = New-Object System.Drawing.Size(580, 1)
$sepPanel.BackColor = $cBorder
$body.Controls.Add($sepPanel)

# ============================================================
# BOUTONS  (btn-hud : transparent, bordure colorée, hover = inversion)
# ============================================================
function New-HUDButton {
    param(
        [string]$text,
        [System.Drawing.Color]$border = $cAccent2,
        [System.Drawing.Color]$fore   = $cAccent
    )
    $b = New-Object System.Windows.Forms.Button
    $b.Text      = $text
    $b.Size      = New-Object System.Drawing.Size(285, 32)
    $b.BackColor = $cPanel
    $b.ForeColor = $fore
    $b.FlatStyle = "Flat"
    $b.FlatAppearance.BorderColor = $border
    $b.FlatAppearance.BorderSize  = 1
    $b.Font      = New-Object System.Drawing.Font("Consolas", 9, [System.Drawing.FontStyle]::Bold)
    $b.Cursor    = [System.Windows.Forms.Cursors]::Hand
    $b.Tag       = @{ Border = $border; Fore = $fore }
    # hover = inversion (fond plein couleur bordure, texte foncé)
    $b.Add_MouseEnter({ $this.BackColor = $this.Tag.Border; $this.ForeColor = $cBG })
    $b.Add_MouseLeave({ $this.BackColor = $cPanel;          $this.ForeColor = $this.Tag.Fore })
    return $b
}

$btn1 = New-HUDButton "RAPPORT DÉTAILLÉ"
$btn2 = New-HUDButton "PARAM. BATTERIE"
$btn3 = New-HUDButton "OPTION ALIM."
$btn4 = New-HUDButton "ACTIVER PERF. ÉLEVÉE" $cAmber $cAmber

$btn1.Add_Click({
    if (Test-Path $reportPath) { Start-Process $reportPath }
    else {
        [System.Windows.Forms.MessageBox]::Show("Le rapport n'a pas pu être généré par powercfg.", "Rapport indisponible",
            [System.Windows.Forms.MessageBoxButtons]::OK, [System.Windows.Forms.MessageBoxIcon]::Warning) | Out-Null
    }
})
$btn2.Add_Click({ Start-Process "ms-settings:batterysaver" })
$btn3.Add_Click({ Start-Process "powercfg.cpl" })
$btn4.Add_Click({
    $templGuid = "8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c"   # modèle Windows « Performances élevées »
    $destGuid  = "11111111-2222-3333-4444-555555555555"   # copie visible dédiée (activation idempotente)
    $r = [System.Windows.Forms.MessageBox]::Show(
        "Activer le mode d'alimentation « Performances élevées » ?`n`nSi le schéma est masqué sur cet appareil, il sera d'abord créé depuis le modèle Windows, puis activé.`n`nContinuer ?",
        "Mode Performances élevées",
        [System.Windows.Forms.MessageBoxButtons]::OKCancel,
        [System.Windows.Forms.MessageBoxIcon]::Question)
    if ($r -ne [System.Windows.Forms.DialogResult]::OK) { return }
    try {
        # 1) tenter d'activer notre copie (si déjà créée lors d'un précédent clic)
        $e = (& powercfg -setactive $destGuid 2>&1 | Out-String).Trim()
        if ($e) {
            # 2) copie absente → la créer depuis le modèle « Performances élevées », puis activer
            $dup = (& powercfg -duplicatescheme $templGuid $destGuid 2>&1 | Out-String).Trim()
            $e2  = (& powercfg -setactive $destGuid 2>&1 | Out-String).Trim()
            if ($e2) { throw "$dup`n$e2" }
        }
        $active = (& powercfg -getactivescheme 2>&1 | Out-String).Trim()
        [System.Windows.Forms.MessageBox]::Show("Mode « Performances élevées » activé.`n`n$active", "powercfg",
            [System.Windows.Forms.MessageBoxButtons]::OK,
            [System.Windows.Forms.MessageBoxIcon]::Information)
    } catch {
        [System.Windows.Forms.MessageBox]::Show("Échec de l'activation :`n$($_)", "Erreur powercfg",
            [System.Windows.Forms.MessageBoxButtons]::OK,
            [System.Windows.Forms.MessageBoxIcon]::Error)
    }
})

$body.Controls.Add($btn1)
$body.Controls.Add($btn2)
$body.Controls.Add($btn3)
$body.Controls.Add($btn4)

# ============================================================
# SIGNATURE
# ============================================================
$sig = New-Object System.Windows.Forms.Label
$sig.Text      = [char]0x00A9 + " ofbridge_lab"
$sig.Font      = New-Object System.Drawing.Font("Consolas", 7, [System.Drawing.FontStyle]::Italic)
$sig.ForeColor = $cTextMid
$sig.AutoSize  = $true
$body.Controls.Add($sig)

# ============================================================
# LAYOUT DYNAMIQUE  (timeline pliable + placement bas de fenêtre)
# ============================================================
$script:tlExpanded   = $false   # repliée par défaut ; clic sur le titre pour déplier
$script:wearExpanded = $false   # courbe d'usure repliée par défaut (2.7.000)
function Update-Layout {
    $tlPanel.Visible = $script:tlExpanded
    $chev = if ($script:tlExpanded) { [char]0x25BC } else { [char]0x25BA }
    $tlTitle.Text = "$chev USAGE TIMELINE  ·  3 DERNIERS JOURS"

    [int]$below = if ($script:tlExpanded) { $Y_TL_PANEL + $panelH } else { $Y_TL_TITLE + 22 }
    # Courbe d'usure sous la frise (titre seul si repliée ; absente sans historique exploitable)
    if ($wearOK) {
        $chevW = if ($script:wearExpanded) { [char]0x25BC } else { [char]0x25BA }
        $wearTitle.Text = "$chevW COURBE D'USURE  ·  {0} RELEVÉS DEPUIS LE {1}" -f $wearPts.Count, $wearValid[0].D.ToString('dd/MM/yyyy')
        $wearTitle.Location = New-Object System.Drawing.Point(14, ($below + 2))
        [int]$below = $below + 24
        $wearPanel.Visible = $script:wearExpanded
        if ($script:wearExpanded) {
            $wearPanel.Location = New-Object System.Drawing.Point(10, $below)
            [int]$below = $below + $WEAR_H
        }
    } else { $wearPanel.Visible = $false }
    [int]$sepY  = $below + 8
    [int]$r1    = $sepY + 10
    [int]$r2    = $r1 + 40
    [int]$sigY  = $r2 + 40

    $sepPanel.Location = New-Object System.Drawing.Point(10, $sepY)
    $btn1.Location = New-Object System.Drawing.Point(10,  $r1)
    $btn2.Location = New-Object System.Drawing.Point(305, $r1)
    $btn3.Location = New-Object System.Drawing.Point(10,  $r2)
    $btn4.Location = New-Object System.Drawing.Point(305, $r2)
    $sig.Location  = New-Object System.Drawing.Point(450, $sigY)
    $body.Size       = New-Object System.Drawing.Size(($W + 20), ($sigY + 22))
    $form.ClientSize = New-Object System.Drawing.Size(($W + 22), ($TITLE_H + $sigY + 22 + 2))   # + bordure 1 px de chaque côté
}
Update-Layout

# ============================================================
# CLOSE
# ============================================================
$form.Add_FormClosing({ $timer.Stop() })
# Premier plan au lancement. La fenêtre n'apparaît qu'après ≈ 4 s (rapports powercfg) et l'exe PS2EXE crée d'abord sa
# propre fenêtre cachée : Windows refusait alors le premier plan à la vraie fenêtre, qui s'ouvrait DERRIÈRE les autres
# (mesuré le 24/11 : ni active, 5 fenêtres devant) → l'utilisateur croyait que le programme ne s'était pas lancé.
# Passage bref en « toujours au-dessus » (non soumis au verrou de premier plan) puis activation, et retour à la normale.
$form.Add_Shown({
    $form.TopMost = $true
    $form.Activate()
    $form.BringToFront()
    $form.TopMost = $false
})
$form.ShowDialog() | Out-Null

# Libération explicite des ressources (fenêtre + objets GDI partagés)
$timer.Dispose()
$form.Dispose()
foreach ($o in @($gdi.Values) + $chargeFonts) { $o.Dispose() }
