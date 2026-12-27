# Création de disques dans BurnSmith

## 1. Fiabilité des disques

- Sur DVD, un sous-titre à cheval sur un chapitre est réaffiché à l’entrée du chapitre s’il reste plus d’une demi-seconde à lire.
- Lors du réencodage, BurnSmith demande une image clé aux repères de chapitre. En copie directe, la précision dépend des images clés de la source.
- Le contrôle des TS et M2TS recherche les changements temporaires de définition et de cadence. Il peut prendre du temps sur un long métrage.
- Si la vidéo NVENC dépasse le budget de plus de 1 %, BurnSmith peut relancer deux fois l’encodage à débit réduit, puis passer au processeur.
- Dans le menu **…** d’une vidéo, choisissez **Appliquer des réglages à plusieurs vidéos…** pour copier le volume, les effets ou les coupes. Une coupe trop longue pour une seule cible annule toute la modification.
- **Fusionner avec la vidéo suivante…** crée un nouveau fichier et remplace les deux lignes du projet après confirmation. Les originaux restent intacts. Retirez les pistes externes avant la fusion. L’assemblage vérifie la compatibilité des pistes et les raccords avant de valider le fichier. Un raccord incompatible peut être refusé.

## 2. Menus

Dans **+ Ajouter**, utilisez **Importer les calques PSD…**, puis sélectionnez une image déverrouillée. **Transformer l’image en bouton** permet de lui affecter une action. **Remplacer l’image dans son cadre…** conserve son emplacement. **Groupe et couleur de sélection…** règle la surbrillance du groupe.

Les PSD classiques RVB 8 bits sont lus en mode brut, RLE, ZIP et ZIP avec prédiction. **Importer le rendu composite PSD…** conserve l’aspect enregistré dans l’image composite du document. C’est utile pour les effets, les vecteurs et les modes de fusion. Le résultat est une seule image. Pour modifier les calques individuellement, importez leurs pixels avec **Importer les calques PSD…**.

Pour reprendre un menu HDMV non chiffré, choisissez le dossier `BDMV/STREAM`. Vérifiez les cibles après import. **Importer un menu HDMV…** extrait une image fixe et les boutons reconnus. **Importer un menu HDMV animé…** conserve les clips M2TS locaux comme fonds vidéo de chaque page. Prévoyez la place pour ces copies. Ces commandes lisent les compositions à une page avec flux graphique séparé. Elles ne reconstituent pas les scripts complexes, les transitions interactives ou les applications Java.

Pour reprendre aussi les titres, déposez le dossier du disque dans la fenêtre principale et cochez l’introduction dans la liste. Elle est reconnue lorsque le premier objet de navigation lance directement la playlist 00098. Les fonds de menu HDMV créés par BurnSmith sont exclus de la liste des films.

Dans **Structure, pop-up et BD-J**, activez le pop-up et saisissez jusqu’à huit boutons. Par exemple, `Film=resume;Scène=chapter:2;VF=audio:1;Sans ST=sub:0;Accueil=menu`. Vérifiez que la piste 1 est bien la VF sur chaque titre concerné. Le libellé est libre.

## 3. Lecture et navigation

Sélectionnez un bouton déverrouillé et ouvrez **Lecture du bouton…**. Les trois champs sont la séquence, la piste audio et la piste de sous-titres. Le tiret conserve le réglage par défaut. Les numéros commencent à 1. La valeur 0 coupe les sous-titres.

- `-;2;0` utilise la destination du bouton avec la piste audio 2 et sans sous-titres sur Blu-ray.
- `1:2,3,2:1;1;0` lance le chapitre 2 du titre 1, le titre 3 entier, puis le chapitre 1 du titre 2. La séquence BD-J réutilise les vidéos du projet.
- **Actions de fin de chapitre…** accepte par exemple `1:2=menu,1:4=repeat,2:3=stop`. Les actions possibles sont `menu`, `repeat`, `next` et `stop`. Saisissez `-` pour effacer les règles.

Les séquences et les actions de fin de chapitre exigent BD-J. Testez le retour au dernier bouton et les transitions sur la platine cible. La précision des transitions dépend du lecteur.

## 4. Musique, image et sous-titres

- Pour une chanson entière, réglez la durée de boucle sur 0. La limite est de 13 h sur Blu-ray et de 120 s par page sur DVD. Contrôlez la place disponible avant une longue boucle vidéo.
- La conversion HDR vers SDR tient compte du MaxCLL quand la source le fournit. Vérifiez visuellement les hautes lumières.
- Ajoutez plusieurs images dans la fenêtre principale, indiquez la durée et la transition, puis saisissez par exemple `in,1,16,out` dans **Mouvements par photo**. En ligne de commande, l’option `--motion in,1,16,out` applique un zoom avant, deux panoramiques puis un zoom arrière. Les directions vont de 1 à 16. Utilisez `none` pour une image fixe.
- **Positionner et corriger un SRT…** permet de modifier le texte, les horaires et la position de chaque réplique. La correction des intervalles est facultative. L’export crée une piste graphique SUP/PGS en 1920 × 1080 et préserve le SRT.
- Les images des pages BD-J sont écrites progressivement. Le bandeau est rendu en 224 pixels de large et le cache de prévisualisation garde au plus quatre pages. Le cache des images sources est limité à 256 entrées et à un budget estimé de 128 Mio. Consultez les [mesures de la version 1.0.48](QUALIFICATION-1.0.48.md).

## Reproduire les essais

Depuis la racine du dépôt sous PowerShell 7, avec FFmpeg et FFprobe accessibles dans le PATH, exécutez les commandes suivantes.

```powershell
dotnet build BurnSmith.slnx -c Release
./tests/Authoring.ps1
```

Le script crée ses propres médias temporaires, produit des dossiers HDMV, BD-J et DVD, contrôle les vignettes et les horodatages des sous-titres DVD, puis lance les tests avec les cas multimédias activés. Il affiche le dossier des exports à conserver ou supprimer après inspection.

Pour les scénarios d’interface, lancez `./tests/AuthoringUi.ps1 -Media "dossier des exports"` sur une session Windows interactive. Utilisez un dossier d’essai neuf à chaque fois. Ajoutez `-Nvenc` sur une carte NVIDIA compatible pour exercer le dépassement de débit. Les fenêtres apparaissent pendant les essais. Laissez le pilote agir sur les dialogues. Le script ne lance aucune gravure.
