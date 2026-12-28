# Phase 2 — Validation de l’application

Date de validation automatisée : 2026-12-26.
Périmètre : shell Avalonia, assistant, permissions, caméra, tray et intégration du Core.

## Règle de sécurité

Les tests automatisés n’activent jamais le blocage réel. Les scénarios qui appellent
« Verrouiller » ci-dessous sont réservés à un essai manuel, sur une machine où l’opérateur
peut déverrouiller immédiatement. Garder une minuterie courte et un éditeur de texte ouvert
comme témoin. Ne jamais noter ni journaliser les touches du code ou de la combinaison.

## macOS (VM — en attente)

Aucun résultat macOS n’est déclaré pour cette phase : l’exécution sur l’hôte est exclue.
La validation commencera dans la VM macOS dès qu’elle sera disponible. Les builds, captures
d’écran et essais produit devront tous être réalisés dans cette VM.

### Procédure à exécuter dans la VM

1. Construire et lancer l’application depuis le dépôt :
   ```bash
   dotnet build LockScreen.slnx -c Release
   dotnet run --project src/LockScreen.App/LockScreen.App.csproj -c Release --no-build
   ```
2. Dans l’assistant, vérifier les permissions Accessibilité et Input Monitoring, puis capturer
   deux fois la même combinaison (au moins deux modificateurs et une touche) et deux fois le
   même code (4 à 32 touches de la rangée principale, puis Entrée). Les touches ne doivent
   apparaître dans aucun log.
3. Vérifier la présence de l’icône dans la barre de menus, ouvrir son menu et confirmer l’état
   Libre ainsi que les commandes Réglages et Quitter.
4. Depuis l’icône, lancer le verrouillage : vérifier le compte à rebours de 3 secondes et
   l’annulation avant son terme. L’affichage d’un toast macOS hors bundle `.app` est best-effort.
5. Pour le blocage réel, garder TextEdit ouvert comme témoin. Vérifier que les frappes et clics
   sont bloqués, puis déverrouiller successivement par combinaison et par code. Confirmer que
   TextEdit reçoit de nouveau les entrées après chaque déverrouillage.
6. Faire une tentative de code invalide, attendre la capture différée, puis vérifier une photo
   dans `~/Library/Application Support/LockScreen/Photos`. Refaire une tentative et déverrouiller
   avant les 3 secondes : aucune photo différée ne doit être écrite.
7. Refaire un blocage et quitter de force le processus depuis Moniteur d’activité ; confirmer
   que les entrées sont libérées. Enfin, retirer une permission, revérifier dans l’assistant,
   et confirmer que l’application refuse le blocage.

| Scénario manuel | Résultat |
|---|---|
| Build Release dans la VM | ⏳ À valider. |
| Assistant / permissions / caméra | ⏳ À valider. |
| Menu tray et commandes | ⏳ À valider. |
| Compte à rebours, annulation et toast | ⏳ À valider (toast hors bundle best-effort). |
| Blocage, déverrouillage combinaison et code | ⏳ À valider. |
| Retour de session Windows/macOS, arrêt puis reprise du hook | ⏳ À valider. |
| Photo ratée / annulation F17 | ⏳ À valider. |
| Arrêt forcé / retrait permission | ⏳ À valider. |

### Windows : retour de session

1. Verrouiller LockScreen, puis presser **Windows + L**.
2. Authentifier la session Windows et revenir au bureau.
3. Vérifier que LockScreen a relâché clavier et souris sans demander son code.
4. Répéter en état Libre avant de verrouiller Windows : le retour de session ne doit pas produire de transition LockScreen parasite.

### macOS : retour de session et protection des entrées

1. Lancer LockScreen dans la session utilisateur et vérifier que le listener signale READY avant le démarrage du hook.
2. Bloquer LockScreen, puis verrouiller macOS avec **Ctrl + Cmd + Q**.
3. Vérifier que l’écran de connexion accepte l’authentification et que LockScreen ne supprime ni ne traite les entrées système.
4. Déverrouiller macOS ; vérifier que LockScreen revient à Libre, puis confirmer dans une application témoin que les entrées sont de nouveau acceptées.
5. Répéter en état Libre, puis lancer LockScreen depuis une session déjà verrouillée : le hook doit rester arrêté jusqu’au signal d’unlock.
6. Quitter LockScreen et vérifier qu’aucun processus listener `osascript` ne subsiste. Ne jamais écrire ni journaliser les touches du secret système.

## Windows 11 ARM64 (VM Parallels)

Validation partielle, réalisée uniquement dans la VM. Dépôt transféré dans
`C:\Users\thomas\LockScreen-validation-20261226`.

| Vérification | Résultat observé |
|---|---|
| SDK Windows 10.0.26100.9457 installé dans la VM | ✅ |
| Build Release de `LockScreen.slnx` | ✅ `dotnet build LockScreen.slnx -c Release` : 0 avertissement, 0 erreur. |
| Tests Core + Platform | ✅ `dotnet test LockScreen.slnx -c Release --no-build` : 65 Core + 3 Platform, 0 échec. |
| Assistant premier lancement | ✅ Affiché dans la VM et configuration enregistrée (`Configured=true`). |
| Processus tray en arrière-plan | ✅ Le processus reste actif sans fenêtre principale après configuration. |
| Toast visible et annulation du compte à rebours | ⏳ Non validés. |
| Raccourci global et blocage réel avec Notepad témoin | ✅ Après le raccourci, la saisie témoin n’a pas modifié Notepad (516 caractères). |
| Libération après arrêt forcé | ✅ Après `Stop-Process -Id 3076 -Force`, Notepad a accepté la saisie témoin ; le contenu a été restauré à 516 caractères. |
| Déverrouillage manuel par combinaison/code | ⏳ Non testé : les secrets saisis pendant l’assistant n’ont pas été relus ni consignés. |
| Rendu noir + message personnalisé et fermeture après arrêt forcé | ✅ Vérifié dans la VM Windows : raccourci de blocage, voile noir/message visible, puis fermeture/libération après arrêt forcé. |
| Fermeture d’urgence quand l’UI est indisponible | ⚠️ La fermeture est immédiate si le callback est déjà sur le Dispatcher; sinon elle est postée au meilleur effort et le processus doit terminer pour éliminer les fenêtres natives. |
| Message seul, média seul, noir + média/GIF | ✅ Noir + message validés au smoke initial; média seul et noir + message + GIF animé validés dans la VM. |
| Lecture et boucle d’un GIF animé local | ✅ Validé dans la VM avec un GIF de mire généré pour le test (8 images/2 s); les captures successives montrent une animation. Fichier temporaire supprimé. |
| Picker, annulation, retrait et persistance PNG/JPEG/GIF | ⏳ Non validés manuellement dans l’interface. |
| Écran ajouté/retiré réconcilié au cycle suivant | ⏳ Couvert par test App avec écrans factices; pas de test multi-écran réel. |
| Média absent/illisible n’empêche pas le blocage ni l’affichage des autres éléments | ✅ Chemin manquant couvert par test App; GIF textuel corrompu essayé dans la VM avec noir/message toujours visibles. |
| Build Release comprenant les nouveaux tests App/Core | ✅ `dotnet build LockScreen.slnx -c Release` : 0 avertissement, 0 erreur. |
| Suite C# réactivée après validation du rendu de base | ✅ `dotnet test LockScreen.slnx -c Release --no-build` : 81 réussis (Core 67, Platform 3, App 11), 0 échec. |

Deux défauts rencontrés pendant la validation ont été corrigés : le toast WinRT doit utiliser
`Windows.Data.Xml.Dom.XmlDocument`, et `SettingsStore.Save` doit créer le dossier parent avant
le premier enregistrement. Le second défaut a été reproduit par un test Core (échec
`DirectoryNotFoundException`), puis le test passe après correction.

La configuration de l’assistant a été enregistrée après ce correctif. Le processus tray a ensuite
été lancé sans fenêtre principale. Après activation du raccourci global, la saisie témoin dans
Notepad n’a rien ajouté ; après l’arrêt forcé du PID 3076, la saisie était de nouveau acceptée.
Cela valide le blocage ainsi que la libération sur arrêt forcé, mais pas le menu tray, le toast,
l’annulation du compte à rebours ni le déverrouillage manuel. La Task 13 reste ouverte.

## Linux X11

Hors périmètre de cette validation (phase 4). L’application doit refuser le blocage sur Linux
avec un message clair.
