# LockScreen

**Français** · [English](README.en.md)

LockScreen bloque temporairement les entrées clavier et souris tout en laissant l’écran visible. Il peut aussi prendre des photos de certaines tentatives de déverrouillage si l’option correspondante est activée.

> **Important :** LockScreen n’est pas un dispositif de sécurité et ne verrouille pas la session du système d’exploitation. Ne l’utilisez pas pour protéger des données.

## Première configuration

Au premier lancement, l’assistant **Bienvenue dans LockScreen** s’ouvre automatiquement. Le blocage ne peut pas démarrer tant que la configuration n’est pas terminée.

![Assistant de première configuration](docs/assets/readme/first-run-assistant-fr.png)

*Capture réelle sous Windows 11. L’aperçu caméra est masqué sur l’image pour protéger la vie privée ; l’interface de l’application est actuellement en français.*

### 1. Autoriser les permissions

- **macOS :** cliquez sur **Ouvrir les réglages système**, autorisez LockScreen dans **Accessibilité** et **Surveillance de l’entrée** (*Input Monitoring*), revenez à l’assistant puis cliquez sur **Revérifier**. La capture des touches ne commence qu’une fois les permissions et le hook confirmés.
- **Windows :** l’application vérifie et démarre son écoute ; aucun écran de permission de ce type n’est requis par LockScreen.
- **Linux :** le blocage n’est pas disponible actuellement ; l’assistant ne peut pas capturer les touches.

Si l’état reste refusé ou inconnu sur macOS, vérifiez que les deux autorisations sont accordées à LockScreen, puis cliquez de nouveau sur **Revérifier**.

### 2. Vérifier la caméra

L’assistant affiche un aperçu si une caméra est disponible. L’absence de caméra est un avertissement, pas un blocage de la configuration : vous pouvez continuer, mais les photos ne pourront pas être prises tant qu’aucune caméra utilisable n’est disponible.

### 3. Créer la combinaison de déverrouillage

Maintenez au moins **deux modificateurs distincts** — par exemple Maj, Ctrl, Alt ou Super — puis appuyez sur une touche. Relâchez-les et rejouez exactement la même combinaison pour la confirmer. Si les deux saisies diffèrent, recommencez. **Échap** annule la capture en cours.

Choisissez une combinaison que vous pourrez refaire pendant le blocage et qui ne déclenche pas une action système gênante.

### 4. Créer le code de déverrouillage

Tapez **4 à 32 touches** de la rangée principale du clavier, puis appuyez sur **Entrée**. Rejouez le même code et appuyez de nouveau sur Entrée pour confirmer. Les modificateurs et les touches hors de cette rangée ne sont pas acceptés. **Échap** efface la saisie en cours.

L’assistant n’affiche pas les touches du code : il indique seulement le nombre de touches capturées. Mémorisez-le avant de continuer.

### 5. Terminer

**Terminer la configuration** devient disponible après la confirmation de la combinaison et du code. Cliquez dessus pour enregistrer. L’application passe alors à l’état libre et son menu devient utilisable.

## Verrouiller et déverrouiller

- **Depuis le menu LockScreen :** choisissez **Verrouiller**. Un compte à rebours de 3 secondes précède le blocage ; **Annuler le compte à rebours** permet de l’interrompre.
- **Avec le raccourci :** le raccourci initial est **Maj + Ctrl + Alt + L**. Il peut être changé dans les réglages.
- Au terme du compte à rebours, LockScreen attend que toutes les touches maintenues soient relâchées avant de bloquer.
- Pour déverrouiller, rejouez la combinaison configurée, ou saisissez le code puis appuyez sur Entrée. La saisie ne s’affiche pas à l’écran. Un code incorrect ne déverrouille pas l’application.
- Le blocage n’a pas de durée maximale.
- Sous Windows, verrouillez la session avec **Windows + L** ; après authentification et retour dans la session, LockScreen libère automatiquement les entrées. **Ctrl + Alt + Suppr** ouvre l’écran de sécurité : choisissez **Verrouiller** pour obtenir le même effet.
- Sur macOS, verrouillez l’écran depuis le menu Apple ou avec **Ctrl + Cmd + Q** ; après déverrouillage et retour à la session, LockScreen libère automatiquement les entrées. Le code et la combinaison LockScreen restent des moyens de déverrouillage direct.

Le menu de l’icône affiche l’état courant et propose **Assistant…**, **Verrouiller**, **Annuler le compte à rebours**, **Réglages…** et **Quitter**. L’annulation n’est disponible que pendant le compte à rebours.

## Tous les réglages

Ouvrez **Réglages…** depuis le menu de l’icône LockScreen dans la zone de notification. La fenêtre peut nécessiter un défilement pour afficher ses dernières options.

| Réglage | Valeur initiale |
|---|---|
| Raccourci | Maj + Ctrl + Alt + L |
| Caméra | Par défaut |
| Photos des tentatives | Activées |
| Fond noir | Désactivé |
| Message | Masqué ; texte « Écran verrouillé » |
| Média | Aucun |
| Lancement au démarrage | Indisponible |
| Code et combinaison | À définir dans l’assistant |

### Raccourci de verrouillage

Affiche le raccourci courant (par défaut **Maj + Ctrl + Alt + L**). Cliquez sur **Changer le raccourci…**, maintenez au moins deux modificateurs puis appuyez sur une touche. **Échap** annule la capture. Cliquez sur **Enregistrer** pour appliquer le nouveau raccourci.

### Caméra

**Par défaut** utilise la caméra système. LockScreen sonde les index 0 à 3 ; les caméras détectées apparaissent dans la liste avec leur état disponible/indisponible. Une sonde qui échoue est omise, la liste peut donc ne pas représenter tous les périphériques présents. Cliquez sur **Enregistrer** pour appliquer le choix. Si aucune caméra ne fonctionne, le verrouillage reste possible mais les photos ne le sont pas.

### Photos des tentatives

**Prendre des photos lors des tentatives de déverrouillage** est activé par défaut. Désactivez cette case pour ne pas prendre de photos. Quand l’option est active et qu’une caméra fonctionne :

- un appui sur une touche ou un clic pendant le blocage peut déclencher une capture après **3 secondes sans nouvel appui/clic** ; le simple déplacement de la souris ne suffit pas ;
- un code incorrect soumis avec Entrée, ou une saisie de code non vide abandonnée pendant 5 secondes ou annulée avec Échap, peuvent aussi compter comme tentative ;
- au plus une photo est enregistrée toutes les 10 secondes ; une capture différée est annulée si le déverrouillage réussit entre-temps.

Les photos sont stockées localement dans le dossier utilisateur **LockScreen/Photos**. Le dossier conserve au plus 200 fichiers JPG ; les plus anciens sont supprimés quand la limite est dépassée. À la fin du blocage, LockScreen affiche le nombre de photos prises.

### Affichage pendant le blocage

Ces options sont indépendantes et peuvent être combinées. Le voile est affiché sur chaque écran :

- **Afficher un écran noir** : ajoute un fond noir (désactivé par défaut).
- **Afficher un message** : rend visible le texte saisi (désactivé par défaut). Le texte initial est **Écran verrouillé** ; il reste modifiable même lorsque son affichage est désactivé.
- **Choisir un média…** : sélectionne un fichier local **GIF, PNG, JPG ou JPEG**. Les GIF sont animés. Le média est superposé au fond et le message, s’il est activé, est superposé au média.
- **Retirer le média** : efface le fichier choisi.

LockScreen mémorise le chemin local du média, pas une copie du fichier. Gardez donc le fichier à cet emplacement. S’il est déplacé ou illisible, l’image est omise ; le fond noir et le message restent disponibles.

![Fond noir et message seuls](docs/assets/readme/overlay-black-message-fr.png)

*Capture réelle de l’overlay. Le message « ECRAN VERROUILLE - DEMO » est un exemple.*

![GIF local animé, fond noir et message](docs/assets/readme/overlay-combine-en.png)

*Capture réelle d’un GIF local animé avec message. La mire colorée est un média synthétique de validation, non fourni avec l’application.*

Aucun média Jurassic Park n’est inclus : choisissez votre propre fichier si vous souhaitez cette ambiance.

### Lancement au démarrage

L’option apparaît dans la fenêtre, mais elle est **indisponible pour le moment**.

### Changer le code

Cliquez sur **Changer le code…**, saisissez d’abord l’ancien code puis Entrée. Saisissez ensuite le nouveau code (4 à 32 touches de la rangée principale) et Entrée, puis rejouez-le pour confirmer. Le code est enregistré automatiquement après confirmation. Échap efface la saisie en cours.

### Changer la combinaison

Cliquez sur **Changer la combinaison…**, saisissez une combinaison d’au moins deux modificateurs distincts suivis d’une touche, puis rejouez-la pour confirmer. Elle est enregistrée automatiquement après confirmation. Échap annule la capture en cours.

### Enregistrer

Le bouton **Enregistrer** sauvegarde le raccourci, la caméra, l’option photo et les options d’affichage. Les changements de code et de combinaison sont enregistrés immédiatement après leur confirmation.

## Dépannage

- **Le blocage ne démarre pas sur macOS :** accordez Accessibilité et Surveillance de l’entrée à LockScreen, puis cliquez sur **Revérifier** dans l’assistant.
- **Les permissions sont accordées mais l’écoute ne démarre pas :** cliquez sur **Revérifier** ; si l’état ne change pas, quittez puis relancez LockScreen. Sur Windows, l’application ne contrôle pas un écran de permissions pour le hook ; l’état affiché ne garantit pas à lui seul que le hook fonctionne sur chaque configuration.
- **La caméra est indisponible :** choisissez une caméra disponible dans les réglages ou désactivez les photos. La configuration et le blocage restent utilisables.
- **Le média n’apparaît pas :** vérifiez que le fichier est toujours à l’emplacement sélectionné et qu’il s’agit d’un GIF, PNG, JPG ou JPEG lisible.
- **Le code n’est pas accepté :** utilisez 4 à 32 touches de la rangée principale, sans modificateur, puis Entrée. Recommencez si les deux saisies de confirmation diffèrent.
- **Le raccourci ferme ou active autre chose :** choisissez un autre raccourci avec au moins deux modificateurs.

## Limites et validation

LockScreen est un projet en développement. Le blocage Linux n’est pas disponible. **Quitter** suit le chemin normal de fermeture et tente de libérer les entrées ; en cas d’arrêt brutal, le nettoyage d’urgence est un filet de sécurité et ne peut pas être garanti dans tous les scénarios. Cette application ne remplace ni le verrouillage de session du système, ni une protection de données. Les [scénarios de validation](docs/tests/phase-2-app.md) décrivent les vérifications réalisées et celles qui restent à faire.
