# Qualification de BurnSmith 1.0.44 du 14 décembre 2026

## Ce que vérifie cette version

Essais sous Windows avec des mires synthétiques et des extraits de qualification copiés. Aucun film personnel, disque physique ou ISO utilisateur n’est nécessaire. Les contrôles portent sur plusieurs compilations successives de la branche. Les essais ciblés ont été rejoués après les corrections correspondantes.

| Parcours | Résultat et critère |
| --- | --- |
| Compilation et tests | Release sans avertissement, 63 tests .NET réussis. Le test de cycle de vie des modèles vérifie le refus d’un homonyme même en changeant la casse et compare les octets du premier modèle. |
| Interface WPF | Accueil, projet, réglages avancés, éditeur Saison, coupe et file rendus. Précontrôle piloté dans la fenêtre réelle. Le raccourci de refus ouvre les paramètres avec l’autorisation toujours décochée. Fermer ne crée ni dossier ni espace de travail. |
| Blu-ray strict | Le 960 × 540 à 50 i/s est refusé avec `--quality source`. Le 1920 × 1080 à 24000/1001 conserve sa cadence, ses images décodées et ses paquets AC-3. La source et l’ISO voisine restent intactes. |
| Synchronisation | Le MKV synthétique indique 256 échantillons d’amorce à 48 kHz. Le premier PTS audio vaut 53 999 520 et le premier PTS vidéo 54 000 000. Après ces 480 ticks, le PCM utile correspond exactement. Le M2TS de la fenêtre et celui de la CLI ont le même SHA-256 `130c1f0fdf44f568d8a71020f8a7873177dce202e5057a50752ee19fec875f2b` sur le témoin 1080p de référence. Les deux JPEG du dossier META/DL sont présents. |
| DVD autorisé | Conversion HD vers MPEG-2 720 × 480 à 30000/1001, deux flux AC-3 5.1. Le témoin TrueHD ne dure que 107 ms. Il sert à contrôler le traitement des pistes, pas la synchronisation d’un film. |
| Blu-ray autorisé | Le 540p50 devient du H.264 1920 × 1080 à 25 images/s signalé en champs. L’AC-3 est copié. |
| UHD autorisé | DV7 réencodé avec 24 images de base et 24 RPU sur la couche secondaire. HDR10+ réencodé avec 36 images et 36 métadonnées. Le DV8.1 à couche unique perd ses RPU dans le parcours base HDR10, ce qui requiert une autorisation. Les profils 5 et 8.4 sans base vérifiée sont refusés. |
| Parité des cinq conversions | Décisions et motifs par piste comparés au JSON, puis mesures FFprobe et empreintes FFmpeg comparées entre VOB ou M2TS. Les cinq comparaisons concordent. Les trois sorties UHD conservent le TrueHD et le DTS-HD MA 7.1 avec ajout d’AC-3 au TrueHD. Aucun décodage Atmos sur ampli. |
| Coupe UHD | Voir la [mesure détaillée](COMPATIBILITE.md#coupe-sonore-uhd-du-14-décembre-2026). Le test avec dovi_tool 2.3.4 contrôle les images et les RPU de 12 à 83, les PTS dont celui de l’image 81, les 94 paquets AC-3 et les refus à 328 RPU pour 333 images. Les douze fichiers de la précédente sortie sont préservés. |
| Disques et montage | Les suites locales `check-bd`, `check-edit` et `check-reliability` incluent le DVD. Elles couvrent notamment chapitres, bonus, sélection des pistes, sous-titres, effets, diaporama, menus, HDMV, BD-J, 3D, intégrité, échecs et annulation. |
| Images de qualification | Deux ISO Blu-ray, une ISO UHD et un dossier AVCHD passent `check-disc` et `scan-damage`. Les deux ISO BD-J passent `check-navigation`. Cette commande ne prend pas en charge HDMV ni l’AVCHD sans menu. |
| Modèles et bibliothèque | 169 modèles essayés localement, 150 packs contrôlés, 142 comparaisons de rendu à l’identique, 358 fonds et 544 boutons. Ces ensembles diffèrent selon les ressources installées. L’archive de publication contient 94 packs complémentaires. Les 567 couples SVG/PNG ont été mesurés, avec au plus 11,25 % de pixels au-delà du seuil de différence. |
| Ergonomie des menus | Retour replacé dans la zone de sécurité. Saison, Streaming, Streaming V2 et UHD Streaming V2 passent chacun 46 configurations sans chevauchement signalé après correction. Deux modèles importés, Cloudy Ocean Night et Infinite Universe, présentent des cadres superposés. Leur dessin est conservé. Vérifier la lisibilité et le focus sur platine. |
| Utilitaires | Plan, récapitulatif, synchronisation film, éléments, survols, analyse des dommages, découverte des lecteurs, commandes de lecture et logique de mise à jour testés. La vérification BD-RE est simulée avec 14 400 secteurs, dont 288 au-delà du volume monté, refus d’extension et corruption du dernier octet. |

## Références et limites

Le [livre blanc BD-ROM de la Blu-ray Disc Association, sections 4.1, 4.3 et 4.4](https://us.blu-raydisc.com/wp-content/uploads/sites/2/2019/09/bdj_gem_application_definition-15496.pdf#page=17) décrit l’alignement de 32 paquets de 192 octets par unité de 6 144 octets, les cadences HD et le Dolby Digital à 48 kHz jusqu’à 5.1 et 640 kbit/s. Une unité incomplète est désormais signalée. Le scanner distingue le bourrage probable de 31 unités du menu de test grâce au compteur, au contenu et aux horodatages. Cette distinction est une heuristique de BurnSmith.

L’[annonce officielle UHD](https://us.blu-raydisc.com/wp-content/uploads/sites/2/2019/09/20150513-BDA-Completes-UHD-BD-Spec1.pdf) décrit notamment le 3840 × 2160 et les capacités 66 et 100 Go. Ces documents publics ne constituent pas une certification BDA, Dolby ou DTS.

## Rejouer sans gravure

Depuis le dépôt sous Windows avec .NET 10, Python, FFmpeg et les outils indiqués dans [le guide de compilation](COMPILER-ET-LIGNE-DE-COMMANDE.md), utiliser un dossier de test neuf. Les suites de création peuvent monter temporairement leurs propres ISO.

```powershell
$ErrorActionPreference = 'Stop'
dotnet build BurnSmith.slnx -c Release -warnaserror
if ($LASTEXITCODE) { throw 'Compilation' }
dotnet test tests/BurnSmith.Tests -c Release --no-build
if ($LASTEXITCODE) { throw 'Tests .NET' }
$cli = (Resolve-Path './src/BurnSmith.Cli/bin/Release/net10.0-windows/BurnSmith.Cli.exe').Path
python tests/check_strict.py $cli
if ($LASTEXITCODE) { throw 'Copie stricte' }
python tests/check_dv_trim.py
if ($LASTEXITCODE) { throw 'Coupe Dolby Vision' }
foreach ($test in 'plan','recap','film-sync','scan-damage','elements','highlights','edit','bd','reliability','play','drives','update','templates','conversion','library','fidelity','vectors') {
    & $cli "check-$test"
    if ($LASTEXITCODE) { throw $test }
}
foreach ($model in 'Saison','Streaming') {
    & $cli check-templates --only $model --matrix
    if ($LASTEXITCODE) { throw $model }
}
$pack = Join-Path $env:TEMP ("burnsmith-" + [guid]::NewGuid())
& $cli make-qualif-pack --out $pack
if ($LASTEXITCODE) { throw 'Création des témoins' }
$media = @(Get-ChildItem $pack -Filter '*.iso' -File | ForEach-Object FullName)
$media += Join-Path $pack '04_AVCHD_USB/AVCHD'
foreach ($disc in $media) {
    & $cli check-disc $disc
    if ($LASTEXITCODE) { throw $disc }
    & $cli scan-damage $disc
    if ($LASTEXITCODE) { throw $disc }
    if ((Split-Path $disc -Leaf) -match '^0[23]_') {
        & $cli check-navigation $disc
        if ($LASTEXITCODE) { throw $disc }
    }
}
```

La bibliothèque doit avoir été convertie pour les contrôles de packs. Le script de coupe et le pack laissent leurs sorties pour inspection. Refaire la comparaison WPF en choisissant le dossier sans menu, en contrôlant chaque ligne avant démarrage puis en comparant les flux finaux. Utiliser uniquement des destinations jetables.

## Essais encore à faire

- Sur une platine et un support dédiés, suivre la liste produite par `make-qualif-pack` pour la boucle animée, les touches de télécommande, le fondu, la reprise après éjection et l’AVCHD USB. Contrôler le dernier secteur d’un BD-RE sur matériel uniquement lors d’un essai autorisé.
- Mesurer la luminance HDR avec un écran calibré et vérifier le rendu Atmos, DTS-HD MA et Dolby Vision avec un décodeur compatible. Tester les longs métrages, les coupes multiples et plusieurs pistes décalées indépendamment.
- Parcourir les autres modèles sur la matrice étendue, les variantes de pilotes GPU, les échelles Windows et la navigation au clavier avec lecteur d’écran. Tester un échec d’installation et une restauration dans une machine jetable.
