# Disques et collection

## Créer un disque

Dans la fenêtre principale, choisissez les titres, le menu et la sortie. Les nouveaux projets adaptent la taille au support. Le précontrôle détaille les pistes, la raison d’une conversion et une durée indicative. Le temps réel dépend du processeur, des disques et du cache. Pour bloquer les conversions, décochez **Autoriser les conversions indiquées au précontrôle** dans les paramètres avancés. En ligne de commande, utilisez `--quality source --preflight` pour examiner le projet.

La copie d’une source Dolby Vision 8.1 entière compatible UHD garde la base HDR10. BurnSmith produit une couche auxiliaire neutre en profil 7 MEL. Il contrôle le nombre de RPU, les horodatages des images clés et les RPU après multiplexage. Un manque de métadonnées bloque la copie. Si la définition impose un réencodage, le moteur sait tenir compte des bandes ajoutées à une image de même largeur sans rotation ni effet. Les bandes déjà intégrées à une image compatible restent intactes.

Sur Blu-ray, les forcés placés après les sous-titres complets suivent la langue audio lorsque les sous-titres sont désactivés. Le moteur vérifie les événements au moment de la préparation. Une piste forcée entièrement transparente ou vide reste sans association automatique pour cet épisode. Une piste complète sélectionnée prend la priorité.

## Personnaliser le menu

Les modèles Horizon cuivre, Première, Minuit électrique et Festival utilisent la même typographie sur les pages du menu. Les boutons sont transparents. Ouvrez **Fond et musique** pour la bibliothèque de fonds, puis **Textes et boutons** pour les styles et images. Le réglage de luminosité UHD propose une simulation. À 400, les valeurs des ressources restent inchangées. Ce réglage ne calibre pas l’écran.

## Reprendre une ISO

Ouvrez **Disques et collection**, puis **Simuler ou modifier un menu BD-J**. La fenêtre lit le menu BurnSmith de l’ISO, les pages et les surbrillances du JAR. La télécommande simule les choix et les fins de titres. La lecture décode la vidéo, le son et les sous-titres PGS depuis les segments UDF de l’image, sans extraction intégrale. Utilisez la barre de temps, **Pause / reprise** et **Top Menu**. Les pages pop-up restent accessibles sur les disques qui les proposent. La simulation prend en charge les playlists à un clip. Elle ne reproduit pas toutes les animations ou commandes Java personnalisées.

Sélectionnez un bouton avec les flèches. **Souligner** remplace son état sélectionné par un trait doré. Vous pouvez aussi exporter les ressources, puis remplacer une page ou une surbrillance en conservant format et dimensions. Le texte des pages est intégré à leur image. Le champ de titre corrige les métadonnées anglaises de repli du disque. Double-cliquez sur un bouton ou sélectionnez-le avec les flèches puis ouvrez **Modifier le bouton**. Vous pouvez ajuster la position et la taille, saisir un libellé et sa couleur, choisir une action du disque et régler les quatre directions. Laissez le libellé vide pour conserver son apparence. Un nouveau texte utilise une police de remplacement et un soulignement. La zone masquée sur une image aplatie est reconstruite par interpolation. Vérifiez le résultat avec **Appliquer à l’aperçu** et utilisez **Annuler** si nécessaire. Les modifications restent en mémoire jusqu’à la création d’une nouvelle ISO.

Prévoyez l’espace pour déployer le contenu dans le dossier temporaire et créer la nouvelle ISO. Les images 3D SSIF sont exclues. BurnSmith régénère le JAR, le signe et compare les empreintes des fichiers STREAM avant publication. Le fichier de destination doit être nouveau.

## Contrôler

- **Rapide** vérifie la structure, les titres XML présents, la signature et la navigation BD-J lorsqu’elles existent.
- **Approfondi** ajoute la lecture des fichiers, la recherche de dommages et le décodage des clips courts.
- **Intégral** ajoute le décodage FFmpeg et les empreintes des pistes démultiplexées. Les empreintes servent à comparer deux fabrications. Sans référence, elles ne prouvent pas la fidélité à la source.

En ligne de commande, utilisez `BurnSmith.Cli.exe quality film.iso`, puis ajoutez `--deep` ou `--full`. Les contrôles spécifiques de conservation Dolby Vision s’exécutent pendant la fabrication.

## Organiser une collection

**Ajouter un dossier de films ou de séries** analyse les fichiers placés à la racine du dossier choisi. Le nom S01E07 regroupe les épisodes par saison. Deux versions du même épisode sont signalées. Les fichiers sources restent en place. Chaque titre reçoit les dossiers `1.iso`, `2.a imprimer` et `3.travail`. Le dossier d’impression reste vide.

Le préréglage VFF et VO anglaise se fie aux langues et intitulés déclarés. Vérifiez les pistes ambiguës ou non étiquetées. La file enregistre sa progression après chaque disque. Seule une ISO BurnSmith reconnue par son empreinte dans l’historique de la collection peut être remplacée après validation. La galerie lit les menus des ISO présentes dans les dossiers `1.iso`. L’arrêt du PC reste facultatif.
