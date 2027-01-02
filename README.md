<div align="center">
  <img src="docs/logo.png" width="128" height="128" alt="logo">

# BATTERY MONITOR

**La vraie santé de ta batterie**

C# · WPF · .NET Framework 4.8 · un seul exe, sans installation

</div>

<p align="center">
  <a href="../../releases"><img src="https://img.shields.io/badge/version-v3.0.005-41B375?style=flat-square&labelColor=0B0C14" alt="Version"></a>
  <img src="https://img.shields.io/badge/Windows-10%20%2F%2011-4D9BFF?style=flat-square&labelColor=0B0C14&logo=windows&logoColor=white" alt="Windows 10 / 11">
  <img src="https://img.shields.io/badge/.NET%20Framework-4.8-7B4FFF?style=flat-square&labelColor=0B0C14" alt=".NET Framework 4.8">
  <a href="LICENSE"><img src="https://img.shields.io/badge/licence-GPL%20v3-FF8C00?style=flat-square&labelColor=0B0C14" alt="Licence GPL v3"></a>
</p>

---

Battery Monitor affiche en un écran ce qui compte pour la batterie d'un PC portable : **santé**, **charge en direct**, **fiche technique**, **capacités**, **historique sur 3 jours** et **courbe d'usure**. Tout est lu localement, sans droits administrateur.

> 🎯 **Certains firmwares affichent 100 % de santé alors que la batterie a perdu plus de 13 % de sa capacité. Battery Monitor détecte ce cas et le signale.**

<div align="center">
  <img src="docs/01-fenetre.png" width="480" alt="Fenêtre principale, données simulées">
</div>

## 🎬 En vidéo

<div align="center">
  <a href="https://youtu.be/AwhxCuLjGvc"><img src="docs/video.jpg" width="640" alt="Voir la vidéo de présentation de Battery Monitor sur YouTube"></a>

**[▶ Voir la présentation sur YouTube](https://youtu.be/AwhxCuLjGvc)**
</div>

## 🆕 La version 3

La 3.0 est une réécriture en **C# / WPF** de la version PowerShell, avec le même moteur de diagnostic et une nouvelle interface : thèmes clair et sombre, adaptation aux petits écrans, graphiques dans une fenêtre centrale.

La version PowerShell (2.7.003) reste disponible dans [`powershell/`](powershell).

## ✨ Fonctionnalités

- **Santé et verdict** : **Bonne** (≥ 80 %), **Usée** (60-79 %), **À remplacer** (< 60 %), ou **À confirmer** quand la valeur est estimée et ne permet pas de conclure.
- **Charge en direct**, toutes les 5 s : niveau, état, puissance, autonomie restante ou temps jusqu'à la charge complète.
- **Fiche technique** : fabricant, modèle, chimie et tensions, pour commander la bonne batterie.
- **Capacités et cycles** : les cycles sont estimés quand le firmware ne les donne pas.
- **Multi-batterie** : capacités et santé calculées sur l'ensemble.
- **Bip de fin de charge**, coupé par défaut.
- **Accès rapides** : rapport détaillé de Windows, paramètres de batterie, options d'alimentation, mode « Performances élevées » après confirmation.

## 🧠 Une santé fiable, même quand le firmware se trompe

La santé se calcule ainsi : **capacité actuelle ÷ capacité d'origine**. Certains firmwares (constaté sur un HP Spectre x360) recopient la capacité actuelle dans la capacité d'origine : le calcul donne alors toujours 100 %.

Battery Monitor repère ce cas, car une vraie capacité d'origine ne change pas d'un relevé à l'autre. Il prend alors pour référence la **plus haute capacité relevée** et affiche la santé comme un **maximum** (« ≤ 84,6 % »).

<div align="center">
  <img src="docs/02-sante-estimee.png" width="480" alt="Santé estimée, thème clair">
</div>

Les **cycles estimés** sont calculés à partir de l'énergie consommée sur batterie, notée par Windows. C'est un minimum indicatif, compté depuis le début de l'historique.

## 🔌 États de charge

| État | Signification |
|---|---|
| **En charge** | La batterie charge |
| **Chargée · secteur** | Pleine, sur secteur |
| **Sur batterie** | Chargeur débranché |
| **Branché · limite de charge ?** | Bloquée vers 60 % ou 80 % : en général un mode de préservation du constructeur |
| **Branché · ne charge pas** | Ni charge ni décharge : chargeur trop faible ou défaut possible |
| **Branché · charge bloquée** | La charge reste figée : batterie ou circuit de charge à vérifier |
| **Se décharge sur secteur** | La batterie se vide malgré le chargeur : chargeur, câble ou connecteur à vérifier |
| **Batterie non détectée** | Présente dans les 7 derniers jours, mais Windows ne la voit plus |

Les **déconnexions répétées** (au moins 2 en 7 jours) sont aussi signalées.

<div align="center">
  <img src="docs/05-charge-bloquee.png" width="480" alt="État « charge bloquée », données simulées">
</div>

## 📊 Historique et courbe d'usure

- **Historique de charge** : secteur, batterie et veille sur les 3 derniers jours.
- **Courbe d'usure** : capacité relevée par Windows, avec les seuils à 80 % et 60 %. Une **chute brutale** (au moins 10 points en moins d'un mois, confirmée ensuite) est signalée, comme une **batterie changée ou reconnectée**.

Après une installation récente de Windows, l'historique peut être trop court : le bouton « Courbe d'usure » reste alors grisé.

<div align="center">
  <img src="docs/04-historique.png" width="400" alt="Historique de charge, données simulées">
  <img src="docs/03-courbe-usure.png" width="400" alt="Courbe d'usure, données simulées">
</div>

## 📦 Installation

1. Télécharge `BatteryMonitor_3.0.005.exe` depuis les [**Releases**](../../releases).
2. Lance-le et choisis où extraire le dossier `BatteryMonitor` : rien n'est installé.
3. Ouvre ce dossier et lance `BatteryMonitor.exe`.

**Prérequis** : Windows 10 ou 11, .NET Framework 4.8 (inclus dans Windows 11 et les versions récentes de Windows 10), et un PC avec batterie.

## 🔒 Données

- **Rien n'est envoyé sur Internet.**
- Windows génère un rapport de batterie dans le dossier temporaire.
- Le choix du thème s'enregistre dans `config\appearance.json`, à côté de l'exe.

## 🛠 Compiler

Avec le SDK .NET 8 :

```
dotnet build BatteryMonitor.NET.sln
dotnet test BatteryMonitor.NET.sln
```

| Dossier | Contenu |
|---|---|
| `src/OfbridgeLab.Battery.Engine` | Moteur de diagnostic, sans interface |
| `src/OfbridgeLab.BatteryMonitor.App` | Application WPF |
| `lib/OfbridgeLab.Olds.Wpf` | Bibliothèque graphique Ofbridge Lab |
| `tests` | Tests du moteur |
| `tools` | Publication, captures, comparaison avec le moteur PowerShell |
| `powershell` | Version PowerShell 2.7.003 |

## 📜 Versions

Voir le [CHANGELOG](CHANGELOG.md) et les [Releases](../../releases).

## 📄 Licence

- **Version 3** : [GPL v3](LICENSE) ou licence commerciale.
- **Version PowerShell** : [MIT](powershell/LICENSE).
- **Composants tiers** : Lexend (SIL OFL 1.1) et Phosphor (MIT), textes dans [`lib/licenses`](lib/licenses).

---

<div align="center">
  <sub><a href="../../releases">Téléchargements</a> · <a href="https://linktr.ee/ofbridgelab">Ofbridge Lab</a></sub>
</div>
