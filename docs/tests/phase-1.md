# Phase 1 — Prototypes jetables : procédures de test

Objectif : valider sur machine réelle, pour chaque OS, que le blocage des entrées fonctionne,
que la photo se prend au premier appui pendant le blocage, et que tout se libère par minuterie.
Ces prototypes seront **supprimés après la phase 1** ; le vrai code vivra dans `src/`.

**Règle de sécurité : ne jamais lancer le blocage réel depuis un terminal automatisé.**
Les commandes ci-dessous sont exécutées par l'utilisateur, sur ses machines.

## Prototypes

| Projet | OS | Blocage | Caméra |
|---|---|---|---|
| `protos/LockScreen.Proto.WinMac` | Windows, macOS | SharpHook `SimpleGlobalHook` + `SuppressEvent` synchrone | OpenCvSharp4 |
| `protos/LockScreen.Proto.LinuxX11` | Linux X11 | `XGrabKeyboard` + `XGrabPointer` (P/Invoke libX11) | OpenCvSharp4 |

Chaque prototype : écoute 3 s, puis blocage 15 s (paramétrable `--listen N --block N`),
libération par minuterie, watchdog à +5 s, arrêt dur à +10 s, Ctrl+C libère aussi.
Aucune touche/code/combinaison n'est journalisé — uniquement des comptages d'événements.
Photos écrites dans le dossier temp : `<temp>/LockScreen.Proto/yyyyMMdd-HHmmss-fff.jpg`.

Mode `--probe` : caméra seule, **aucun hook ni grab créé** — le seul mode exécutable hors test utilisateur.

## macOS (ce Mac, Apple Silicon)

Prérequis (une seule fois) :
1. **Accessibilité** : Réglages > Confidentialité et sécurité > Accessibilité → autoriser le
   terminal qui lancera `dotnet` (iTerm, Terminal.app…). Sans ça, le hook échoue avec
   `ErrorAxApiDisabled` et le prototype affiche le message adéquat.
2. **Caméra** : le premier lancement `--probe` déclenche le dialogue TCC ; accepter.
   (Déjà fait lors de la sonde du 24/12/2026 : photo OK.)

Build et exécution :
```bash
cd protos/LockScreen.Proto.WinMac
dotnet build -c Release          # déjà fait : 0 warning, 0 erreur
dotnet run -c Release -- --probe   # sonde caméra seule (déjà validée : photo OK)
dotnet run -c Release --            # test complet AVEC blocage — utilisateur uniquement
```

Test complet :
1. Lancer la commande ; ouvrir un éditeur de texte à côté du terminal.
2. Au bout de 3 s, le blocage s'active (message `[block]` dans le terminal).
3. Pendant les 15 s : taper des caractères dans l'éditeur, cliquer, bouger la souris,
   utiliser la molette. **Rien ne doit rien produire dans l'éditeur ni ailleurs.**
4. Le premier appui (touche ou clic — pas le simple déplacement souris) doit déclencher
   `[photo] OK : <chemin>` ; vérifier que la photo montre bien la personne/la scène.
5. Au bout de 15 s : `[unlock] minuterie` — tout doit être libéré (vérifier que l'éditeur
   reçoivent de nouveau les frappes).
6. Le résumé final liste les événements reçus pendant le blocage (comptages par type).
7. Relancer et tester `Ctrl+C` pendant le blocage : libération immédiate.
8. Vérifier qu'aucune touche n'apparaît dans les logs du terminal (comptages uniquement).

## Windows (VM Parallels « Windows 11 », ARM64)

État vérifié le 24/12/2026 :
- SDK .NET 10.0.405 installé (scope utilisateur : `C:\Users\thomas\dotnet`).
- Prototype buildé dans la VM : 0 warning, 0 erreur.
- **Caméra : indisponible en VM ARM64** — `OpenCvSharp4.runtime.win` est x64 seul, il n'existe
  pas de runtime win-arm64. La sonde `--probe` échoue proprement (exception capturée,
  « caméra KO ») au lieu de planter. À retester un jour sur un PC Windows x64 réel.
- **Hooks : testables** — SharpHook 8.0.3 embarque `runtimes/win-arm64/native/uiohook.dll`.

Exécution dans la VM (depuis le terminal Windows, ou via `prlctl exec`) :
```powershell
$env:DOTNET_ROOT = 'C:\Users\thomas\dotnet'   # SDK en scope utilisateur, sinon l'apphost ne trouve pas le runtime
cd C:\Users\thomas\LockScreen\protos\LockScreen.Proto.WinMac
dotnet build -c Release
dotnet run -c Release -- --probe   # caméra : échec attendu en VM ARM64 (voir ci-dessus)
dotnet run -c Release --           # test complet AVEC blocage — utilisateur uniquement
```
Note : les accents français peuvent s'afficher mal dans la console Windows (encodage) —
cosmétique uniquement. Si besoin : `chcp 65001` avant de lancer.

Test complet : identique à macOS (étapes 2 à 8). Aucun droit administrateur requis pour le hook.

## Linux X11 (en attente d'une machine)

Aucune machine Linux X11 n'est disponible pour l'instant — le prototype
`protos/LockScreen.Proto.LinuxX11` compile (0 warning, 0 erreur, vérifié sur macOS)
mais **reste à valider sur une vraie session X11** :

```bash
cd protos/LockScreen.Proto.LinuxX11
dotnet build -c Release
dotnet run -c Release -- --probe   # caméra seule
dotnet run -c Release --           # test complet AVEC blocage — utilisateur uniquement
```

Points à vérifier spécifiquement :
- Session X11 (`echo $XDG_SESSION_TYPE` → `x11`) ; sous Wayland le prototype refuse de bloquer
  avec un message clair (hors périmètre, comme prévu par la spec).
- Si un autre grab est déjà tenu (verrou d'écran, outil distant), `XGrabKeyboard` échoue et
  **tout le blocage est annulé** (comportement exigé par la spec).
- Tuer le processus pendant le grab : le serveur X relâche le grab à la fermeture de connexion
  (filet de sécurité naturel).

## Spike TrayIcon macOS (25/12/2026) — verdict

**Verdict : OUI — `TrayIcon` Avalonia 12.2.2 est fiable sur macOS 27.3.1.** Preuve : capture
CleanShot utilisateur (icône cadenas dans la menu bar + menu natif « État : Libre » désactivé,
« Verrouiller », « Quitter »), projet jetable `protos/LockScreen.SpikeTray`.

Observations consignées pour l'app finale :

1. **Icône template obligatoire** : sans `MacOSProperties.SetIsTemplateIcon(tray, true)`,
   l'icône est rendue telle quelle (noir sur menu bar sombre = invisible). Avec le drapeau,
   le système colore la silhouette (clair/sombre).
2. **Écran interne à encoche** : l'item de status peut être replié dans le débordement macOS
   (comportement système, pas un bug Avalonia) ; visible immédiatement sur écran externe.
   Mitigation app : tooltip + menu restent accessibles ; rien à coder.
3. Fonctionne en processus nu (`dotnet run`) comme bundlé ; `TrayIcon.SetIcons(app, icons)`
   appelé depuis `OnFrameworkInitializationCompleted` ; `NativeMenuExporter` créé sans erreur.
4. Événement `Clicked` non levé sur macOS (documenté Avalonia) : interaction = menu natif
   uniquement, ce qui couvre nos besoins (Verrouiller / Annuler / Réglages / Quitter).

## Tableau de résultats (phase 1)

À compléter par l'utilisateur après ses tests. « Blocage » : entrées avalées pendant les 15 s ?
« Photo » : photo au premier appui ? « Libération » : minuterie + Ctrl+C ?

| OS | Machine | Build | Blocage | Photo | Libération | Limites observées |
|---|---|---|---|---|---|---|
| macOS 27.3.1 (arm64) | ce Mac | ✅ 0 warn | ✅ test utilisateur 24/12 19:58 (5 KeyPressed + 18 MouseMoved reçus et supprimés ; comportement normal constaté par l'utilisateur) | ✅ photo au 1er appui (19:58) | ✅ minuterie (Ctrl+C non testé) | — |
| Windows 11 VM (arm64) | Parallels | ✅ 0 warn | ✅ test utilisateur 25/12 (30 KeyPressed + 13 MousePressed + 2079 MouseMoved reçus et supprimés pendant le blocage ; Notepad muet puis normal ; hook clavier OK en VM ARM64) | ❌ VM arm64 (runtime x64 seul ; échec propre capturé) | ✅ minuterie (Ctrl+C non testé) | caméra à retester sur PC x64 réel ; MouseDragged=0 pendant blocage (press supprimé → mouvements en MouseMoved) |
| Linux X11 (x64) | à prévoir | ✅ compile | ⏳ | ⏳ | ⏳ | machine non disponible |

## Evidence déjà collectée (côté automatisé, sans blocage)

- macOS : build Release 0 warning / 0 erreur ; `--probe` caméra OK (photo écrite dans le temp
  le 24/12/2026, après accord TCC).
- VM Windows arm64 : build Release 0 warning / 0 erreur ; `--probe` → exception OpenCvSharp
  capturée proprement (« caméra KO »), comportement attendu sans runtime win-arm64.
- Linux X11 : compilation OK (le runtime natif libX11/OpenCV ne s'ajoute que sur Linux).

## Décision caméra (critère de sortie phase 1)

OpenCvSharp4 (+ runtimes natifs par OS/arch) est retenu **sous réserve** de la validation
macOS et Windows x64 réels : le package managed est identique partout, seuls les runtimes
natifs diffèrent (`runtime.osx.arm64`, `runtime.win` x64, `official.runtime.linux-x64` —
tous existence vérifiée sur NuGet le 24/12/2026). Si un test réel échoue, alternative :
ffmpeg (présent sur ce Mac) en sous-processus pour la capture.