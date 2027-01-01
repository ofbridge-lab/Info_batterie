# Changelog

Tous les changements notables de **Battery Monitor** sont consignés dans ce fichier.

Le format s'inspire de [Keep a Changelog](https://keepachangelog.com/fr/1.1.0/).
Versionnage interne `MAJEUR.MINEUR.ITERATION` (itération sur 3 chiffres) — voir
`CONVENTION-VERSIONING-ARCHIVAGE.md` §6.

## [2.7.003] - 2026-12-06

Quatre changements sur l'historique de la batterie (mêmes règles que Battery Monitor .NET 3.0.005).

### Modifié
- **Libellé** : « batterie remplacée » devient « **batterie changée ou reconnectée** » (étiquette de la courbe d'usure, détail des cycles). Windows lève le même drapeau `BatteryChanged` pour un remplacement et pour une batterie déconnectée puis reconnectée. Le regroupement des étiquettes mesure le plus large des deux libellés.
- **Cycles : remise à zéro seulement si le drapeau est confirmé.** Avant, chaque `BatteryChanged` remettait les cycles à zéro, donc 4 déconnexions en un mois effaçaient l'historique. Maintenant il faut en plus, par rapport au relevé précédent, une capacité à pleine charge qui remonte d'au moins 10 % ou une capacité d'origine qui change d'au moins 10 %. Une baisse seule ne confirme pas. Les cycles sont un minimum : dans le doute, on ne remet pas à zéro. La courbe d'usure, elle, continue d'interrompre le trait à chaque drapeau.

### Ajouté
- **Relevés partiels** : un relevé dont la capacité d'origine est inférieure à la moitié de la médiane de l'historique (au moins 3 relevés) est écarté de la référence, de la santé, des cycles et de la détection des chutes brutales. Cas réel : ZenBook UX325EA, 20 405 au lieu de 67 292 mWh (batterie présente une partie du jour, capacités moyennées). Il reste sur la courbe d'usure, en cercle creux non relié, avec une bulle qui l'explique ; le résumé indique « (dont N partiel[s]) ».

Testé : fonctions de décision sur des cas simulés (remplacement, reconnexion, baisse seule, relevé partiel, moins de 3 relevés) ; parité avec le moteur C# sur le HP réel inchangée (24/25, séparateur décimal de la tension nominale).
## [2.7.002] - 2026-12-06

Charge bloquée, batterie non détectée, déconnexions (mêmes règles que Battery Monitor .NET 3.0.004).

### Ajouté
- **« BRANCHÉ · CHARGE BLOQUÉE »** (rouge). Cas réel : Asus ZenBook UX325EA à batterie hors service, charge figée à 45 % / 7 654 mWh sur secteur du 24/11 au 01/12/2026, sans aucune alerte.
  - **Dès l'ouverture** : « Recent usage » montre au moins deux relevés sur secteur à la même capacité, espacés de 3 h ou plus, sous 97 % et hors zones 55-61 / 77-81 %. L'alerte tient tant que la capacité ne bouge pas.
  - **En direct** : Windows dit « en charge » sans puissance donnée, et la capacité restante ne varie pas d'un mWh pendant 10 min.
- **« BATTERIE NON DÉTECTÉE »** (rouge) au lieu de « AUCUNE BATTERIE DÉTECTÉE » (gris) quand une batterie était présente dans les 7 derniers jours de l'historique. La bulle donne la date et le niveau du dernier relevé.
- **Déconnexions répétées** (au moins 2 événements « Battery changed » en 7 jours) : « ⚠ Batterie déconnectée N fois en 7 jours » sur la ligne de puissance quand elle est libre, sinon dans sa bulle et dans celle des états d'alerte.

### Corrigé
- La bulle de la ligne de puissance est effacée quand l'état n'a pas de pourcentage.

Testé : scénarios du ZenBook simulés (6 états vérifiés, captures du bloc Charge) ; HP réel : aucune alerte, « 100 % CHARGÉE · SECTEUR ».
## [2.7.001] - 2026-12-06

Courbe d'usure : changements de batterie lisibles (même correctif que Battery Monitor .NET 3.0.003).

### Corrigé
- **Étiquettes « batterie remplacée » superposées** quand Windows signale plusieurs changements rapprochés (cas réel : 4 en un mois). Chaque changement garde son trait violet, mais les traits trop proches partagent une seule étiquette (« 2 changements de batterie »). Une étiquette près du bord droit est recalée à gauche.
- **Étiquettes écrites sur la courbe** quand la capacité dépasse 100 % de la référence : en présence de changements, l'échelle monte d'un cran pour laisser une bande libre en haut du tracé.
- **Relevé isolé** entre deux changements : carré plein de 7 px au lieu de 3 px, qui passait inaperçu.

### Ajouté
- Bulle au survol d'un relevé de changement : Windows lève ce drapeau pour un remplacement, mais aussi pour une batterie déconnectée puis reconnectée.

Moteur, seuils et textes inchangés. Testé : historique simulé (13 relevés, 4 changements) et historique réel du HP (rendu inchangé, 86 relevés).
## [2.7.000] - 2026-11-26

Courbe d'usure, bouton de réduction, cartes compactes.

### Ajouté
- **Courbe d'usure**, dans un panneau repliable sous la frise (« ► COURBE D'USURE · 82 RELEVÉS DEPUIS LE 26/01/2024 ») :
  - capacité à pleine charge de chaque relevé de l'historique du rapport, en % de la référence de la santé (capacité d'origine si elle est fiable, sinon plus haut relevé) ;
  - grille tous les 10 %, repères en pointillés à 80 % (ambre) et 60 % (rouge), aux seuils du verdict ;
  - dates du début, du milieu de la période et de la fin ;
  - résumé : référence, nombre de relevés, % du premier et du dernier relevé ;
  - **chute brutale** : au moins 10 points perdus en moins d'un mois **et confirmés** par les 2 relevés suivants (encore ≥ 7 points plus bas). Le segment et la ligne de résumé passent en rouge. Sans cette confirmation, le bruit de jauge passait pour de l'usure : sur le HP, 100 → 89 % le 05/03/2024, puis 93 et 98 % juste après. Testé : ton PC réel ne déclenche aucune alerte, et une chute simulée de 16 points est bien signalée ;
  - batterie remplacée (`BatteryChanged`) : la courbe s'interrompt et une ligne violette l'indique ;
  - au survol, une bulle donne la date, la capacité et le % du relevé le plus proche.
- **Accordéon** : déplier la frise replie la courbe, et inversement. Les deux dépliées dépasseraient 1 100 px de haut, donc sortiraient de l'écran avec une mise à l'échelle de 150 %.
- **Bouton de réduction** dans la barre de titre, à gauche de la croix : trait cyan dessiné (le « ─ » de Consolas sortait court et trop haut), qui se remplit de cyan au survol. Un clic sur l'icône de la barre des tâches restaure la fenêtre.

### Modifié
- **Cartes Fiche et Capacités ramenées de 140 à 116 px** (5 lignes au maximum) : tout ce qui suit remonte de 24 px.
- Titre de la fenêtre arrêté avant les boutons, avec « … » si le nom du PC est trop long.

## [2.6.001] - 2026-11-25

### Corrigé
- **Ligne de puissance vide sur les PC dont le firmware ne donne pas la puissance** (constaté sur un HP, chargeur débranché). Mesure : `ChargeRate` = 0 et `DischargeRate` = « inconnu » (-2147483648), sur secteur comme sur batterie. L'estimation de Windows (`PowerStatus.BatteryLifeRemaining`) vaut aussi -1. Deux replis sont ajoutés, par ordre de priorité :
  1. **Puissance mesurée par l'app** à partir de la variation de la capacité restante entre deux paliers de la jauge (≈ 1 %, soit 514 mWh, sur le HP ; au moins 2 paliers et 2 min). Affichage : `▼ ≈ 6.2 W · autonomie ≈ 6 h 29`, et de même en charge (`▲ ≈ 15.4 W · pleine dans ≈ 1 h 19`).
  2. **Consommation habituelle** tirée du rapport, dès le débranchement et en attendant une mesure : sessions actives sur batterie (`RecentUsage`, Ac = 0), Σ énergie ÷ Σ durée, avec au moins 30 min cumulées. Sur le HP : 9,3 W (205 495 mWh sur 22,1 h). Affichage : `▼ ≈ 9.3 W habituels · autonomie ≈ 5 h 16`.

  Une bulle au survol de la ligne indique sa source (firmware, mesure ou habituelle). Le « ≈ » signale une valeur qui ne vient pas du firmware.

### Ajouté
- **Tension nominale sans droits admin** : `Win32_PortableBattery.DesignVoltage` (11,55 V sur le HP, valeur fixe), utilisée quand `BatteryStaticData` n'est pas lisible. La carte Fiche affiche maintenant la tension nominale et la tension actuelle.

## [2.6.000] - 2026-11-25

Puissance et autonomie en direct, nouveaux états de charge (lot 2 du brief du 21/11).

### Ajouté
- **Puissance en direct** dans la ligne du titre du bloc Charge, entre « CHARGE LEVEL » et « [ SON ] » :
  - en charge : `▲ 24.3 W · pleine dans ≈ 0 h 53` ;
  - sur batterie : `▼ 8.4 W · autonomie ≈ 3 h 34`.

  La source est `BatteryStatus.ChargeRate` / `DischargeRate` (mW), lissée sur les 3 dernières mesures et remise à zéro au branchement ou au débranchement. Valeur « inconnue » de Windows (-2147483648, mesurée sur le HP) : la ligne reste vide, jamais « 0 W ». Durées au-delà de 24 h : non affichées.
- **Nouvel état « SE DÉCHARGE SUR SECTEUR »** (rouge) : chargeur branché mais batterie qui se vide pendant 3 lectures de suite (≈ 15 s), signe d'un chargeur trop faible, d'un câble USB-C non PD ou d'un connecteur défaillant. Distinct de « BRANCHÉ · NE CHARGE PAS ».
- **Nouvel état « BRANCHÉ · LIMITE DE CHARGE ? »** (ambre) : branché, sans charge ni décharge, autour de 60 % (55-61) ou 80 % (77-81). C'est en général un mode de préservation du constructeur. Il remplace le rouge alarmiste dans ce cas (brief, point 12).
- **Bulles d'explication** au survol des états qui demandent une action : se décharge sur secteur, limite de charge, ne charge pas. Elles indiquent les causes possibles et quoi vérifier.

### Corrigé
- **« 99 % EN CHARGE » indéfiniment, sans bip de fin de charge** : une fois la batterie pleine, beaucoup de firmwares laissent « Charging » vrai avec 0 W (mesuré sur le HP : `Charging = vrai`, `ChargeRate = 0` à 99 %). Au-dessus du seuil de 97 % avec 0 W, l'état est maintenant « CHARGÉE · SECTEUR », et le bip retentit.

### Modifié
- La lecture de `BatteryStatus` passe par `Get-BatteryStatusReadings`, qu'un test peut remplacer. Les 8 états ont été testés ainsi avec des lectures simulées : sur batterie, en charge, décharge sur secteur (1 puis 3 lectures), limite 80 %, pleine à 0 W, ne charge pas à 45 %, débit inconnu.

## [2.5.000] - 2026-11-25

Verdict pour l'atelier, repli de charge réparé, tension correctement libellée (lot 1 du brief du 21/11).

### Ajouté
- **Verdict de santé** : une étiquette en haut à droite du bloc Santé, dans le style de `[ SON : ACTIVÉ ]` :
  - `[ BONNE ]` en vert (≥ 80 %), `[ USÉE ]` en ambre (60-79 %), `[ À REMPLACER ]` en rouge (< 60 %) ;
  - **santé estimée** (un maximum) : on ne conclut que ce qui est prouvé. ≤ 59 % donne À REMPLACER, ≤ 79 % donne USÉE, et ≥ 80 % donne `[ À CONFIRMER ]` en cyan, car une santé d'au moins 80 % n'est pas prouvée (conseil : tester l'autonomie réelle) ;
  - au survol, une bulle donne les seuils, la santé et, en mode estimé, ce que le verdict ne peut pas affirmer.
- **Tension nominale** dans la carte Fiche, seulement si Windows la donne (`BatteryStaticData`, en administrateur).

### Corrigé
- **Repli de charge jamais utilisé sur un PC à une seule batterie.** `$wmi = if (…) { @(…) }` déroulait le tableau à un élément : la batterie devenait l'objet lui-même, dont `.Count` vaut `$null`. Le repli `Win32_Battery` ne s'activait donc jamais, et l'app affichait « NIVEAU DE CHARGE INDISPONIBLE ». Le défaut existait depuis l'ajout du repli. Écrit maintenant `@(if …)`. Même protection pour la liste des batteries et l'historique du rapport.
- **Repli élargi** (bug 1 du brief) : `Win32_Battery` est aussi interrogé quand la capacité pleine WMI manque ou ne correspond pas, et plus seulement quand `BatteryStatus` est vide. Testé avec la capacité pleine vidée de force : 98 % au lieu de « NIVEAU DE CHARGE INDISPONIBLE ».
- **« Voltage » mal libellé** : `Win32_Battery.DesignVoltage` est en fait la tension **actuelle**. Elle est identique à `BatteryStatus.Voltage` et varie (12,77 / 12,37 / 12,34 V d'une capture à l'autre). Elle s'affiche maintenant « Tension actuelle : 12.90 V », mise à jour toutes les 5 s, toujours avec 2 décimales.
- Cycles estimés à moins de 1 : « < 1 depuis le … » au lieu de « ≥ 0 ».

### Modifié
- `Win32_Battery` est interrogé une seule fois au démarrage, au lieu de trois.

## [2.4.000] - 2026-11-25

Estimation des cycles de charge quand le firmware ne les communique pas.

### Ajouté
- **Cycles estimés** : quand le firmware renvoie 0 cycle (non communiqué), Battery Monitor les estime à partir de l'historique du rapport Windows. Chaque relevé donne l'énergie consommée sur batterie (`ActiveDcEnergy` en marche + `CsDcEnergy` en veille moderne). Cycles ≈ somme des énergies ÷ capacité pleine de chaque période (1 cycle = 1 batterie pleine consommée, même en plusieurs fois).
  - Affichage : **« Cycles : ≥ 136 depuis le 26/01/2024 »**. C'est un minimum, arrondi à l'inférieur : rien n'est connu avant le début de l'historique.
  - La date affichée est celle du **début de l'historique batterie**, et non la date d'installation de Windows. Sur le PC mesuré, Windows date du 07/05/2022, a été mis à niveau le 25/02/2026, et son historique batterie commence le 26/01/2024.
  - **Batterie remplacée** (`BatteryChanged` dans le rapport) : le comptage repart de la date du remplacement.
  - Si le firmware donne un vrai nombre de cycles, c'est lui qui est affiché.
  - Mesuré sur un HP Spectre x360 : ≈ 137 cycles sur 1 033 jours d'historique continu. Recoupé sur 3 jours avec le détail des décharges : même ordre de grandeur (±20 %), donc valeur indicative.
- **Bulle « i » dans la carte Capacités** : elle explique la méthode, l'énergie totale consommée, le nombre de cycles et la date de début.

### Modifié
- La bulle d'info est maintenant une fonction commune (`Add-InfoIcon`, une seule bulle partagée), utilisée par la santé et par les cycles.

## [2.3.003] - 2026-11-24

### Corrigé
- **La fenêtre s'ouvrait derrière les autres**, ce qui faisait croire que le programme ne s'était pas lancé. La fenêtre n'apparaît qu'après ≈ 4 s (rapports `powercfg`), et l'exe PS2EXE crée d'abord une fenêtre cachée : Windows refusait le premier plan à la vraie fenêtre. Mesuré avant le correctif : fenêtre inactive, avec 5 fenêtres visibles devant elle, dont celle de l'app au premier plan. À l'affichage, la fenêtre passe maintenant brièvement en « toujours au-dessus », est activée, puis revient à la normale. Vérifié sur 3 lancements : seules des fenêtres système « toujours au-dessus » restent devant (barres des tâches).

## [2.3.002] - 2026-11-24

### Corrigé
- **Carte Capacités, ligne Usine en mode estimé** : elle affichait le chiffre déclaré par le firmware (« 51 374 (non fiable) »), qui est une copie de la capacité actuelle. On lisait donc deux fois la même valeur, comme si la batterie n'avait aucune usure. Elle affiche maintenant « Usine : inconnue (firmware) ». La référence retenue reste sur la ligne suivante, et l'explication est dans la bulle « i ».

## [2.3.001] - 2026-11-24

### Modifié
- **Bloc Santé ramené de 100 à 80 px** : le texte sous la barre étant passé dans la bulle d'info, il restait un vide en bas du bloc. Le bloc Charge, la timeline, les boutons et la signature remontent de 20 px ; la fenêtre est plus courte d'autant. Rendu vérifié à l'écran en santé estimée et en santé normale.

## [2.3.000] - 2026-11-24

Cadre de fenêtre TechCheck et bulle d'info pour la santé estimée.

### Ajouté
- **Cadre de fenêtre Cyber-HUD**, repris de TechCheck (`Theme\CyberChrome.xaml`). Le cadre Windows est supprimé et remplacé par une barre de titre de 34 px (#08090F, titre cyan Consolas 12 gras, filet bas). Un bouton fermer de 46×34 affiche une croix rouge (#FF3B3B) qui devient un carré rouge plein au survol. La fenêtre a une bordure de 1 px (#1F2A33), sans arrondi. On la déplace en tirant la barre de titre, et Échap la ferme.
- **Bulle d'info de la santé estimée** : une icône carrée « i » à droite du titre « Santé de la batterie », qui s'inverse au survol. La bulle est dessinée aux couleurs Cyber-HUD (fond Panel, bord cyan, titre cyan, usure et santé en ambre) au lieu de l'infobulle jaune de Windows. Elle explique pourquoi la valeur est estimée et donne la référence, sa date, la capacité actuelle, l'usure minimale et la santé maximale.

### Modifié
- Bloc Santé en mode estimé : les deux lignes de texte sous la barre sont retirées. Il ne reste que la valeur « ≤ x % », et l'explication passe dans la bulle.

### Corrigé
- **Barre d'état verte du bloc Charge invisible à l'écran** : le texte de charge, ajouté avant elle, la recouvrait (seuls 2 px dépassaient). Elle est maintenant passée au premier plan. Les captures de test (`DrawToBitmap`) ne respectent pas l'ordre d'empilement, ce qui masquait le défaut.

## [2.2.000] - 2026-11-24

Garde-fou contre les firmwares qui recopient la capacité actuelle dans la capacité d'origine.

### Ajouté
- **Santé estimée quand la capacité d'origine est fausse.** Mesuré sur le HP Spectre x360 13-w0XX (BIOS F.52) : `DesignCapacity` est égale à `FullChargeCapacity` dans les 85 relevés de l'historique (de 47 020 à 58 965 mWh), d'où une santé de 100 % alors que la batterie a perdu au moins 13,5 %. Si la capacité d'origine vaut la capacité actuelle **et** varie dans l'historique, ou si elle manque, la référence devient le **plus haut relevé connu**. Le bloc Santé affiche alors « ≤ 86.5 % », avec en dessous « ESTIMÉE · usure ≥ 13.5 % », la référence et sa date.
- **Lecture de l'historique partagé `ofbridge.battery-history/1`** (`batterie-historique.json`, écrit par CyclObs), dans `%ProgramData%\OfbridgeLab\Batterie\` puis dans `Historique\` à côté de l'exe. La référence retenue est le maximum trouvé. Un fichier absent ou invalide est ignoré sans erreur. Contrat : `CONTRAT_batterie-historique_ofbridge.md`.
- Carte Capacités en mode estimé : « Usine : 51 005 (non fiable) » et une ligne « Référence ».

### Modifié
- Cycles à 0 → « non communiqué (firmware) » (au lieu de « N/A ») : le firmware ne fournit pas la valeur, ce n'est pas zéro cycle.

### Corrigé
- `[math]::Min(100, x)` choisissait la version entière de la fonction et tronquait 86,5 en 86 : remplacé par `100.0`.

## [2.1.003] - 2026-09-28

Corrections issues de l'audit complet du code.

### Corrigé
- **Timeline corrompue** : la recherche lisait aussi le tableau « Battery usage » (même structure, mais une durée à la place de la source AC/Battery) → blocs gris intercalés (ex. 742 min grises sur une journée). Seules les lignes avec la cellule `class="acdc"` (tableau « Recent usage ») sont retenues. Motif en `[^<]*` : une première version en `.*?` provoquait un retour arrière catastrophique (**62 s** de gel au lancement, détecté en test avant publication).
- **Texte de charge tronqué** en multi-batterie (« BRANCHÉ · NE CHARGE PAS · 2 batt. » ≈ 700 px pour 580) → la police passe de 22 à 19/16/14 pt pour que le texte tienne.
- **« ··· » pendant 5 s au lancement** : le 1er affichage de la charge attendait le 1er intervalle du timer → mise à jour immédiate (`Update-Charge`).
- **Rapport périmé** : les rapports `%TEMP%` du lancement précédent sont supprimés avant régénération ; si `powercfg` échoue, rien n'est relu et « Rapport détaillé » l'indique.
- Charge pondérée : mWh pleins limités aux batteries **actives** (appariées par `InstanceName`) au lieu de toutes.
- Le texte de charge masquait le bord droit du cadre cyan (retrait de 1 px).

### Modifié
- Polices, pinceaux et stylos créés **une fois** et libérés à la fermeture, au lieu d'être recréés à chaque dessin (mémoire native libérée proprement ; pas de fuite de handles GDI — vérifié).
- Rafraîchissement de la charge allégé : capacité pleine lue une fois, `Win32_Battery` interrogé seulement en repli → **≈ 49 ms** par rafraîchissement au lieu de ≈ 175 ms.
- Nouveau message « NIVEAU DE CHARGE INDISPONIBLE » si aucune source ne donne le niveau (au lieu de « 0 % »).

## [2.1.002] - 2026-09-28

### Ajouté
- Bouton **`[ SON : ACTIVÉ / COUPÉ ]`** dans le bloc de charge : coupe/réactive le bip de fin de charge. Réactiver le son sur une batterie déjà chargée ne déclenche pas de bip tardif. Réglage **non mémorisé** (rien n'est écrit sur le PC client, retour à ACTIVÉ à chaque lancement).
- Repli WMI (`BatteryStaticData`, `BatteryFullChargedCapacity`) quand le rapport `powercfg` ne fournit pas les capacités.
- État « AUCUNE BATTERIE DÉTECTÉE » (au lieu de rester bloqué sur « ··· »).

### Modifié
- **Quatre états de charge** distincts, lus dans `root\wmi\BatteryStatus` (repli `Win32_Battery`) : EN CHARGE (cyan), CHARGÉE · SECTEUR (vert), BRANCHÉ · NE CHARGE PAS (rouge — chargeur insuffisant, défaut batterie/circuit, ou limite constructeur 60/80 %), SUR BATTERIE (ambre).
- Seuil « chargée » abaissé à **97 %** (beaucoup de firmwares plafonnent à 98-99 %).
- Niveau de charge **pondéré par capacité** (mWh restants / mWh pleins) au lieu d'une moyenne simple — significatif en multi-batterie.
- Santé non calculable → **« N/D »** avec explication ; carte Capacités → « non communiquée » au lieu de « 0 mWh ».

### Corrigé
- Fiche technique tronquée à la **1re lettre** sur les PC mono-batterie (PowerShell déroulait la liste à 1 élément en chaîne) → les 5 extractions sont entourées de `@( )`.
- « EN CHARGE » affiché à tort : `BatteryStatus = 2` signifie seulement « sur secteur ».
- « 100 % CHARGÉE » affiché alors que le PC était sur batterie (absence de test secteur).
- Bip répété toutes les 5 s : `$hasBeeped` était recréé localement à chaque tick → `$script:hasBeeped`.
- Santé affichée « 0 % » (comme une batterie morte) quand la capacité manquait.
- Source réenregistrée en **UTF-8 avec BOM + CRLF** (la version reçue était sans BOM → accents corrompus sous PS 5.1).
- **Multi-batterie : décalage des données** quand une valeur manquait. Les champs étaient extraits séparément du HTML puis appariés par position. Les batteries sont désormais lues depuis le **rapport XML** (`powercfg /batteryreport /xml`) : un nœud `<Battery>` par batterie, valeurs brutes. Le HTML reste utilisé pour la timeline et le bouton « rapport détaillé ».
- Repli WMI apparié par **nom d'appareil** (`BatteryStaticData.DeviceName`) puis par `InstanceName` ; la position ne sert qu'à nombre de batteries égal.
- Carte Capacités multi-batterie : valeur manquante → « ? » dans le détail et total « incomplet » (au lieu d'une somme partielle présentée comme complète).

### Connu, non traité
- « ACTIVER PERF. ÉLEVÉE » crée un plan d'alimentation permanent sur le PC client, sans bouton de retour arrière.

## [2.1.001] - 2026-07-27

> **Exception assumée :** le gradient de la barre de santé déroge à la règle « aucun
> gradient » de la convention Cyber-HUD (§3). Écart intentionnel, limité à ce projet
> (voir `STATE.md`).

### Modifié
- **Saut de version** `1.1.000` → `2.1.001` pour corriger une erreur de numérotation (réalignement sur la numérotation réelle du projet). Les versions `1.1.001` → `2.1.000` sont volontairement sautées.
- Barre de santé : **gradient rétabli** (rouge → violet sur les segments remplis).
- Recompilation de `Battery_Monitor.exe` via PS2EXE 1.0.17 : **64 bits**, sans console, icône `batterie.ico`, métadonnées renseignées (Description « Moniteur de batterie », Copyright « © ofbridge-lab », version `2.1.1.0`). Formule consignée dans `Build.ps1`.

### Corrigé
- Bouton renommé **« ACTIVER PERF. ÉLEVÉE »** : la commande n'activait rien (`-duplicatescheme -s` invalide). Nouvelle logique **idempotente** — active la copie « Performances élevées » si présente, sinon la crée depuis le modèle Windows (`-duplicatescheme <modèle> <GUID_destination_fixe>`) puis l'active (`-setactive`), avec confirmation du schéma actif. Nécessaire car le schéma est masqué sur les portables à veille moderne.

### Supprimé
- Helper `Get-HealthColor` (devenu inutile après le retour au gradient).

## [1.1.000] - 2026-07-27

### Ajouté
- Bouton « MODE PERFORMANCE » exécutant `powercfg -duplicatescheme -s 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c` (avec confirmation + affichage de la sortie).
- Timeline d'usage **pliable** : titre cliquable (chevron ►/▼), repliée par défaut, fenêtre redimensionnée dynamiquement (`Update-Layout`).
- Support **multi-batterie** : parsing de tous les blocs du rapport, capacités et santé agrégées sur les totaux, cartes « Fiche Technique »/« Capacités » adaptatives, timer de charge robuste aux tableaux WMI (charge moyenne, statut = charge si l'une charge).
- Constante interne `$ScriptVersion` (synchro avec `VERSION`), affichée dans le sous-titre.
- Initialisation du suivi projet : `VERSION`, `CHANGELOG.md`, `STATE.md`, dossier `_archive/`.

### Modifié
- **Unification du style** sur la palette canonique `Palette.cs` (TechFixerHub.NET) : `Panel #0F1020`, `Panel2 #0D0E1C`, `Border #1F2A33`, `Muted #4A7A8C`, `Dim #2A4A55`, ajout `Green #41B375` / `Red #FF3B3B`.
- Barre de santé : suppression du gradient (interdit par la convention) → couleur unie selon seuil (vert ≥80 %, ambre 50–79 %, rouge <50 %).
- Boutons `btn-hud` : refonte hover = inversion (fond plein couleur bordure, texte foncé) ; disposition sur 2 rangées de 2.

### Corrigé
- `$battWMI.DesignVoltage` et `EstimatedChargeRemaining` plantaient en cas de tableau (2+ batteries) → valeurs désormais normalisées via `@(...)`.

### Supprimé
- Couleur hors-palette `$cAccent3 #FF6B35` (inutilisée).
