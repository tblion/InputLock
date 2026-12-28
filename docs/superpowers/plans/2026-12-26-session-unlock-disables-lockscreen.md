# Déverrouillage par session système — plan d’implémentation

> **Pour les agents d’exécution :** utiliser `superpowers:subagent-driven-development` ou `superpowers:executing-plans` pour exécuter ce plan tâche par tâche. Les étapes sont suivies avec des cases à cocher.

**Objectif :** Supprimer l’expiration automatique de LockScreen et désactiver son blocage quand Windows ou macOS signale le retour à une session déverrouillée.

**Architecture :** Le moniteur publie `SessionLocked` et `SessionUnlocked`. Windows utilise `Microsoft.Win32.SystemEvents.SessionSwitch`; macOS utilise un processus `osascript` JXA qui écoute `com.apple.screenIsLocked` et `com.apple.screenIsUnlocked` via `NSDistributedNotificationCenter`. Au verrouillage, arrêter l’écoute globale plutôt que seulement désactiver la suppression, conserver l’état LockScreen bloqué et ignorer les entrées en attente ; au retour, redémarrer l’écoute puis faire passer la machine à Libre par son chemin normal. Si le listener devient indisponible, adopter le repli sûr spécifié et prévenir par le tray.

**Stack technique :** .NET 10, Avalonia, `Microsoft.Win32.SystemEvents` 10.0.0 (Windows uniquement), `/usr/bin/osascript` + JXA (macOS uniquement, fourni par macOS).

**Spécification :** `docs/superpowers/specs/2026-12-26-session-unlock-disables-lockscreen-design.md`

## Contraintes globales

- Ne jamais observer, capturer ou valider le mot de passe Windows/macOS ; l’authentification appartient à l’OS.
- Ctrl+Alt+Suppr est une séquence sécurisée Windows et n’est pas un mécanisme d’intégration applicatif ; utiliser Windows+L ou l’action Verrouiller du menu Ctrl+Alt+Suppr.
- Le code et la combinaison LockScreen restent des moyens alternatifs de déverrouillage direct.
- Linux reste hors du périmètre de verrouillage pris en charge.
- Les tests C# restent désactivés selon les consignes du dépôt ; valider par build et scénarios produit Windows/macOS en VM.

## Points de revue

- Session déverrouillée alors que LockScreen est libre : aucun toast ni transition parasite. Vérifier dans le scénario de session.
- Retour de session pendant `Blocked` ou `AwaitRelease` : l’état doit devenir `Free` et le hook doit cesser de supprimer les entrées. Vérifier dans le scénario de session.
- Écran de connexion Windows après `SessionLock` : la saisie des identifiants doit rester possible alors que l’état interne LockScreen est encore bloqué. Vérifier dans le scénario de session.
- Ancien `MaxDurationMinutes` présent dans `settings.json` : il ne doit plus déverrouiller automatiquement. Vérifier en attendant plus longtemps que la valeur configurée dans un profil de test.
- Retour de session macOS : `com.apple.screenIsLocked` puis `com.apple.screenIsUnlocked` doivent arrêter le hook au verrouillage et libérer LockScreen au déverrouillage. Vérifier qu’aucune saisie ne rejoint le routeur, un buffer ou un log.
- Entrées clavier/souris pendant le verrouillage système : le hook doit être arrêté et aucune entrée en file ne doit rejoindre le buffer LockScreen, les photos ou les matcheurs.
- Fermeture macOS : le processus `osascript` doit être arrêté et réaperçu, sans processus enfant orphelin ; une sortie inattendue doit appliquer le repli sûr.
- Fermeture de l’application : l’abonnement `SessionSwitch` doit être retiré. Vérifier par inspection du cycle de vie et fermeture normale.

---

### Task 1: Déverrouillage de la machine d’état sans expiration

**Fichiers :**
- Modifier : `src/LockScreen.Core/LockStateMachine.cs`

**Interfaces :**
- Produit : `public void OnSystemSessionUnlocked()` ; no-op hors de `LockState.Blocked` et `LockState.AwaitRelease`, sinon libère les timers, remet à zéro les matcheurs et émet `UnblockRequested` par le chemin normal.
- Retirer le timer `MaxDurationMinutes` et son callback d’auto-déverrouillage. Conserver la propriété sérialisée existante pour la compatibilité des fichiers `settings.json`.

- [ ] **Étape 1 :** Retirer `_maxDurationTimer`, son initialisation dans `EnterBlocked`, `OnAutoUnlockTick` et le nettoyage qui ne lui sert qu’à lui.
- [ ] **Étape 2 :** Ajouter `OnSystemSessionUnlocked()` avec une garde exacte sur `Blocked` et `AwaitRelease`, puis appeler `LeaveBlocked("SystemSessionUnlocked")`.
- [ ] **Étape 3 :** Vérifier les chemins existants de déverrouillage par code et combinaison, et confirmer qu’ils restent inchangés.

### Task 2: Détecter le retour de session Windows et le relier à Core

**Fichiers :**
- Créer : `src/LockScreen.App/SessionUnlockMonitor.cs`
- Modifier : `src/LockScreen.App/LockScreen.App.csproj`
- Modifier : `src/LockScreen.App/AppServices.cs`

**Interfaces :**
- Produit : `SessionUnlockMonitor : IDisposable` exposant `event Action? SessionLocked` et `event Action? SessionUnlocked`.
- Windows : écouter `SystemEvents.SessionSwitch`, publier `SessionLocked` pour `SessionSwitchReason.SessionLock` et `SessionUnlocked` pour `SessionSwitchReason.SessionUnlock`, puis se désabonner lors de `Dispose`.
- macOS : publier les événements de session via JXA ; Linux : aucune publication d’événement.
- Référence NuGet : `Microsoft.Win32.SystemEvents` `10.0.0`, conditionnée au build Windows.
- `AppServices` sérialise les transitions, arrête le hook et ignore les entrées quand l’OS est verrouillé, puis redémarre le hook avant la transition Core à l’unlock ; il dispose le moniteur à la fermeture.

- [ ] **Étape 1 :** Ajouter la référence Windows conditionnelle `Microsoft.Win32.SystemEvents` version `10.0.0`.
- [ ] **Étape 2 :** Implémenter le moniteur avec abonnement/désabonnement et un handler filtrant strictement `SessionLock` et `SessionUnlock`.
- [ ] **Étape 3 :** Câbler le moniteur après l’abonnement des handlers ; `SessionLocked` arrête l’écoute et conserve l’état Core (sauf annulation du compte à rebours), `SessionUnlocked` redémarre l’écoute avant sa transition dédiée ; libérer le moniteur dans `Dispose`.
- [ ] **Étape 4 :** Vérifier que le message pump Avalonia reste actif en mode tray, condition requise par `SystemEvents.SessionSwitch`.

### Task 3: Détecter le verrouillage et déverrouillage macOS

**Fichiers :**
- Modifier : `src/LockScreen.App/SessionUnlockMonitor.cs`
- Modifier : `src/LockScreen.App/AppServices.cs`
- Modifier : `src/LockScreen.Core/Interfaces.cs`
- Modifier : `src/LockScreen.Platform/SharpHookInputBlocker.cs`

**Interfaces :**
- Réutiliser les événements `SessionLocked` et `SessionUnlocked` déjà consommés par `AppServices`.
- macOS : lancer un seul processus `osascript -l JavaScript` avec un script embarqué qui écoute les deux notifications `NSDistributedNotificationCenter` et émet uniquement des lignes de protocole non sensibles.
- `SessionUnlockMonitor.StartAsync(CancellationToken)` est appelé après le branchement des handlers ; sous Windows, `SystemEvents.SessionSwitch` est abonné dans cette méthode. Sous macOS, attendre la ligne exacte `READY` émise après l’enregistrement des observateurs ; aucun hook n’est lancé avant ce handshake.
- Après avoir enregistré les observateurs, le script interroge `CGSessionCopyCurrentDictionary` et émet `LOCKED`, `UNLOCKED` ou `UNKNOWN` avant `READY`. L’absence de session GUI/login fini ou une erreur d’interrogation donne `UNKNOWN`, jamais `UNLOCKED`.
- Ajouter à `IInputBlocker` `Task StopListeningAsync()` : après le retour de `SimpleGlobalHook.Run()`, aucun producteur ne peut encore publier ; une barrière FIFO acquittée par `ConsumeAsync` garantit que tous les événements antérieurs ont fini leur callback. Borner attente du hook et barrière à 2 secondes ; en timeout, appliquer le repli indisponible sans enlever le garde d’entrée.
- Le handler `SessionLocked` annule un éventuel compte à rebours, arrête le hook et conserve l’état bloqué. `SessionUnlocked` démarre le hook et seulement ensuite libère la machine d’état ; sérialiser les deux opérations avec un garde dédié.
- Échec de démarrage ou sortie inattendue du listener : poser d’abord le garde « OS verrouillé », arrêter le hook, annuler `Countdown`, appeler `OnSystemSessionUnlocked()` seulement pour `Blocked`/`AwaitRelease`, laisser `Free`/`NotConfigured` inchangés, afficher l’avertissement tray et ne jamais redémarrer automatiquement le hook.
- Échec du redémarrage du hook après un unlock observé : laisser le hook arrêté, appeler `OnSystemSessionUnlocked()` dans `Blocked`/`AwaitRelease`, enlever le garde d’entrée et afficher l’avertissement ; le listener reste actif et une prochaine transition peut retenter.
- Au démarrage, après `READY`, lancer le hook seulement si l’état initial est `UNLOCKED` et qu’aucun signal `LOCKED` plus récent n’a été traité. `LOCKED` maintient le garde d’entrée et le hook arrêté ; `UNKNOWN` déclenche le repli indisponible.

- [ ] **Étape 1 :** Déplacer l’abonnement Windows dans `StartAsync(CancellationToken)` ; démarrer le moniteur après le branchement des handlers et avant le hook d’entrée.
- [ ] **Étape 2 :** Sur macOS, démarrer `osascript` sans shell via `ProcessStartInfo.ArgumentList`; installer les observers, interroger l’état initial via `CGSessionCopyCurrentDictionary`, émettre `LOCKED`, `UNLOCKED` ou `UNKNOWN`, puis `READY`. Attendre l’état initial et `READY` avec timeout borné, drainer stdout/stderr et ignorer toute ligne autre que `READY`, `LOCKED`, `UNLOCKED` et `UNKNOWN` (≤64 caractères).
- [ ] **Étape 3 :** Relier uniquement `LOCKED`/`UNLOCKED` aux événements ; en cas d’échec avant `READY` ou de sortie inattendue après `READY`, émettre `ListenerUnavailable` une seule fois. Ne pas tracer le contenu brut.
- [ ] **Étape 4 :** Ajouter `Task StopListeningAsync()` à `IInputBlocker`. Après `_hook.Stop()`, attendre la tâche `Run()` puis une barrière FIFO acquittée par `ConsumeAsync`, chacune avec un délai maximal de 2 secondes ; timeout => repli indisponible, sans enlever le garde. Le consommateur ne démarre pas un deuxième consumer lors du réarmement.
- [ ] **Étape 5 :** Dans `AppServices`, utiliser `SemaphoreSlim` pour sérialiser les signaux ; poser `_systemSessionLocked` sous `_gate` avant l’arrêt, faire ignorer `OnBlockerInput`, annuler `Countdown`, puis, à l’unlock, redémarrer le hook avant de vider le garde et appeler la transition Core. Si le hook ne démarre pas, le laisser arrêté, libérer Core de façon idempotente, enlever le garde et avertir ; une prochaine transition peut retenter.
- [ ] **Étape 6 :** Après le handshake initial, ne démarrer le hook que si l’état courant est `UNLOCKED` et aucun `LOCKED` plus récent n’a été observé. Pour `LOCKED`, laisser le garde actif sans hook ; pour `UNKNOWN`, appliquer le repli indisponible.
- [ ] **Étape 7 :** Garantir l’arrêt borné et idempotent de `osascript` dans `Dispose` ; en cas de timeout, tenter `Kill(entireProcessTree: true)`, attendre la sortie, puis réaper le processus.
- [ ] **Étape 8 :** Vérifier par inspection que le listener ne lit aucun clavier ni secret et que toutes les transitions passent sous `_gate`.

### Task 4: Retirer le réglage de durée et corriger la documentation

**Fichiers :**
- Modifier : `src/LockScreen.App/SettingsWindow.cs`
- Modifier : `README.md`
- Modifier : `README.en.md`
- Modifier : `docs/design/lockscreen-settings.figcraft`
- Modifier : `docs/spec/lockscreen-spec.md`
- Modifier : `docs/tests/phase-2-app.md`

- [ ] **Étape 1 :** Retirer le contrôle de durée et sa sauvegarde de `SettingsWindow`, sans toucher aux autres réglages.
- [ ] **Étape 2 :** Mettre à jour la maquette FigCraft pour retirer la durée du groupe Accès.
- [ ] **Étape 3 :** Mettre à jour la documentation FR/EN : aucun délai maximal ; retour de session Windows/macOS déverrouille LockScreen ; le code et la combinaison restent des moyens directs alternatifs.
- [ ] **Étape 4 :** Mettre à jour la spec produit et les scénarios de validation pour supprimer l’auto-déverrouillage par durée et ajouter le scénario Windows+L → authentification Windows → LockScreen libre.

### Task 5: Vérification produit Windows et macOS

**Fichiers :** aucun changement supplémentaire attendu.

- [ ] **Étape 1 :** Copier les sources modifiées dans le clone de validation Windows, puis exécuter `dotnet build LockScreen.slnx -c Release`. Attendu : code 0, aucune erreur.
- [ ] **Étape 2 :** Lancer l’application dans la VM, verrouiller via LockScreen, presser Windows+L, vérifier que l’écran de connexion accepte les entrées, authentifier la session puis vérifier que LockScreen est libre sans seconde saisie.
- [ ] **Étape 3 :** Vérifier aussi un déverrouillage direct par code LockScreen et que le menu des réglages ne contient plus de durée maximale.
- [ ] **Étape 4 :** Exécuter `git diff --check` et vérifier qu’aucun test C# n’a été lancé.
- [ ] **Étape 5 :** Dans la VM macOS, lancer l’application, verrouiller l’écran, vérifier que le hook ne bloque pas l’écran sécurisé, déverrouiller la session et confirmer que LockScreen revient à Libre.
- [ ] **Étape 6 :** Fermer l’application et confirmer qu’aucun processus `osascript` listener n’est orphelin.
- [ ] **Étape 7 :** Refaire le lancement avec la session macOS déjà verrouillée et pendant le démarrage du listener : aucun hook avant `READY`, puis le hook reste arrêté tant qu’aucun unlock n’est observé.
