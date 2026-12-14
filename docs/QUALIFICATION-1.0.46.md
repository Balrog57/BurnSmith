# BurnSmith 1.0.46 — musique et pagination des menus

## Dans l’éditeur

Dans **Pages**, choisir séparément le nombre de chapitres ou épisodes et le nombre de bonus par page. Auto utilise tous les emplacements du modèle. Pour les fonds à cadres fixes, le maximum correspond aux emplacements réels. La grille de texte seul remplace les vignettes par les libellés. Une liste native est utilisée si le modèle la fournit.

Dans **Fond et musique**, sélectionner un fichier puis **Découper et écouter**. Faire glisser les limites sur la forme d’onde ou saisir les valeurs en minutes, secondes et millisecondes. Les flèches haut et bas déplacent la limite d’une milliseconde. Écouter permet de vérifier l’extrait et Tout sélectionner rétablit la piste entière. Appliquer garde le choix dans le projet sans découper la source.

Pour une exception, cocher **Appliquer vidéo/musique à cette page seulement** avant de modifier la page. Pour unifier les pistes, **Appliquer la musique à toutes les pages** reprend la musique de la page courante et conserve les vidéos de fond différentes. Musique active permet de couper la musique sans perdre sa sélection.

La durée de la boucle est en secondes entières. À zéro, elle suit la durée de l’extrait arrondie au-dessus, de 5 à 120 secondes en DVD ou 300 secondes en Blu-ray. Sans répétition, le reste du cycle est silencieux. Le cycle suivant et certains changements de page peuvent relancer la piste. La préécoute de découpe permet de repérer les bornes. L’étape Tester prépare le même mixage que l’export, avec le niveau sonore du disque.

## CLI et vérification

Les commandes de création acceptent par exemple `--music extrait.wav --music-start 0.137 --music-end 1.461 --music-once --music-fade 0 --scenes-per-page 2 --bonus-per-page 1`. Utiliser le point décimal en CLI. La fin est exclusive. Zéro indique la fin du fichier ou, pour la pagination, le nombre automatique de cases.

- `check-pagination` examine l’ordre, la quantité, les liens et la navigation des scènes et des bonus pour six projets par modèle. Dans la bibliothèque de qualification, 169 modèles et variantes représentent 1 014 projets.
- `check-text` mesure les textes éditables en français et anglais. Le dessin intégré aux images reste hors de ce contrôle.
- `check-bd` compare le PCM du signal synthétique de 997 Hz à la source. À 48 kHz, la sélection de 0,137 à 1,461 seconde commence à la trame 6 576 et dure 63 552 trames. Le contrôle décode aussi le M2TS du menu principal BD-J pour confirmer le passage au silence sans répétition.
- Le test de fenêtre utilise Birthday1, deux chapitres par page, un bonus par page et une sélection musicale propre à l’accueil puis appliquée à toutes les pages.

Ces vérifications portent sur les écarts du [comparatif avec Yuhan 5.0](QUALIFICATION-1.0.45.md). Les actions disponibles dépendent du moteur DVD, HDMV ou BD-J. Aucune gravure ni validation sur platine physique.
