# Changelog — Battery Monitor .NET

## 3.0.005 — 06/12/2026 — décisions d'Ofbridge Lab : libellé, cycles, relevés partiels, exe unique

- **Libellé** : « batterie remplacée » → « **batterie changée ou reconnectée** » (étiquette de la courbe, détail des cycles).
- **Cycles** : `BatteryAnalyzer.IsChangeConfirmed`. Le drapeau `BatteryChanged` ne remet les cycles à zéro que s'il est confirmé : capacité à pleine charge en hausse d'au moins 10 % par rapport au relevé précédent, ou capacité d'origine en variation d'au moins 10 %. Sans relevé précédent exploitable, ou sur une baisse seule : non confirmé. La courbe d'usure interrompt toujours le trait à chaque drapeau.
- **Relevés partiels** : `BatteryAnalyzer.FindPartial` (capacité d'origine < 50 % de la médiane de l'historique, au moins 3 relevés). Ils sont écartés de la référence, de `DesignVaries`, des cycles et des chutes brutales. `WearPoint.Partial` : ils restent sur la courbe, en cercle creux non relié, hors échelle verticale, avec bulle explicative. `WearReferenceText` indique « (dont N partiel[s]) ».
- **Exe unique** : Costura.Fody 5.7.0 embarque le moteur et la bibliothèque OLDS dans `BatteryMonitor.exe` (415 Ko). Le paquet devient `BatteryMonitor.exe` + `licenses\` + `SHA256SUMS.txt` ; `Publier.ps1` refuse de publier si une .dll reste à côté de l'exe. Vérifié : l'exe copié seul dans un dossier vide s'ouvre et se capture, avec polices, icônes et thème.
- `EngineVersion` repasse en phase avec `VERSION` (elle était restée à 3.0.000).
- Mêmes règles dans le PowerShell 2.7.003.

Mesures : 41/41 tests (+4 : reconnexion, baisse seule, relevé partiel, moins de 3 relevés ; le test du remplacement exige maintenant un saut de capacité) ; parité 24/25 (écart : séparateur décimal de la tension nominale, `11.55 V` en PowerShell, `11,55 V` en C#).

## 3.0.004 — 06/12/2026 — charge bloquée, batterie non détectée, déconnexions

Cas réel (rapport d'Ofbridge Lab, Asus ZenBook UX325EA, batterie hors service) : charge figée à 45 % / 7 654 mWh sur secteur du 24/11 au 01/12/2026, 4 événements « Battery changed » en 7 jours, puis plus de batterie. Battery Monitor ne signalait rien. Décision d'Ofbridge Lab : les trois détections, dans les deux versions.
- **Moteur** — nouveau `UsageAlerts` (lu dans « Recent usage » du rapport XML ; `RawUsageEntry` lit aussi `LocalTimestamp`, `ChargeCapacity`, `FullChargeCapacity`) :
  - **charge figée** : en remontant depuis la fin, au moins deux relevés sur secteur à la même capacité, espacés de 3 h ou plus, sous 97 % et hors zones 55-61 / 77-81 %. Les relevés sans batterie ou incohérents (le ZenBook a renvoyé 255 %) ne coupent pas la série. « Report generated » compte : il porte la capacité au moment du rapport ;
  - **déconnexions** : événements « Battery changed » des 7 derniers jours ; alerte à partir de 2 ;
  - **dernière présence** : date et niveau du dernier relevé avec batterie.
- **Nouveaux états** (`ChargeKind`) :
  - `ChargeStalled` « BRANCHÉ · CHARGE BLOQUÉE » (erreur) : charge figée lue dans l'historique, annoncée dès l'ouverture tant que la capacité ne bouge pas ; ou, en direct, Windows dit « en charge » sans puissance donnée et la capacité restante ne varie pas d'un mWh pendant 10 min. Jamais dans la zone 60 / 80 % ;
  - `BatteryLost` « BATTERIE NON DÉTECTÉE » (erreur) : aucune batterie vue, alors qu'elle était présente dans les 7 derniers jours. Sinon, « AUCUNE BATTERIE DÉTECTÉE » (PC fixe) ne change pas.
- **Déconnexions** affichées sur la ligne de puissance quand elle est libre (« ⚠ Batterie déconnectée 4 fois en 7 jours »), sinon ajoutées à sa bulle et à celle des deux nouveaux états.
- **Interface** : puce d'erreur cliquable pour un état sans pourcentage qui a une explication (`ChargeAlertNoPercent`) ; icônes `BatteryWarning` (charge bloquée) et `Prohibit` (non détectée).
- Faux positif évité pendant les tests sur le HP : un long relevé sur secteur à 74 % puis 100 % au rapport donnait « figée à 74 % ». D'où la règle des deux relevés et la prise en compte de « Report generated ».
- Écart voulu avec la référence `Battery_Monitor_OLDS_0.1.9` (gelée) : ces règles n'y sont pas. Elles sont portées dans le PowerShell 2.7.002 (`projet\Battery_Monitor.ps1`).
- Mesures : 37/37 tests (7 nouveaux, dont le cas ZenBook et le cas HP) ; parité 25/25 ; HP réel : aucune alerte.
## 3.0.003 — 06/12/2026 — courbe d'usure : changements de batterie lisibles

Cas rencontré par Ofbridge Lab : 4 changements de batterie signalés par Windows en un mois (13 relevés depuis le 14/10/2026).
- **Étiquettes regroupées** : un trait par changement, mais une seule étiquette par groupe de traits trop proches (« 2 changements de batterie »). Les « batterie remplacée » se superposaient. Une étiquette près du bord droit est recalée à gauche.
- **Bande libre en haut du tracé** quand il y a des changements : l'échelle monte d'un cran (120 % au lieu de 110 % sur ce cas) pour que les étiquettes ne s'écrivent plus sur la courbe.
- **Relevé isolé** entre deux changements : dessiné en point plein de 7 px au lieu d'un carré de 3 px, qui passait inaperçu.
- **Bulle au survol** d'un relevé de changement : Windows lève ce drapeau pour un remplacement, mais aussi pour une batterie déconnectée puis reconnectée.
- Interface seule : moteur, seuils et textes du moteur inchangés (`EngineVersion` reste 3.0.000). Le libellé « batterie remplacée » et la remise à zéro des cycles restent à décider avec Ofbridge Lab (à reporter aussi dans le PowerShell 2.7.000, qui a le même défaut d'étiquettes).
- `tools\Rendre-Usure-Simulee.ps1` : rend la courbe sur ce cas simulé (`tests\captures\usure_changements_simules.png`).
- Mesures : 30/30 tests, 0 avertissement.
## 3.0.002 — 01/12/2026 — bibliothèque WPF commune OLDS

- Battery Monitor utilise la bibliothèque du design system `OfbridgeLab.Olds.Wpf` (`Ofbridge_Lab_Design_System_1.3\wpf`) au lieu de sa copie locale. C'est la même source que pour WinMedic .NET (décision d'Ofbridge Lab du 01/12/2026).
  - `ProjectReference` (chemin `OldsWpfProject` dans `Directory.Build.props`) ; `OldsResources.Install` dans `App.OnStartup` ;
  - `ThemeManager(AppDirectory, ThemeChoice.System)` : sans préférence enregistrée, Battery Monitor suit toujours le thème de Windows.
- Retirés de l'application, désormais fournis par la bibliothèque :
  - `BevelBorder`, `StatusChip`, `GaugeBar`, `ThemeManager`, `ScreenLayout`, les convertisseurs ;
  - `Themes\*.Generated.xaml`, `Themes\Controls.xaml`, `Themes\OLDS_VERSION.txt`, `Fonts\` ;
  - le dossier `licenses\` (identique à celui de la bibliothèque, qui le copie dans la sortie).
- Restent propres à Battery Monitor : `ChartBase`, `TimelineChart`, `WearChart`, et le style `Button.OpenChart`. Ils sont dans `Themes\BatteryMonitor.xaml`, chargé après les styles communs.
- `StatusChip.Severity` est maintenant la gravité OLDS (`OfbridgeLab.Olds.Wpf.Controls.Severity`). Le VM convertit la gravité du moteur terme à terme (`ToChip`) ; le moteur ne dépend pas de la bibliothèque WPF.
- Onglets de la fenêtre centrale : le style commun `Toggle.Tab` attend icône dans `Tag` et titre dans `Content` (même rendu). Le modèle local `IconLabel` est remplacé par celui de la bibliothèque.
- `tools\Synchroniser-OLDS.ps1` supprimé : il est remplacé par `Ofbridge_Lab_Design_System_1.3\wpf\tools\Synchroniser-OLDS.ps1`.
- `tools\Publier.ps1` copie aussi `OfbridgeLab.Olds.Wpf.dll`. Le paquet compte maintenant 3 fichiers, plus `licenses\`.
- Moteur, seuils et textes inchangés (`EngineVersion` reste 3.0.000).
- Mesures :
  - 30/30 tests ; compilation complète sans avertissement ;
  - captures avant (3.0.001) et après (3.0.002) faites au même moment sur ce PC, puis comparées pixel par pixel. Usure, clair et sombre, et « À propos » dans les deux thèmes sont identiques. Les seuls écarts restants viennent des données en direct : tension actuelle (12,81 / 12,82 V) et bord « maintenant » de la barre du jour dans l'historique.

## 3.0.001 — 01/12/2026 — jetons OLDS 1.3.1

- Ressources régénérées depuis OLDS 1.3.1 (`tools\Synchroniser-OLDS.ps1`) :
  - densité compacte lue dans `semantic.layout.compact.*` et `semantic.breakpoint.compactHeight` ;
  - fond assombri de la fenêtre centrale lu dans `semantic.color.overlay.scrim` et `semantic.opacity.scrim`.
- Plus aucune valeur de mise en page codée en dur (l'opacité 0,85 et le seuil 900 venaient du code). Valeurs identiques, rendu inchangé.
- 30/30 tests. Captures sombre et clair, et sur le 13″ : fenêtre de 698 DIP de haut.

## 3.0.000 — 01/12/2026 — passage en version 3

- Numérotation reprise dans la suite du logiciel publié sur GitHub (dernière version : 2.7.0). Décision d'Ofbridge Lab : le passage à .NET marque la version 3.
  - `VERSION` vaut 3.0.000 et la version moteur (`EngineVersion`) aussi.
  - Les règles, les seuils et les textes du moteur sont identiques à ceux de la 2.7.000.
- La version est affichée telle quelle (3.0.000, format MAJEUR.MINEUR.ITERATION).
- À propos :
  - la ligne « Plateforme » (.NET Framework 4.8 · WPF) revient ;
  - la fenêtre prend la taille de son contenu au lieu de celle des graphiques.
- Les versions 0.1.0 à 0.1.5 ci-dessous étaient les étapes du test de bascule.

## 0.1.5 — 01/12/2026 — en-tête et « À propos » allégés

- Sous-titre sous le nom du PC supprimé.
- Barre de titre, dans l'ordre : thème clair/sombre, choix de l'apparence, « À propos ».
- « À propos » réduit à quatre lignes :
  - Version (une seule : celle du logiciel) ;
  - Éditeur ;
  - Licence ;
  - Composants tiers.
  
  Le bouton « Projet sur GitHub » reste. Sont retirés : nom du logiciel, plateforme, moteur, charte graphique, apparence et polices.
- Note : le passage à .NET ne change pas la numérotation du logiciel. La version publiée sur GitHub sera fixée à la sortie (probablement 3.0, à décider par Ofbridge Lab). `VERSION` reste en 0.1.x tant que c'est un test.

## 0.1.4 — 01/12/2026 — « À propos », boutons d'action

- Sous-titre réduit à « Ofbridge Lab · .NET 0.1.4 ». Le moteur, la version OLDS, l'apparence et les polices passent dans l'« À propos ».
- Ligne de bas de page supprimée (« OLDS pilote .NET | … »).
- Bouton « À propos » (icône `Question`) dans la barre de titre. Il s'ouvre dans la fenêtre centrale (Fermer, Échap, clic sur le fond), avec :
  - logiciel, éditeur, plateforme, moteur batterie et charte graphique ;
  - apparence, licence (GPL v3 ou commerciale) et composants tiers ;
  - polices chargées ;
  - bouton « Projet sur GitHub » vers https://github.com/ofbridge-lab/Info_batterie.
- « Performances élevées » est actif par défaut (décision d'Ofbridge Lab). La confirmation avant de modifier le mode d'alimentation reste demandée. L'option `--enable-power-plan-actions` n'est plus nécessaire.
- Icônes sur les 4 boutons d'action :
  - Rapport détaillé : `FileText` ;
  - Paramètres batterie : `GearSix` ;
  - Options d'alimentation : `Plug` ;
  - Performances élevées : `Gauge`.
  
  Chaque bouton a une infobulle qui dit ce qu'il ouvre.
- Apparence : « Suivre Windows » devient « Système ».
- 4 icônes Phosphor ajoutées au design system (GearSix, Plug, Gauge, ArrowSquareOut).
- Moteur inchangé : 30/30 tests.

## 0.1.3 — 01/12/2026 — graphiques en fenêtre centrale

- Les graphiques s'ouvrent dans une fenêtre centrale posée sur l'application (piste d'Ofbridge Lab) :
  - fond assombri, onglets « Historique de charge » / « Courbe d'usure » ;
  - fermeture par Fermer, Échap ou clic sur le fond.
- Le panneau latéral et l'ouverture en dessous sont supprimés : la fenêtre ne change plus de taille, et il n'y a plus de vide sous un graphique court.
- Focus :
  - à l'ouverture, il va sur Fermer ;
  - la touche Tab reste dans la fenêtre centrale ;
  - à la fermeture, il revient au bouton d'ouverture.
- La fenêtre centrale a la même taille sur les deux onglets : elle prend la hauteur du plus grand graphique, et l'autre garde sa place sans être affiché. Passer d'un onglet à l'autre ne la fait plus changer de taille.
- L'historique de charge remplit cette hauteur : les lignes s'espacent, les barres s'épaississent (22 à 40 px au plus) et la légende descend en bas. La taille minimale est inchangée.
- Les boutons d'ouverture remplacent les accordéons : icône, titre et chevron vers la droite.
- `--expand timeline|wear` ouvre la fenêtre centrale (recette).
- Mesuré sur le 13″ en densité compacte : 790 DIP de haut pour 816 disponibles, avec la courbe d'usure entière.
- Moteur inchangé : 30/30 tests.

## 0.1.2 — 01/12/2026 — états de charge plus calmes

- Puce d'état sobre : plus de fond coloré ; seule l'icône porte la couleur d'état, le mot reste en texte courant.
- Une icône par état de charge (choix d'Ofbridge Lab : famille « secteur » pour les 3 premiers, « batterie » pour le reste) :
  - en charge : `PlugCharging` ;
  - chargée · secteur : `PlugsConnected` ;
  - limite de charge : `Leaf` ;
  - ne charge pas : `BatteryWarning` ;
  - se décharge sur secteur : `TrendDown` ;
  - sur batterie : `BatteryEmpty/Low/Medium/High/Full` selon le niveau (seulement visuel, sans alerte) ;
  - aucune batterie : `Prohibit` ;
  - niveau indisponible : `Question`.
- Infobulle au survol de la puce de charge, pour chaque état. Le « i » en double à droite de la puce est retiré : le clic sur la puce ouvre toujours la bulle détaillée.
- Gravité affichée : « Limite de charge ? » passe en neutre et « Branché · ne charge pas » en avertissement. Seule la décharge sur secteur reste en erreur. Les textes et règles du moteur ne changent pas.
- Tuile Santé : un seul « i ». Sa bulle réunit l'explication de la santé et les critères du verdict. La puce « À confirmer » prend l'icône `Question`, une infobulle courte, et ouvre la même bulle.
- 12 icônes Phosphor ajoutées au design system (`assets/phosphor/regular/SOURCES.md`).
- Moteur inchangé : 30/30 tests.

## 0.1.1 — 01/12/2026 — retours de recette et petits écrans

- Petits écrans (règle OLDS `docs/PETITS_ECRANS.md`, créée à cette occasion) :
  - zone de travail et DPI de l'écran de la fenêtre, et non plus de l'écran principal (corrige la fenêtre qui débordait sur le 13″) ;
  - densité compacte sous 900 DIP de haut.
- Graphiques ouverts à droite dans un panneau latéral (bouton Fermer, touche Échap) quand l'écran est assez large, sinon en dessous. Les deux accordéons sont côte à côte, avec icône (historique, courbe) et un chevron qui indique le sens d'ouverture.
- Boutons à deux biseaux opposés (en haut à droite + en bas à gauche). Boutons « i » sans cadre.
- Bip de fin de charge : bouton d'icône (haut-parleur), infobulle qui donne l'état et la raison, **coupé par défaut**.
- Santé : « Borne estimée à l'ouverture · Capacité d'origine non fiable » sur une seule ligne.
- Jetons `component.*` (dimensions) désormais générés. 5 icônes Phosphor ajoutées au design system.
- Option de recette `--display n`. `--expand` fonctionne aussi hors capture.
- Moteur inchangé : 30/30 tests, parité 25/25.

## 0.1.0 — 01/12/2026 — test de bascule

- Moteur batterie 2.7.000 porté en C# (.NET Framework 4.8), dans la bibliothèque sans interface `OfbridgeLab.Battery.Engine`. Les règles, les seuils et les textes sont identiques à ceux de la 2.7.000.
- Interface WPF avec la charte OLDS 1.3 : jetons générés par `tools\Synchroniser-OLDS.ps1`, Lexend embarquée, icônes Phosphor, biseaux, liseré d'accent, thèmes sombre et clair, suivi du thème Windows.
- Préférence d'apparence compatible avec la 0.1.9 (`config\appearance.json`, portable).
- Fenêtre affichée tout de suite avec un état d'attente pendant que powercfg génère le rapport. Les lectures WMI ne passent plus par le fil d'interface.
- 30 tests du moteur. Parité avec le moteur PowerShell vérifiée sur le PC (25/25).
- Outils : `Comparer-Moteur.ps1`, `Capturer-Recette.ps1`, `Publier.ps1`.
