# BurnSmith

![BurnSmith](assets/logo-burnsmith.svg)

**Créateur de disques Blu-ray, Blu-ray 4K et DVD avec menus, pour Windows. Libre et gratuit.**

Glissez vos vidéos, choisissez un modèle de menu ou dessinez le vôtre. Avant de créer le dossier, l’ISO ou le disque, vérifiez la décision pour chaque piste. Toute conversion requiert votre accord.

[Horodatages DVD et UHD, boutons HDMV en 1.0.47](docs/QUALIFICATION-1.0.47.md) · [Découpe musicale et pagination en 1.0.46](docs/QUALIFICATION-1.0.46.md) · [Menus et contrôles de la version 1.0.45](docs/QUALIFICATION-1.0.45.md) · [Résultats et protocole de qualification de la version 1.0.44](docs/QUALIFICATION-1.0.44.md) · [Compatibilité matérielle](docs/COMPATIBILITE.md)

> La lecture sur platine a été vérifiée avec un DVD-R, ainsi qu’avec plusieurs BD-RE sur Panasonic. La [matrice de compatibilité](docs/COMPATIBILITE.md) détaille les formats, menus et pistes effectivement essayés.

![La fenêtre principale de BurnSmith : trois épisodes, le disque BD25, le menu choisi](docs/images/fenetre-principale.png)

## Pourquoi BurnSmith

### Ergonomique

Une seule fenêtre, en thème sombre : on dépose ses vidéos, et tout ce qu'il faut savoir est sur la ligne de chaque vidéo (durée, HDR, pistes audio et sous-titres) ; à droite, le format du disque, sa capacité restante et le menu choisi avec son aperçu. Un clic sur *Démarrer*, *ISO* ou *Graver*. Le crayon d'une vidéo ouvre sa coupe (début, fin, volume, chapitres), le « … » en fait un bonus, et ses listes Audio et Sous-titres règlent les pistes gardées et celles par défaut. Les sous-titres posés à côté de la vidéo (`film.fr.srt`…) sont proposés tout seuls.

Avant de graver, BurnSmith **contrôle le disque qu'il vient de construire** (fichiers, en-têtes, tailles, structure de l'image ISO) et refuse de graver s'il trouve une anomalie.

### Rapide, rien à installer en plus

- **Un seul installateur, rien à télécharger** : tsMuxeR, ffmpeg, ImgBurn et les modèles sont dedans. Ni le Blu-ray ni le DVD ne demandent autre chose. La gravure passe par ImgBurn, que l'installateur met en place s'il manque, ou par le graveur de Windows (IMAPI2).
- **On ne réencode pas ce qu'on peut garder.** Une vidéo Blu-ray déjà conforme est recopiée telle quelle ; avec *Adapter au disque*, elle reste intacte tant qu'elle tient sur le disque et n'est refaite qu'au débit qui le remplit si elle est trop grosse. En 4K, *Passthrough* garde la vidéo HEVC telle quelle ; *Conversion* la refait en HEVC 10 bits.

### 145 modèles de menu

![Six des modèles livrés : Nuit d'encre, Landscape, Cake, Tube cathodique, Camera, Balloons](docs/images/modeles.jpg)

Des menus **prêts à l'emploi** pour un film, une série (page d'épisodes) ou un disque de bonus : 54 modèles libres et 90 modèles portés par l'exe publié, avec leurs pages de menu, de scènes et de réglages. L'exe publié les embarque tous ; le dépôt ne contient que les modèles libres. Un modèle déjà installé sur votre PC est lu sur place et remplace la copie portée.

Tous ces modèles sont déjà dans **un seul format modifiable**, portés par l'exe (et convertis aussitôt quand vous ajoutez un dossier, dans `Documents\BurnSmith\Templates\converted`) : un dossier par modèle, avec un `template.json` lisible et les images séparées par rôle — fonds, boutons (image normale et état sélectionné), cadres et vignette. La bibliothèque de l'éditeur reprend chaque fond et chaque bouton de ces packs, et un pack existant n'est jamais écrasé par une nouvelle conversion ([détails](docs/MODELES.md#un-seul-format--templatejson--images)).

### Des menus à votre image

![L'éditeur de menu : les cinq étapes en haut, la page du menu à gauche, à droite la galerie des modèles par famille](docs/images/editeur-de-menu.png)

L'éditeur dessine **en direct** les pages du disque (menu, scènes, réglages, crédits) et se parcourt comme sur le disque, à la souris ou aux flèches.

- **Composez** : fond (bibliothèque de fonds, ou vos images), police, style de boutons, grille des scènes, couleurs. Les fonds (étape Fond et musique) et les boutons (étape Pages) se glissent sur la page.
- **Vignettes animées** : sur un DVD, chaque case de la page de scènes joue un court extrait de son chapitre au lieu d'une image fixe — la page reste immobile, seules les cases bougent. Pas avec un menu animé ni une musique de menu, et sans effet sur un Blu-ray. Case dans l'éditeur, `--animated-thumbs` en ligne de commande.
- **Surbrillances DVD prises aux modèles** : quand un modèle DVD fournit l'image de survol d'un bouton (`frame/0.dvd.sub.png` et son masque `frame/0.dvd.mask.png`), c'est elle qui devient la surbrillance du DVD, composée page par page et quantifiée en quatre couleurs ; l'état **choisi** a sa propre image, le marqueur du modèle (`selection/0.png`), à sa taille naturelle. Le cadre plat reste le repli pour les boutons sans artwork. `check-highlights --out DOSSIER` écrit les images de page, si un modèle DVD est présent.
- **Trois styles de surbrillance** pour le bouton choisi : cadre d'accent, soulignement, ou libellé en couleur (quand le modèle n'apporte pas sa propre image de survol), avec une **couleur de sélection distincte** de l'accent et sa **transparence** réglable (une couleur et une transparence propres). `--highlight` en ligne de commande.
- **Page de scènes en liste** : les chapitres ou les épisodes s'affichent en lignes de texte au lieu d'une grille de vignettes (le mode liste des thèmes) ; quand le modèle décrit cette liste (`ListTypeText` et ses dix `ItemText`), les lignes prennent ses positions, sa police et ses couleurs. `--list` en ligne de commande (aperçu **et** montage du disque).
- **Posez des éléments libres** : texte, image, cadre, ou **bouton** avec son action (« Mène à » : le film, un chapitre, une page). On les place à la souris sur l'aperçu et on les redimensionne par leurs coins ; ils sont fondus dans l'image du menu, donc identiques sur DVD et sur Blu-ray.
- **Enregistrez vos modèles** (« Mes modèles ») et réutilisez-les d'un disque à l'autre.
- Allez plus loin : **menu animé** (une vidéo en boucle derrière les boutons), **musique** du menu avec fondu, **page Crédits**, **page Bonus**, titre du disque par langue.

## Et aussi

DVD (PAL / NTSC), Blu-ray (1080p, 720p) et Blu-ray 4K · plusieurs vidéos et séries · pistes audio et sous-titres au choix, avec piste et sous-titre **par défaut** · sous-titres externes (`.srt`, `.ass`, `.vtt`, `.sup`, `.idx` + `.sub`) · chapitres automatiques ou à la main · capacité DVD-5/9 et BD-25/50/66/100 · effacement des disques réinscriptibles · [ligne de commande](docs/COMPILER-ET-LIGNE-DE-COMMANDE.md) installée avec l'application, et son skill pour la faire piloter par une IA. Le détail est dans les [fonctionnalités](docs/FONCTIONNALITES.md).

## Démarrer

Télécharger `BurnSmith-Setup-<version>.exe` dans [Releases](https://github.com/Balrog57/BurnSmith/releases) et le lancer. BurnSmith s'installe dans *Program Files* (Windows demande les droits administrateur), avec un raccourci dans le menu Démarrer et un désinstalleur. **L'installation ne télécharge rien** : l'installateur contient ffmpeg et ffprobe (le build 8.1.1 de gyan.dev, sous GPL v3, celui que testent les vérifications), installés dans `Program Files\BurnSmith\tools\ffmpeg`, et le setup officiel d'ImgBurn 2.5.8, lancé en silence si ImgBurn n'est pas déjà dans `Program Files`. **Il se met à jour tout seul** : à chaque démarrage, une copie installée regarde si une release plus récente existe et propose de l'installer ; hors ligne ou déjà à jour, elle ne dit rien. Installation, mise à jour et désinstallation ont été essayées sur de vraies releases jusqu'à la 0.5.4, sur un seul PC. Depuis, le passage de la 0.7 à la 1.0.1 par la mise à jour intégrée a échoué sur ce PC, sans journal pour dire pourquoi : chaque installation en écrit désormais un dans `%TEMP%` (`Setup Log <date>.txt`). La mise à jour lancée depuis l'application ouverte (fermeture, installation, relance) est vérifiée sur un installateur d'essai, sans droits administrateur.

La **bibliothèque de modèles** est dans `Documents\BurnSmith\Templates` : un dossier visible, à sauvegarder ou à enrichir. Vos modèles et vos images n'y sont jamais effacés, même à la désinstallation ([détails](docs/MODELES.md#où-sont-les-modèles-sur-le-disque)).

Le mode **DVD** n'a besoin de rien d'autre que ffmpeg : BurnSmith écrit lui-même la structure VIDEO_TS (IFO, navigation, menus, sous-titres). Pour compiler vous-même : [COMPILER-ET-LIGNE-DE-COMMANDE.md](docs/COMPILER-ET-LIGNE-DE-COMMANDE.md).

## Documentation

Tout est dans [`docs/`](docs/README.md) :

| | |
|---|---|
| [Fonctionnalités](docs/FONCTIONNALITES.md) | tout ce que fait BurnSmith, en détail |
| [Modèles de menu](docs/MODELES.md) | d'où viennent les modèles, la bibliothèque, l'état de chacun |
| [Installer, compiler, ligne de commande](docs/COMPILER-ET-LIGNE-DE-COMMANDE.md) | installateur et mise à jour automatique, compilation, commandes `bd` / `dvd` / `iso` / `burn`, skill IA, vérifications |
| [Plan de production](docs/PLAN-PRODUCTION.md) | où va le projet, dans quel ordre |
| [Compatibilité des disques](docs/COMPATIBILITE.md) | essais sur platines et ISO, formats audio et vidéo vérifiés |

## Reste à faire

Les essais sur Panasonic ont validé le Blu-ray 1080p avec menu HDMV, le pop-up BD-J animé et la lecture UHD HDR10 avec menu HDMV ou BD-J. Une mire UHD avec menu BD-J a aussi été lue en Dolby Vision après conversion au profil 7 MEL. Le [plan de production](docs/PLAN-PRODUCTION.md) détaille les résultats sur platine.

## Licence

MIT ([`LICENSE`](LICENSE)).

Les modèles et boutons livrés dans `assets/library/open` gardent leurs propres fichiers de licence ; la lecture des boutons SVG utilise DotNetProjects.SVGImage (MIT, PropertyTools and DotNetProjects contributors) ; l'écriture des images ISO de Blu-ray 3D (`Udf.cs`) suit celle de tsMuxeR (`iso_writer.cpp`, Apache 2.0, justdan96/tsMuxer) ; les programmes que l'installateur apporte, inchangés, restent sous la leur : tsMuxeR (Apache 2.0, dans la version corrigée et compilée par BDMV Author, avec les bibliothèques de GCC, winpthreads et zlib dont elle a besoin : `tsMuxeR-NOTICES.txt`), dovi_tool et hdr10plus_tool (MIT, quietvoid), ffmpeg (GPL v3 ; sa licence et le lien de ses sources sont dans `tools\ffmpeg`), ImgBurn (gratuiciel de LIGHTNING UK!, dont le setup officiel est lancé tel quel). L'exe publié embarque aussi des images et des mises en page de modèles recueillis sur le PC de publication : elles appartiennent à leurs auteurs et ne sont pas dans le dépôt. Aucun code, interface, police ni programme n'est repris, et BurnSmith n'est affilié à aucun de leurs auteurs.
