# Compatibilité des disques BurnSmith

Les résultats concernent les supports, lecteurs et parcours indiqués. Les essais sur ISO vérifient le décodage ou la navigation dans le lecteur logiciel indiqué. La relecture ImgBurn vérifie que le support correspond à l’image.

[Qualification logicielle de la 1.0.44 et essais restant à faire](QUALIFICATION-1.0.44.md)

## Essais sur platine

| Référence | Version | Support et lecteur | Image et menu | Résultat observé |
| --- | --- | --- | --- | --- |
| DVD de série avec bonus | Non précisée | DVD-R, platine de salon dont le modèle n’est pas précisé | DVD-Video, menu animé | Menus, touches Menu/Titre/Pop-up, deux langues et quatre sous-titres. |
| *Bright* | Non précisée | BD-RE, Panasonic | Blu-ray 1080p SDR, BD-J | Lecture et chapitres. |
| Lot *Bright*, *Axel F*, *Cobra Kai* S1–S6 et *The Originals* S5 | Non précisée | Panasonic 820 et 9000 | Dix images de référence | Menus validés pour le lot. Le détail par image et par modèle reste à consigner. |
| Mire Blu-ray HD, BD-J | Non précisée | BD-RE, Panasonic, 55 040 secteurs relus | 1080p, menu animé | Pop-up et reprise pendant la lecture. |
| Mire Blu-ray HD, HDMV | Non précisée | BD-RE, Panasonic, 57 056 secteurs relus | 1080p SDR, menu HDMV | Disque et menu lisibles. |
| Mire UHD HDR10 | Non précisée | BD-RE, Panasonic, 8 608 secteurs relus | UHD sans menu | Démarrage et lecture HDR de la mire de neuf secondes. |
| Mire UHD HDR10 HDMV | Non précisée | BD-RE, Panasonic, 11 968 secteurs relus | Menu SDR, film HDR10 | Menu visible et passage au HDR au lancement du film. |
| Mire UHD HDR10 BD-J | Validation intégrée à la 1.0.35 | BD-RE, Panasonic, 8 800 secteurs relus | BD-J profil 6 avec navigation BurnSmith | Démarrage du menu en SDR, lecture HDR et retour automatique au menu en SDR. Des variantes antérieures restaient bloquées au démarrage. |
| Lot UHD HDR10 BD25 avec pop-up | Non précisée | BD-RE gravé à 2×, Panasonic, 13 952 secteurs relus | Fond animé, deux pistes audio, un sous-titre | Ouverture du pop-up en HDR, reprise et retour au menu. |
| Mire Dolby Vision et Atmos | Non précisée | BD-RE gravé à 2×, Panasonic, 44 192 secteurs relus | Dolby Vision 8.1 converti en 7 MEL, TrueHD Atmos | Affichage Dolby Vision et effets audio observés. Flux TrueHD Atmos identifié avec FFprobe. |
| Extrait *Blade Runner 2049* | Non précisée | BD-RE gravé à 2×, Panasonic 9000, Denon 3800, LG OLED C2 et C5, 76 384 secteurs relus | Dolby Vision 7 MEL, BD-J, VO TrueHD Atmos 7.1 et VF DTS-HD MA 5.1 | Les deux flux audio ont été validés en passant par le pop-up. |

## Essais sur ISO

| Version et logiciel | Sortie testée | Résultat observé |
| --- | --- | --- |
| 1.0.36, VLC | UHD HDR10 et Dolby Vision avec BD-J | Lecture des deux ISO. Pop-up ouvert avec une touche de remplacement. Sous-titres du film et du bonus activés puis désactivés en HDR10. Changement TrueHD Atmos vers DTS-HD MA avec sortie PCM stéréo audible dans les deux cas. |
| 1.0.36, PowerDVD 24 | UHD HDR10 et Dolby Vision, témoins 1080p HDMV et BD-J | UHD refusé comme format non pris en charge. Écran noir sur les deux témoins 1080p. |
| Candidat du 19 novembre, VLC 3.0.24 | DVD PAL et NTSC, Blu-ray 1080p HDMV et BD-J, UHD HDR10 BD-J | « Tout lire » enchaîne les épisodes et retourne au menu. Bonus accessible séparément et repli audio japonais contrôlé. |
| Candidat du 19 novembre, VLC et FFprobe | UHD HDR10+ sans menu | Démarrage et décodage dans VLC. Métadonnées dynamiques détectées dans le flux. |
| 1.0.37, inspection des flux | Dolby Digital Plus autonome à 48 kHz | Copie vérifiée avec les outils du moteur. Lecture sur platine à qualifier. |

## Qualification Blu-ray et UHD du 10 décembre 2026

La version de travail intégrée à BurnSmith 1.0.42 a produit 16 ISO courtes qui passent `check-disc`. Les mesures portent sur les clips relus dans ces images UDF. Sept ISO archivées ont aussi été échantillonnées. Les contrôles comparent les paquets audio compressés par SHA-256, les données vidéo HEVC des deux couches, les RPU Dolby Vision, les horodatages et les entrées HDR10+ par image. Cette campagne couvre le contrôle logiciel sur PC.

| Format | Cas vérifié | Résultat dans l’ISO |
| --- | --- | --- |
| Blu-ray HD, DTS-HD Master Audio | *Princesse Mononoké*, 1080p | Deux pistes DTS-HD MA conservées, 773 paquets identiques par piste. |
| UHD HDR10 | *Tenet*, copie directe | Données vidéo HEVC identiques, piste DTS-HD MA conservée. |
| UHD HDR10+ | *1917* | 388 entrées HDR10+ identiques en copie directe. Les 168 entrées correspondant à la coupe de 7 s sont conservées après encodage. Une mire de 36 images produit 37 images en conversion, avec répétition de la dernière métadonnée. |
| Dolby Vision 7 FEL, copie directe | *Né un 4 juillet* et *À toute épreuve* | Données vidéo des deux couches et RPU identiques, avec les mêmes horodatages sur les PID `0x1011` et `0x1015`. |
| Dolby Vision 7 MEL | *Joker : Folie à deux* en copie et *Blade Runner 2049* en conversion | Copie des données vidéo et RPU à l’identique sur *Joker*. Après conversion de l’extrait Dolby Vision 8.1 de 7 s, *Blade Runner 2049* comporte 168 images par couche et 168 RPU. |
| Dolby TrueHD Atmos 7.1 | *1917* et *Blade Runner 2049* | 19 194 paquets TrueHD identiques sur *1917*. Sur la coupe de *Blade Runner 2049*, l’Atmos et le DTS-HD MA occupent deux PID distincts et les paquets retenus correspondent à la source. Le flux AC-3 compagnon partage le PID du TrueHD. |
| Dolby Digital Plus Atmos | *Bright* | 460 paquets VO E-AC-3 identiques après conversion de la vidéo en H.264. La piste reste indépendante. La lecture de cette forme sur platine reste à qualifier. |
| Menu natif HDMV | Menu animé, WAV d’origine et pop-up | Boucle de 5 s avec AC-3 stéréo à 48 kHz. VLC a lancé la boucle trois fois. Libbluray a ouvert le pop-up pendant le titre, fermé le bandeau avec « Reprendre » et exécuté « Menu principal ». |

Pour un flux Dolby Vision 8.1 à couche unique, la conservation de la seule base HDR10 vérifiée retire les RPU. Depuis la 1.0.44, ce traitement est classé comme conversion et nécessite un accord explicite. La copie d’*Avatar* garde aussi ses 370 entrées HDR10+ et écarte les RPU. Sur la conversion de ce même extrait, BurnSmith privilégie le Dolby Vision 7 MEL et le HDR10+ disparaît. Pour un extrait plus long de *Blade Runner 2049*, BurnSmith a signalé 328 RPU pour 333 images à traiter et produit un disque HDR10. `check-disc` valide aussi ce disque. Le journal de fabrication et les métadonnées relues restent nécessaires pour connaître le format livré.

### Références techniques

- **Blu-ray Disc Association.** La Partie 3 couvre le format audiovisuel, la Partie 2 le système de fichiers UDF. L’index UHD indique la Partie 3 v3.2. Les documents de spécification et de test complets sont disponibles sous licence. [Blu-ray HD](https://blu-raydisc.info/format-spec/rom2-spec.php) · [UHD Blu-ray ROM4](https://blu-raydisc.info/format-spec/rom4-spec.php) · [Programme de vérification](https://blu-raydisc.info/format-spec/testing-information.php)
- **HDR.** Dolby décrit le profil 7 Blu-ray et la base HDR10 du profil 8.1. SMPTE définit les métadonnées dynamiques HDR10+. [Profils Dolby Vision](https://ott.dolby.com/OnDelKits/Dolby_Vision_Online_Delivery_Kit/v1/Documentation/Specs/Visio_Profiles/help_files/topics/c_dovi_profiles_public.html) · [SMPTE ST 2094-40](https://pub.smpte.org/pub/st2094-40/st2094-40-2020.pdf) · [Livre blanc HDR10+](https://hdr10plus.org/wp-content/uploads/2023/11/HDR10_WhitePaper.pdf)
- **Audio HD.** Dolby décrit le transport Atmos dans TrueHD et Dolby Digital Plus. ETSI décrit le noyau DTS, l’extension sans perte XLL et la syntaxe AC-3/E-AC-3. [Dolby Atmos pour le cinéma maison](https://professional.dolby.com/siteassets/tv/home/dolby-atmos/dolby-atmos-for-home-theater.pdf#page=14) · [ETSI TS 102 114 – DTS](https://www.etsi.org/deliver/etsi_ts/102100_102199/102114/01.06.01_60/ts_102114v010601p.pdf) · [ETSI TS 102 366 – Dolby Digital Plus](https://www.etsi.org/deliver/etsi_ts/102300_102399/102366/01.04.01_60/ts_102366v010401p.pdf)

Le build de travail du 22 novembre a également produit deux ISO BD-J numérotées pour une saison synthétique. Le même jour, le journal libbluray d’une autre fabrication ouverte en dossier dans VLC a confirmé le démarrage automatique après une seconde, le passage du premier titre au deuxième et le retour au menu après le deuxième. Ces essais de développement ne comprennent aucune nouvelle gravure.

La reprise de lecture BD-J a été essayée sur un dossier Blu-ray avec deux processus VLC distincts et un dossier de stockage propre à l’essai. À la deuxième ouverture, le journal libbluray a confirmé le saut à 9,002 secondes. La reprise sur platine reste à vérifier.

## Revalidation du 11 décembre 2026 avec BurnSmith 1.0.43

Le parcours a été rejoué dans la fenêtre Windows. Un projet HDMV modifié puis enregistré a conservé ses fichiers source et ses réglages de vidéo, de musique et de pop-up. Le projet rouvert a retrouvé le sous-menu ajouté. Sur l’ISO HDMV refabriquée avec le WAV d’origine, le son du menu correspond à la mire WAV à 440 Hz, cinq images distinctes confirment l’animation et libbluray confirme trois passages de la boucle, l’ouverture du pop-up, sa fermeture pendant la lecture et le retour au menu. Une ISO DVD PAL animée a aussi passé le contrôle de structure.

La relecture des ISO Blu-ray et UHD produites avec les pistes sélectionnées a confirmé les deux couches HEVC et les RPU de 209 images en Dolby Vision 7 FEL, 388 entrées HDR10+ et 19 194 paquets TrueHD Atmos identiques, deux pistes DTS-HD MA de 773 paquets chacune et 460 paquets Dolby Digital Plus Atmos identiques. Les fichiers d’entrée utilisés dans ces essais gardent leurs SHA-256. Ces résultats portent sur l’authoring et la lecture logicielle.

Restent à qualifier sur matériel (BD-RE / platine de salon) :
- la reprise de lecture BD-J entre sessions (stockage persistant du lecteur) ;
- le rendu du fondu de page BD-J ;
- le pop-up HDMV natif et le fond animé HDMV ;
- la calibration HDR des graphismes/sous-titres (203 nits ITU-R BT.2408) sur téléviseur HDR ;
- le rendu HDR10+, le Dolby Vision profil 7 natif copié, le Dolby Digital Plus autonome, les lectures longues, la sortie AVCHD sur clé USB/carte SD, et d'autres appareils que les Panasonic documentés.

Les essais détaillés et les variantes écartées figurent dans le [plan de production](PLAN-PRODUCTION.md#historique-des-essais-matériels).

### Qualification isolée de la coupe Dolby Vision

Le test synthétique `python tests/check_dv_trim.py` utilise le binaire CLI Release local, FFmpeg et les outils du dépôt. Il crée son propre dossier sous `obj`. La mesure du 13 décembre 2026 a utilisé **dovi_tool 2.3.4**. Le cas historique cité plus haut n’a pas été relu sur le film d’origine.

La source TS comporte 333 images à 24 i/s. Neuf bandes de luminance codent le numéro de chaque image et le champ MaxCLL de sa RPU contient 1 000 plus ce numéro. Pour la coupe de 0,5 s incluse à 3,5 s exclue, le commit `454fa9f` produisait 72 images numérotées de 24 à 95 avec les RPU de 12 à 83. La recherche temporelle sautait au groupe d’images suivant. Compter les RPU et vérifier la structure du disque ne suffisait donc pas.

Après correction, le décodage du M2TS final donne les images **12 à 83** sur la base 3840 × 2160 et les identifiants **12 à 83** sur la couche Dolby Vision 7 MEL. Les 72 blocs `vdr_dm_data` correspondent dans l’ordre à ceux de la source. La conversion de profil modifie les en-têtes et les CRC. Chaque couche dure 3 s à 24 i/s. La coupe précise peut prendre plus de temps en fin de film car le décodeur parcourt la vidéo depuis son début.

Avec cinq RPU retirées, la création est refusée pour 328 RPU et 333 images, avec ou sans coupe. Une lacune dans la source peut décaler les données des images suivantes. Le dossier final est remplacé seulement après fabrication et contrôle du flux UHD dynamique. Les douze fichiers de la sortie précédente ont conservé leurs empreintes après les deux refus. Ce test sans audio ne qualifie ni la synchronisation sonore après coupe, ni une platine physique, ni une interruption pendant le renommage des dossiers.

### Coupe sonore UHD du 14 décembre 2026

Le test de coupe ci-dessus inclut désormais une piste AC-3 stéréo synthétique. Il vérifie les empreintes des 94 paquets copiés et leur position par rapport aux images, ainsi que les 72 PTS de chaque couche. Avec la mire sonore numérotée, l’interface et la CLI produisent le même M2TS. L’avance de 320 échantillons est corrigée et la corrélation donne zéro échantillon d’écart sur les 72 repères à 48 kHz. L’image source 81 dispose de son PTS propre sur les deux couches. Les paquets AC-3 entiers durent toujours 3,008 s pour 3 s de vidéo. Cette vérification porte sur une coupe simple à 24 i/s avec piste intégrée. Le réencodage de cette coupe Dolby Vision nécessite une copie temporaire de la vidéo de base.
