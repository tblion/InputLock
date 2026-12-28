# LockScreen — spécification produit (reconstruite)

**Statut : reconstruite le 25/12/2026 depuis le document initial de l'utilisateur (message de
kickoff de la conversation). La spec d'origine « fait foi » ; cette reconstruction doit être
validée par l'utilisateur contre son document. En cas de divergence, son document gagne.**

Logiciel : **LockScreen** (nom correction explicite de l'utilisateur ; le document d'origine
parlait de « KeyFreeze »).

## Produit

Application de barre des tâches qui **bloque clavier et souris en laissant l'écran visible**,
et **photographie les personnes qui tentent de déverrouiller**. Ce n'est pas un dispositif de
sécurité. Cibles : Windows 10/11 x64, macOS 14+ Apple Silicon, Linux X11 x64. Wayland hors
périmètre.

## Fonctions

### Premier lancement (assistant)

- F1–F5 : assistant premier lancement : combinaison de déverrouillage (≥2 modificateurs + 1
  touche), code (4–32 caractères de la ligne principale), chacun saisi **deux fois** ;
  vérification des permissions + caméra avec aperçu ; **aucun blocage tant que non configuré**.

### Verrouillage

- F6 : raccourci global de verrouillage, défaut **Ctrl+Alt+Shift+L**, configurable.
- F7 : verrouillage depuis le menu icône tray avec **compte à rebours de 3 s annulable** ;
  toast annonçant l'activation imminente.
- F8 : **attendre le relâchement de toutes les touches** avant de bloquer.
- F9 : bloquer touches, clics, molette, mouvements de souris ; icône + bannière discrète.
- F10 : (couvre l'état affiché pendant le blocage.)

### Déverrouillage

- F11 : combinaison secrète **ou** code + Entrée.
- F12 : **aucun retour visuel** pendant la saisie.
- F13 : le retour à une session Windows ou macOS déverrouillée libère LockScreen ; pas de déverrouillage automatique par durée. Le code et la combinaison restent des moyens de déverrouillage direct.

### Photos

- F14 : photo au **premier appui touche ou clic** d'une séquence — le simple déplacement de
  souris ne compte pas.
- F15 : photo à chaque **tentative ratée** : mauvais code + Entrée, Échap en cours de saisie,
  abandon 5 s.
- F16 : **max 1 photo / 10 s**.
- F17 : la capture F14 est **différée de 3 s et annulée si le déverrouillage réussit
  entre-temps**.
- F18–F19 : dossier dans le répertoire local utilisateur ; nom `yyyyMMdd-HHmmss-fff.jpg` ;
  **max 200 photos**, la plus ancienne supprimée ; notification de déverrouillage « N photos »
  + galerie visualiser/supprimer/supprimer tout.
- F20 : **pas de réseau, pas de télémétrie** ; ne jamais journaliser une touche, un code ou une
  combinaison.

### Réglages

- Raccourci de verrouillage ; combinaison + code (ancien code requis pour changer le code) ;
  choix de la caméra ; photos on/off ; lancement au démarrage (off par défaut).

## Interfaces (corps exacts)

```csharp
IInputBlocker : IDisposable {
    event Action<InputEvent> Input;
    Task StartListeningAsync(CancellationToken);
    void Block();
    void Unblock(); // idempotent, ne lance jamais
}

ICamera {
    Task<bool> IsAvailableAsync(CancellationToken);
    Task<byte[]?> CaptureJpegAsync(CancellationToken); // null en cas d'échec
}

IPermissionService {
    PermissionStatus Check();
    void OpenSystemSettings(PermissionKind);
}
```

## Machine à états

`NonConfiguré → Libre → CompteARebours → AttenteRelâchement → Bloqué → Libre` ; toute
erreur/sortie depuis `Bloqué` appelle `Unblock()`.

## Règles OS

- Non bloquable (n'y pas toucher) : Ctrl+Alt+Del, bouton power, changement de TTY.
- Exceptions non gérées / sortie du processus : toujours débloquer.
- Linux : si le grab échoue (tenu par une autre application), **annuler tout le blocage**.
- Wayland : détecter et refuser de bloquer avec message clair.
- macOS : bundle .app avec `NSCameraUsageDescription` ; Accessibilité + Input Monitoring
  vérifiés avant blocage.

## Secrets

- Comparer des **codes de touche**, pas des caractères (indépendance AZERTY/Shift).
- Code (et combinaison) stockés **PBKDF2 + salt** ; la combinaison de verrouillage reste en
  clair (formulation de la spec d'origine).

## Tests attendus phase 2 (Core, fakes uniquement)

Déverrouillage par code et par combinaison ; mauvais code ; abandon 5 s ; délai 10 s ;
annulation photo F17 ; retour de session Windows ; exception pendant blocage.

## Recette d'acceptation manuelle (par OS, §5 de la spec d'origine)

7 étapes : verrouillage par raccourci ; déverrouillage par combo/code sans photo ni modificateur
bloqué ; frappe aléatoire (timing photo) ; photo mauvais code ; libération au retour de session Windows ;
récupération après kill du processus ; retrait permission/caméra.

## Hors périmètre

Wayland, reconnaissance faciale, upload de photos, mobile, auto-update. Possible après la
phase 5 (désactivé par défaut) : ne pas garder la photo si le visage est le mien (détection/
reconnaissance locale, template chiffré) ; **jamais** de déverrouillage par visage.

## Phases d'exécution

1. Prototypes jetables par OS (bloc 15 s + libération forcée par minuterie, photo, vérifier que
   les événements arrivent pendant le blocage) — **fait** (voir docs/tests/phase-1.md).
2. Core avec fakes.
3. Windows + macOS.
4. Linux X11.
5. Distribution.
