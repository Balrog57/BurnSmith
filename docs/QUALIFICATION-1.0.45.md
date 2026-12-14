# Qualification des menus de BurnSmith 1.0.45

## Comparaison sous Windows

Avec une vidéo synthétique H.264 et AC-3 de quatre secondes, ouverture du sélecteur de Yuhan Blu-ray DVD Creator 5.0 et inspection de ses quatre onglets. Dans BurnSmith, le parcours est réparti entre la création du projet et cinq étapes dans Menu du disque.

| Yuhan | Où vérifier dans BurnSmith | Limites de la comparaison |
|---|---|---|
| Basic | Modèle ou mode sans menu, pages, chapitres, démarrage et bonus du projet | Le nombre de vignettes dépend du modèle. |
| Advanced | Textes et boutons, survol, navigation, réglages, pop-up | Les actions et les styles disponibles dépendent du moteur de menu. |
| Background | Fond et musique, image ou vidéo, durée et pages concernées | Les dimensions et le cadrage dépendent du modèle. |
| Music | Volume, départ, répétition et fondus indépendants | Réglage en secondes, sans forme d’onde ni point de fin indépendant à la milliseconde. La musique peut redémarrer au cycle suivant du menu. |
| Preview | Tester avec la télécommande virtuelle | Le simulateur ne vérifie pas une platine physique. |

## Contrôles à reproduire

- Exécuter `BurnSmith.Cli check-text` avec les bibliothèques installées. Le contrôle utilise les polices WPF et mesure les textes éditables des pages, des états de sélection et du pop-up en français et anglais. Il inclut les modèles personnels. `--only Birthday1` restreint la sélection aux noms contenant Birthday1.
- Sur le catalogue de cette machine, le premier passage a mesuré 71 852 textes sur 169 modèles avec quatre projets types (film et série, avec et sans bonus). Les variantes de format sont comptées séparément. Le sélecteur filtre ensuite selon le projet. Un texte intégré au dessin d’une image échappe à cette mesure.
- Exécuter `BurnSmith.Cli check-templates` puis `BurnSmith.Cli check-templates --french`. Examiner aussi les avertissements de chevauchement même si le code retour est nul. Comparer les modèles convertis avec `check-fidelity`.
- Dans Birthday1, passer de l’accueil aux réglages puis au pop-up. Vérifier la position de Réglages, l’absence de cadre vide sous la liste audio, le libellé Menu principal en entier et la mise à jour des avertissements. Vérifier les zones de sélection de Cloudy Ocean Night et Infinite Universe.
- `check-elements` sauvegarde son modèle dans un répertoire temporaire indépendant de la galerie. `check-highlights` contrôle les sélections. `check-bd` teste notamment une piste sonore de deux secondes dans un menu de cinq secondes, avec et sans répétition.
- Pour chaque projet réel, contrôler les titres personnalisés et les images dans Tester avant export. Les scénarios automatisés ne couvrent ni toutes les combinaisons de médias et de polices ni la lecture sur disque gravé.
