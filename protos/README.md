# Prototypes — phase 1 (jetables)

Prototypes console pour valider sur machine réelle le blocage des entrées et la capture photo.
Ils seront supprimés après la phase 1 ; le vrai code vivra dans `src/`.

- `LockScreen.Proto.WinMac` — Windows et macOS via SharpHook (`SuppressEvent` synchrone) + OpenCvSharp4.
- `LockScreen.Proto.LinuxX11` — Linux X11 via `XGrabKeyboard`/`XGrabPointer` (P/Invoke libX11) + OpenCvSharp4.

Procédures de test : `docs/tests/phase-1.md`.

Règle : ne jamais lancer le blocage réel depuis un terminal automatisé — les tests sont exécutés
par l'utilisateur sur ses machines. Le mode `--probe` (caméra seule, sans hook ni grab) est le
seul mode exécutable hors test utilisateur.