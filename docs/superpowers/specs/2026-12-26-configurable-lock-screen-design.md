# Conception — contenu personnalisable de l’écran de blocage

## Intention

Permettre à chaque personne de choisir librement ce que LockScreen affiche pendant le blocage :
fond noir, message, image ou GIF animé, seuls ou combinés. Cela donne un signe visuel de blocage
sans mettre l’ordinateur ni les logiciels en veille.

## Comportement retenu

- Dans « Réglages », proposer indépendamment :
  - fond noir activé/désactivé ;
  - visibilité du message activée/désactivée et texte éditable (défaut : « Écran verrouillé »). Le champ texte reste éditable même si le message est caché, pour permettre de le préparer à l’avance ;
  - sélection ou retrait d’un média local (PNG/JPEG ou GIF animé).
- Les trois éléments se combinent librement. Si tous sont désactivés/absents, n’afficher aucune
  fenêtre. Le fond est noir lorsqu’il est activé, sinon transparent ; le média est centré et
  conservé dans son ratio ; le message est affiché par-dessus.
- En `LockState.Blocked`, ouvrir un voile borderless topmost par écran actuellement connecté.
  À toute sortie de `Blocked`, fermer immédiatement tous les voiles. Aucun appel de veille,
  verrouillage système ou extinction physique de l’écran.
- Les fichiers sont choisis localement par l’utilisateur ; aucun GIF ou extrait Jurassic Park
  n’est fourni/téléchargé par LockScreen. Un GIF choisi par l’utilisateur peut être son animation
  de style Jurassic Park.
- Un chemin média devenu invalide ne doit pas faire échouer le blocage : afficher les autres
  éléments configurés et signaler l’image indisponible dans les réglages.
- Les préférences sont désactivées par défaut (message conservé comme texte de départ, mais
  caché) pour ne pas modifier le comportement actuel.
- Les écrans détectés sont pris en instantané au début du blocage ; leur branchement/débranchement
  est réévalué au prochain cycle.

## Approches

1. **Voiles Avalonia pilotés par l’état Core — retenue.** Permet de combiner les choix sans
   dépendre des commandes d’alimentation du système.
2. **Demander au système d’éteindre ou de verrouiller l’affichage — écartée.** Peut modifier la
   session et interrompre les logiciels, précisément ce que l’utilisateur veut éviter.
3. **GIF intégré imitant une scène ou l’interface du film — écartée.** L’utilisateur choisit son
   propre média ; le logiciel n’embarque pas l’animation Jurassic Park.

## Portée et contraintes

- Le Core conserve uniquement les préférences persistées ; rendu et sélection de fichiers restent
  dans `LockScreen.App`.
- PNG/JPEG sont affichés comme images statiques ; GIF est lu en boucle via `Avalonia.Labs.Gif`.
- Aucun réseau, aucun téléchargement de média, aucune copie dans le dépôt.
- La fermeture normale ferme explicitement les fenêtres. L’arrêt forcé les fait disparaître avec
  le processus ; aucun callback applicatif n’est promis. La libération du hook reste inchangée.
- Aucun changement ni exécution produit sur l’hôte ; validation produit dans les VM uniquement.
