# Qualification de BurnSmith 1.0.48

La base de travail est la 1.0.47 de la branche principale. Les tests utilisent des médias synthétiques et des répertoires de sortie temporaires. [Guide et commandes de reproduction](AMELIORATIONS-AUTHORING.md).

## Fenêtres Windows

Le pilote [BurnSmith.UiChecks](../tests/BurnSmith.UiChecks/Program.cs) charge les ressources WPF de l’application et ouvre ses vraies fenêtres dans un processus de test. Il déclenche les commandes des contrôles, renseigne les dialogues Windows du processus et vérifie les résultats. Il prépare certaines données directement dans le projet. Il ne valide pas chaque geste physique à la souris ou au clavier.

Les 14 scénarios de [AuthoringUi.ps1](../tests/AuthoringUi.ps1) ont abouti sur le commit applicatif `1509407`. Les contrôles sont regroupés ci-dessous.

| Scénario | Résultat observé |
|---|---|
| controls | PSD ZIP avec prédiction, groupe et placement, remplacement dans le cadre, transformation en bouton, couleur de sélection, pistes et séquence, actions de chapitre, composite, pop-up personnalisé et import HDMV fixe puis animé |
| main | Ajout des deux vidéos, copie du volume à 85 %, fusion en un titre de plus de 11 s, correction du SRT, réduction de la première durée pour libérer cinq images et export de deux sous-titres PGS |
| photos | Création d’un diaporama avec zoom avant, deux panoramiques, zoom arrière et fondu |
| intro | Import du film et de l’introduction HDMV dans deux lignes distinctes, seule la seconde marquée comme introduction |
| navigation | Sélection d’un autre bouton, départ au chapitre 2 du titre 1, choix des pistes, passage au titre 2 et retour au bon bouton. Retour au menu en fin de chapitre hors séquence |
| mixed | Refus avant fabrication au passage de 1280 × 720 à 640 × 360 à l’image 49 du TS |
| dvd, hdmv, bdj | Création depuis la fenêtre principale et vérification de la structure de chaque dossier |
| hdr | Source avec MaxCLL de 4 000 nits, flux de sortie identifié comme SDR |
| music | Sélection d’un FLAC de 307 s, durée automatique et vérification du flux de menu obtenu |
| gpu | Sur cette carte NVIDIA, deux reprises avec des consignes de 2 500, 2 358 puis 2 224 kbit/s. Une autre carte peut respecter le budget initial et ne pas déclencher ce scénario |
| 200, 500 | Deux parcours de toutes les pages du menu et contrôle du nombre de pages conservées en mémoire |

## Mémoire de l’éditeur

Valeurs en Mio de mémoire résidente du processus WPF, mesurées avec `WorkingSet64` et `PeakWorkingSet64`. Le pic inclut l’ouverture et les deux parcours. La dernière colonne est une mesure de diagnostic après fermeture et récupération forcée de mémoire par le pilote. L’application ne force pas cette opération.

| Projet | À l’ouverture | Premier parcours | Deuxième parcours | Pic | Après récupération |
|---|---:|---:|---:|---:|---:|
| 200 épisodes, 36 pages, avant optimisation | 429 | 1 048 | 1 054 | 1 054 | non mesuré |
| 200 épisodes, 36 pages, après optimisation | 328 | 510 | 691 | 716 | 561 |
| 500 épisodes, 86 pages, après optimisation | 488 | 711 | 1 138 | 1 283 | 841 |

Sur 200 épisodes, le pic baisse de 338 Mio, soit 32 %. Le premier projet réutilise la même image. Le second utilise 500 copies du même JPEG sous des chemins distincts. Les deux projets ont 96 repères de chapitre. Ces mesures concernent le rendu et la navigation dans les menus. Elles excluent la mémoire des encodeurs externes et la lecture simultanée de centaines de fichiers vidéo.

La consommation augmente encore entre les deux parcours. Le seuil de 1 536 Mio du test est un seuil de détection d’une régression sur ce poste. Il ne constitue pas un plafond garanti. Les essais ne permettent pas de conclure sur une session de plusieurs heures.

## Vérifications complémentaires

- Les 84 tests automatisés avec médias ont également réussi avec la version de FFmpeg retenue pour l’installateur. Ils incluent la cadence, les raccords audio et vidéo, les repères de chapitre, les modes de compression PSD et la réimportation des menus.
- Les contrôles CLI ont validé 183 points Blu-ray, 123 points d’édition, 40 de fiabilité, 22 de surbrillance et 21 de planification.
- Le contrôle des éléments a identifié un titre décalé dans le modèle standard 16/9. Le correctif `1f19a89` conserve le bord droit prévu à 783 pixels dans la zone sûre. Les 131 contrôles des éléments sont passés après la correction. La comparaison de fidélité a été relancée sur ce modèle uniquement. Le contrôle intégral de fidélité des autres modèles a été interrompu avant la correction.
- Sur `1f19a89`, le scénario DVD renforcé sélectionne aussi la piste SRT depuis la ligne de la vidéo. Un sous-titre commençant à 1 s et finissant à 5 s est présent dans le VOB à trois reprises, avec des écarts de 1 et 3 s par rapport au début du sous-titre. Les chapitres commencent à 2 et 4 s. Le test tolère un écart inférieur à 40 ms.
- La version autonome a ouvert la page du pop-up dans l’éditeur WPF et son exécutable de commande a passé `check-plan`.
- Aucune gravure, aucun essai sur platine physique. L’import d’un PSD composite restitue des pixels. L’import HDMV s’applique aux structures documentées dans le guide. Les parcours personnalisés et les actions de fin de chapitre nécessitent BD-J.
