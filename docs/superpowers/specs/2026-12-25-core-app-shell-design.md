# Conception — Phase 2 (Core) + app shell Avalonia (tray, toast, assistant, réglages)

Date : 2026-12-25 — Statut : brouillon en revue (builder check) — Author : orchestrator

## Intent et pourquoi

Les prototypes jetables de la phase 1 ont validé le blocage réel (SharpHook `SimpleGlobalHook`
+ `SuppressEvent` synchrone) et la caméra (OpenCvSharp4, runtimes vérifiés macOS arm64,
Windows x64 et **win-arm64**, Linux x64) sur machines réelles. L'utilisateur trouve l'appli
console « pas foufou » et demande l'expérience produit : un **toast** annonçant le compte à
rebours avant activation, et une **icône tray** pour l'état et la config. La spec d'origine
(« document fait foi », F1–F20) défait déjà ces éléments ; cette conception fusionne la phase 2
(Core testable, zéro dépendance OS) et le shell applicatif Avalonia, sans jeter de code.

## Goals

- **G1 Machine à états Core** : `NonConfiguré → Libre → CompteARebours → AttenteRelâchement →
  Bloqué → Libre` ; toute erreur/sortie depuis `Bloqué` appelle `Unblock()` ; attente du
  relâchement de toutes les touches avant blocage (F8).
- **G2 Déverrouillage** : combinaison secrète (≥2 modificateurs + 1 touche) ou code
  (4–32 caractères de la ligne principale) + Entrée ; auto-unlock réglable 1–480 min, défaut
  60 min, non désactivable ; aucun retour visuel pendant la saisie (F11–F13).
- **G3 Politique photo** (F14–F17, F20 partiel) : photo au premier appui touche/clic d'une
  séquence (le déplacement souris ne compte pas) ; photo sur chaque tentative ratée (mauvais
  code + Entrée, Échap en cours de saisie, abandon 5 s) ; max 1 photo / 10 s ; F17 : la capture
  F14 (premier appui pendant `Bloqué`) est **différée de 3 s et annulée si le déverrouillage
  réussit entre-temps** (décision revue-builder, voir plus bas) ; dossier local utilisateur,
  nom `yyyyMMdd-HHmmss-fff.jpg`, max 200 photos (la plus ancienne supprimée).
- **G4 Secrets** : code stocké en PBKDF2+salt, comparaison **par codes de touche** (indépendant
  AZERTY/Shift) ; combinaison : comparaison par séquence de codes ; conformément à la spec,
  la combinaison de verrouillage reste en clair dans le store (décision spec, voir Conventions).
- **G5 Tray + toasts** : `TrayIcon` Avalonia (support complet Windows/macOS) avec menu :
  état courant, « Verrouiller », « Annuler le compte à rebours » (actif seulement pendant
  `CompteARebours`), « Réglages… », « Quitter ». Toast natif au démarrage du compte à rebours
  (T-3 s), à la prise de photos échouées, et au déverrouillage (« N photos »).
- **G6 Assistant premier lancement minimal (F1–F5)** : fenêtre une seule fois : combinaison
  (saisie double), code (saisie double), état des permissions + aperçu caméra ; **aucun
  blocage tant que non configuré**.
- **G7 Tests xUnit avec fakes** (aucun blocage réel, aucun appel réseau) : liste complète
  cidessous.

## Non-goals (ce batch)

- Galerie photos (visualiser/supprimer/supprimer tout, F18–F19) — le toast « N photos » suffit ;
  la galerie vient au batch suivant.
- Blocage Linux X11 : le tray tourne, le blocage est **refusé avec message clair** (phase 4).
- Bannière discrète pendant le blocage (F9 partiel) — le toast + l'état tray suffisent ici.
- Enregistrement « lancement au démarrage » : champ de réglage présent mais désactivé (phase 5).
- Détection/reconnaissance de visage, Wayland, auto-update, distribution/packaging (macOS
  .app bundle et NSCameraUsageDescription : phase 5).

## Anti-goals

- Pas de réseau, pas de télémétrie.
- Jamais journaliser une touche, un code ou une combinaison (Serilog fichier uniquement,
  comptages uniquement — comportement déjà validé en phase 1).
- Jamais lancer le blocage réel depuis les tests ou un terminal automatisé.

## Contraintes

- Spec F1–F20 « fait foi » ; interfaces exactes : `IInputBlocker`, `ICamera`,
  `IPermissionService` (corps de la spec).
- Preuves phase 1 : SharpHook 8.0.3 (`SimpleGlobalHook`, `SuppressEvent` lu par
  `GlobalHookBase` ; `EventLoopGlobalHook` proscrit : handlers hors thread du hook) ;
  OpenCvSharp4 4.14.0.20261127 + runtimes `osx.arm64`, `win`, `win-arm64`,
  `official.runtime.linux-x64` ; TCC macOS : Accessibilité + Caméra ; hooks validés macOS +
  Windows VM ARM64 (30 KeyPressed supprimés pendant le blocage).
- C# nullable, warnings-as-errors ; `TimeProvider` injecté dans Core ; Core sans dépendance OS.
- Tests C# « désactivés temporairement » côté produit (instructions utilisateur) → les tests
  Core restent exécutables localement (logique pure, pas de réseau), conformément à la spec.

## Approches

1. **Trois couches `Core` (pur) / `Platform` (OS) / `App` (Avalonia) — retenue.** C'est la
   structure déjà actée par la spec ; Core reste testable avec fakes ; Platform isole SharpHook,
   OpenCvSharp, toasts natifs et permissions ; App ne contient que du câblage UI.
2. Bibliothèque de toasts communautaire (`DesktopNotifications`) — écartée : maturité macOS
   inconnue, la spec exige des API vérifiées ; la surface toast est petite (3 déclencheurs),
   le natif par OS est maîtrisable et testable.
3. Console + shell natif par OS — écarté : la spec a choisi Avalonia ; `TrayIcon` Avalonia
   couvre Windows et macOS nativement.

Décisions techniques prises par le builder-checkant/orchestrateur (marquées « ma décision ») :

- **Toasts natifs par OS dans Platform** (ma décision) : Windows = WinRT
  `Windows.UI.Notifications` (CsWinRT, TFM `net10.0-windows10.0.26100`) ; macOS =
  `UNUserNotificationCenter` via P/Invoke Objective-C (nécessite un .app bundle pour être
  livré — voir Risques) ; Linux = non implémenté (non-goal).
- **Blocage réel inclus dans ce batch pour macOS+Windows** (ma décision) : l'utilisateur veut
  l'expérience réelle ; le mécanisme est déjà validé en phase 1. `FakeInputBlocker` reste le
  seul blocage utilisé par les tests.
- **Store de réglages** : JSON dans le dossier local utilisateur
  (`%LOCALAPPDATA%/LockScreen` / `~/Library/Application Support/LockScreen`), avec hachages
  PBKDF2 (iterations ≥ 100 000, salt 16 octets) pour le code ; combinaison en clair (spec).
- **Icône tray** : PNG/ICO monochrome simple fourni en asset (ma décision ; design final =
  batch distribution).

## Parties

### src/LockScreen.Core (pur, testable)

- `LockState` (enum) ; `LockStateMachine` : `StartCountdown()`, `CancelCountdown()`,
  `KeyPressed(KeyCode)`, `KeyReleased(KeyCode)`, `MousePressed()`, `OnUnlockSucceeded()`,
  tick auto-unlock via `TimeProvider` ; événements `CountdownStarted`, `BlockingEntered`,
  `Unblocked`, `PhotoRequested(PhotoReason)`, `State` observable. Règles : relâchement complet
  requis avant `Bloqué` ; F17 : `PhotoRequested` avec délai 3 s annulable par succès ;
  cadence 1 photo/10 s ; abandon 5 s.
- `UnlockMatcher` : séquences de codes (combinaison, buffer code + Entrée) ; pas de caractères.
- `SecretStore` : PBKDF2+salt (code), combinaison en clair ; `Settings` + `SettingsStore` JSON
  (raccourci verrou défaut Ctrl+Alt+Shift+L configurable, durée max, caméra, photos on/off,
  lancement auto off).
- `PhotoPolicy` : décision photo (raison, cadence, différé F17, quota 200, nom de fichier) ;
  l'écriture disque reste dans Platform via `ICamera`.
- Interfaces exactes de la spec : `IInputBlocker { Input; StartListeningAsync; Block; Unblock }`
  (Unblock idempotent, ne lance jamais), `ICamera { IsAvailableAsync; CaptureJpegAsync }`,
  `IPermissionService { Check; OpenSystemSettings }`.

### src/LockScreen.Platform

- `SharpHookInputBlocker` : portage du prototype phase 1 (`SimpleGlobalHook`, décision de
  blocage synchrone via `SuppressEvent`, E/S hors handler) ; événements relayés à Core.
- `OpenCvSharpCamera` : portage du prototype (frames de chauffe, `ImWrite`).
- `PermissionService` : macOS = Accessibilité (via résultat SharpHook `ErrorAxApiDisabled` /
  `AXIsProcessTrusted` P/Invoke) + caméra (sonde `OpenCvSharpCamera.IsAvailableAsync`) ;
  Windows = sonde caméra (pas de permission hook).
- `NativeToastService` : déclencheurs countdown/lock/photos/unlock (WinRT / UNUserNotificationCenter).
- `SystemPhotoStorage` : dossier local, quota 200, nom `yyyyMMdd-HHmmss-fff.jpg`.

### src/LockScreen.App (Avalonia 12.2.2 — version figée par le plan, le doc parlait d'Avalonia 11)

- `Program` : build DI manuel simple (pas de framework DI), `TimeProvider.System`.
- `TrayIconService` : icône + menu (état, Verrouiller, Annuler le compte à rebours,
  Réglages…, Quitter) ; Linux : tray + message « blocage indisponible ici ».
- `AssistantWindow` (F1–F5 minimal) : combinaison ×2, code ×2, permissions, aperçu caméra ;
  écrit le store ; blocage impossible tant que `NonConfiguré`.
- `SettingsWindow` : raccourci verrou, durée max (1–480), caméra, photos on/off ; ancien code
  requis pour changer le code (spec).
- Câblage : événements Core → toasts + tray ; saisie déverrouillage : les événements hook
  (codes de touches) sont poussés dans `LockStateMachine` pendant `Bloqué`.

### tests/LockScreen.Core.Tests (xUnit, fakes)

Déverrouillage par code ; par combinaison ; mauvais code (photo + toujours bloqué) ; Échap en
cours de saisie (photo) ; abandon 5 s (photo) ; cadence 1 photo/10 s ; F17 capture différée
annulée par succès ; auto-unlock à durée max (non désactivable) ; exception pendant blocage ⇒
`Unblock()` ; blocage refusé si relâchement incomplet ; blocage impossible si `NonConfiguré` ;
comparaison par codes (mêmes codes physiques, caractères différents) ; aucune donnée sensible
dans les événements journalisés.

## Risques

- **TrayIcon Avalonia sur macOS** : la doc officielle (2026-12-25) annonce un support complet
  Windows/macOS, mais le relecteur signale un historique expérimental côté macOS. Mitigation :
  **spike en tout début de plan** — mini-app Avalonia + `TrayIcon` lancée sur ce Mac avant de
  figer l'architecture App ; fallback si échec : `NSStatusItem` natif en P/Invoke dans Platform.

- **Toasts macOS hors bundle** : `UNUserNotificationCenter` exige un .app bundle signé pour
  délivrer ; un `dotnet run` unpackagé peut ne rien afficher. Mitigation : en dev macOS, le
  toast de compte à rebours a un doublon tray (tooltip + menu) et un message dans la fenêtre
  assistant/réglages ; le bundle arrive en phase 5. Windows : toast unpackagé OK avec
  `AppUserModelID` posé.
- **Parallels/VM** : caméra OK en arm64 (runtime win-arm64 prouvé) ; les toasts WinRT dans la
  VM restent à valider par l'utilisateur.
- Saisie déverrouillage pendant blocage : les hooks avalent les touches ; le relay hook→Core
  doit rester hors du thread de décision critique (pattern déjà validé phase 1).

## Ce qui reste au builder

Câblage Avalonia exact, P/Invoke toast macOS, design de l'icône, textes d'UI, gestion des
erreurs caméra/permissions au runtime, détail du relais d'événements hook→Core.

## Revue builder-check (2026-12-25) et résolutions

1. **Spec F1–F20 absente du dépôt** (critique) : la spec n'existait que dans le premier message
   de l'utilisateur. Résolution : reconstruction écrite dans `docs/spec/lockscreen-spec.md`
   (marquée « reconstruite ») ; **validation par l'utilisateur en attente** — c'est la seule
   question qui lui appartient.
2. **Sémantique F17** : résolu par la formulation même de la spec (« defer F14 capture 3 s ») :
   le déclencheur est la capture F14 (premier appui pendant `Bloqué`), différée 3 s, annulée si
   le déverrouillage réussit entre-temps. Décision de l'orchestrateur ; test dédié au plan.
3. **TrayIcon macOS** : spike en tête de plan (voir Risques) ; pas une question utilisateur.
4. **Périmètre Windows** : tranché par l'utilisateur (« hesite pas a faire une vm et a en
   prendre le controle s'il le faut », 25/12) : multi-targetting dès le premier commit
   (Platform : `net10.0` + `net10.0-windows10.0.26100` pour la partie WinRT toast) et
   validation dans la VM Parallels **pilotée par l'agent** (serveur MCP parallels : shell,
   GUI, captures d'écran), sans attendre l'utilisateur pour la VM ; les machines réelles
   restent la validation finale produit.

## Résultats de validation — phase 2 (2026-12-26)

| Plateforme | Build | App / assistant | Blocage réel | Limites / suite |
|---|---|---|---|---|
| macOS VM | ⏳ | ⏳ | ⏳ | Validation dans la VM uniquement ; hors bundle `.app`, toast best-effort |
| Windows 11 ARM64 VM | ✅ | partiel | partiel | Build Release et 68 tests passent ; assistant configuré ; raccourci bloque Notepad et l’arrêt forcé libère ; toast et déverrouillage manuel restent à valider |
| Linux X11 x64 | — | — | — | Phase 4 |

Les procédures et résultats détaillés sont dans `docs/tests/phase-2-app.md`. Les tests Core et
Platform utilisent des fakes et ne constituent pas une validation du blocage réel. L’exécution
sur l’hôte macOS n’est pas retenue comme validation ; les résultats de cette ligne devront venir
de la VM macOS.
