# Qualification de la version 1.0.47

## Horodatages des menus DVD et des vidéos UHD

Comparaison avec le commit 004cac4 de la 1.0.46 sur les mêmes fichiers de test. FFprobe lit les PTS des images décodées, sans substitution par les temps estimés. Les VOB de menu sont séparés aux reprises de l’horloge NAV.

| Flux final | PTS absents avant | PTS présents après | Pas à 90 kHz |
| --- | ---: | ---: | ---: |
| UHD 24 i/s, titre HEVC | 1 (image 94) | 96/96 | 3 750 |
| UHD 24000/1001 i/s, menu BD-J | 1 (image 118) | 120/120 | 3 753 ou 3 754 |
| DVD NTSC, trois pages Birthday1 musicales | 50, 56, 57 | 150/150 par page | 3 003 |

- Sur ces flux HEVC, tsMuxeR groupait deux images dans le dernier PES vidéo. BurnSmith fournit une limite de séquence temporaire sur ses fichiers de travail et la retire du M2TS. Les empreintes des flux HEVC et AC-3 extraits avant et après correction sont identiques. La position de l’audio reste inchangée (amorce AC-3 de 480 ticks sur le titre, zéro sur le menu).
- Le DVD utilise un VOB intermédiaire sans les paquets NAV provisoires, un débit vidéo minimal de 800 kbit/s et la génération de PTS avant l’ajout des surbrillances. Les avertissements FFmpeg concernant les horodatages indéfinis disparaissent. Les menus fixes peuvent occuper davantage de place. Leurs pistes AC-3 restent identiques. Les trois pages PAL musicales et les trois pages PAL sur fond animé ont chacune 125 PTS sur 125. Les trois pages NTSC sans musique en ont chacune 240 sur 240.
- L’export HDMV prenait les dimensions des images normales et sélectionnées en ignorant celles propres à l’appui. Le projet UHD Birthday1 avec musique termine désormais avec deux pages vidéo de 120 images horodatées chacune et deux sous-clips graphiques.

## Reproduction et limites

Avec FFmpeg et FFprobe dans le PATH, le modèle Birthday1 et les outils de création disponibles, lancer `python tests/check_menu_timing.py chemin/vers/BurnSmith.Cli.exe`. Le script génère les témoins, crée les dossiers UHD BD-J et DVD NTSC et PAL, contrôle les PTS, la cadence et les empreintes des entrées puis supprime les fichiers temporaires.

Les contrôles complémentaires utilisent des témoins de travail, sans gravure ni essai sur platine.

- `tests/check_uhd.py` exige maintenant tous les PTS. Copie et réencodage de 24 images Dolby Vision 7 et de 36 images HDR10+ avec vérification des métadonnées extraites dans l’ordre, des pixels en copie et des pistes TrueHD et DTS-HD MA. Écart audio relatif maximal mesuré de 0,5 ms.
- `tests/check_dv_trim.py` avec dovi_tool 2.3.4 contrôle la coupe de 0,5 à 3,5 secondes, la séquence RPU et les données et la phase des 94 paquets AC-3. Le cas 328 RPU pour 333 images est refusé avec et sans coupe, sortie précédente intacte.
- Les tests unitaires couvrent la restauration du TS de travail après succès ou échec du multiplexage et la création d’un dessin distinct à l’appui du bouton. La qualification concerne les fichiers produits par la CLI et le moteur partagé. Elle ne constitue pas un nouvel examen visuel de tous les modèles.
