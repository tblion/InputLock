# Core + App Shell (tray, toasts) — Plan d'implémentation (révisé après revue subagent)

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Construire le Core LockScreen testable (machine à états, raccourci global, déverrouillage code ET combinaison, politique photo) et l'app Avalonia réelle (icône tray, toasts, assistant premier lancement, réglages) avec blocage réel macOS+Windows.

**Architecture:** Trois couches : `LockScreen.Core` (pur, `TimeProvider` injecté, zéro dépendance OS), `LockScreen.Platform` (SharpHook, OpenCvSharp, toasts natifs par OS, permissions ; multi-target `net10.0` + `net10.0-windows10.0.26100` avec `EnableWindowsTargeting`), `LockScreen.App` (Avalonia 12.2.2, tray + fenêtres). Les tests Core utilisent uniquement des fakes — aucun blocage réel, aucun réseau.

**Tech Stack:** .NET 10, Avalonia 12.2.2, SharpHook 8.0.3, OpenCvSharp4 4.14.0.20261127 (+ runtimes `osx.arm64`, `win`, `win-arm64`, `official.runtime.linux-x64`), Microsoft.Windows.CsWinRT 2.3.1 (TFM windows), xUnit 2.9.2.

**Spec:** `docs/spec/lockscreen-spec.md` (validée 25/12/2026) + `docs/superpowers/specs/2026-12-25-core-app-shell-design.md` (approuvé).

## Global Constraints

- C# nullable activé, warnings-as-errors (`Directory.Build.props`).
- Core sans aucune dépendance OS ; `TimeProvider` injecté partout ; horloge = `time.GetUtcNow()`.
- Comparer des **codes de touche** (`KeyId`), jamais des caractères ; indépendance AZERTY/Shift.
- **Source unique des constantes `KeyId` : `KeyIdMap` (Task 3)** ; Platform mappe SharpHook → ces constantes (Left/Right fusionnés).
- Code stocké PBKDF2-SHA256 + salt 16 o, 100 000 itérations ; combinaison en clair (spec).
- Auto-unlock 1–480 min, défaut 60, non désactivable ; compte à rebours 3 s annulable ; abandon 5 s ; cadence 1 photo / 10 s ; F17 : capture FirstPress différée 3 s annulée si succès entre-temps ; max 200 photos (plus ancienne supprimée) ; nom `yyyyMMdd-HHmmss-fff.jpg`.
- F6 : le raccourci global (défaut Ctrl+Alt+Shift+L) est détecté par `ShortcutMatcher` (Core) à partir des `IInputBlocker.Input` pendant `Free` ⇒ `StartCountdown()`.
- Permissions **avant blocage** : la machine appelle `IPermissionService.Check()` à la transition vers `Blocked` ; si `Denied` ⇒ `ForceUnblock("Error:PermissionsDenied")`, jamais de blocage. macOS vérifie Accessibilité **et** Input Monitoring (agrégés par `Check()`).
- Jamais journaliser touche/code/combinaison ; pas de réseau ; pas de télémétrie.
- `Unblock()` idempotent, ne lance jamais ; toute sortie de `Bloqué` par erreur ⇒ `UnblockRequested` ; l'App entoure le cycle de blocage d'un try/catch + `ForceUnblock` (exception non gérée / process exit).
- Blocage impossible si `NonConfiguré` ; attendre relâchement complet des touches avant `Bloqué` (F8).
- Linux : blocage refusé avec message clair ; Wayland détecté et refusé.
- macOS : toasts hors bundle .app : best-effort (log) — bundle en phase 5.
- `CameraIndex = -1` (défaut) = première caméra disponible (device 0) ; `OpenCvSharpCamera(int cameraIndex)` le consomme.
- Ne jamais lancer le blocage réel depuis tests/terminal automatisé ; seuls les fakes sont exécutés par les tests.

## Review Focus

1. Modificateurs encore enfoncés au passage `Countdown → AwaitRelease → Blocked` : blocage seulement au relâchement de TOUTES les touches (F8). → test Task 7.
2. Caractères hors ligne principale / dead keys pendant la saisie du code : ignorés par `UnlockMatcher.Feed` (filtre unique dans le matcher, l'App ne pré-filtre pas). → test Task 4.
3. Quota 200 photos et deux photos dans la même milliseconde : plus ancienne supprimée, noms non collisionnés. → test Task 8.
4. Déverrouillage réussi pendant le différé F17 (3 s) : aucune photo écrite. → test Task 7.
5. Permission refusée (macOS AX ou Input Monitoring) à l'entrée en `Blocked` : pas de blocage, `UnblockRequested` émis, état `Free`. → test Task 7.
6. Raccourci global pendant un autre blocage ou en `Countdown` : ignoré (pas de double countdown). → test Task 7.

---

### Task 1: Spike TrayIcon macOS (jetable)

**Files:**
- Create: `protos/LockScreen.SpikeTray/LockScreen.SpikeTray.csproj` (jetable, hors src/)
- Create: `protos/LockScreen.SpikeTray/Program.cs` (+ asset PNG 22×22 monochrome)
- Preuve: `screencapture -x /tmp/spike-tray.png` lu via l'outil read ; verdict consigné dans `docs/tests/phase-1.md`

**Interfaces:**
- Consumes: rien
- Produces: verdict « TrayIcon Avalonia 12.2.2 fiable sur macOS 27 » (oui/non) → si non, fallback `NSStatusItem` P/Invoke dans Platform (Tasks 9/10 révisées).

- [ ] **Step 1: Mini-app Avalonia 12.2.2** : fenêtre minimale + `TrayIcon` (Icon embarqué, `NativeMenu` : « État : Libre », « Verrouiller », « Quitter »).
- [ ] **Step 2: `dotnet run`** sur ce Mac ; `screencapture -x` ; lire le PNG : icône présente dans la menu bar = oui.
- [ ] **Step 3: Consigner le verdict** dans `docs/tests/phase-1.md` ; commit `Spike TrayIcon macOS : verdict` (projet marqué jetable dans le message).

---

### Task 2: Scaffolding solution

**Files:**
- Create: `LockScreen.sln`, `Directory.Build.props` (Nullable=enable, TreatWarningsAsErrors=true, LangVersion=latest)
- Create: `src/LockScreen.Core/LockScreen.Core.csproj` (bibliothèque, aucune référence)
- Create: `src/LockScreen.Platform/LockScreen.Platform.csproj` : `<TargetFrameworks>net10.0;net10.0-windows10.0.26100</TargetFrameworks>` + `<EnableWindowsTargeting>true</EnableWindowsTargeting>` ; références : SharpHook 8.0.3 + OpenCvSharp4 partout ; runtimes natifs conditionnels OS/arch build (cf. proto phase 1, incl. `win-arm64`) ; `Microsoft.Windows.CsWinRT` 2.3.1 condition `$([MSBuild]::IsOSPlatform('Windows'))`
- Create: `src/LockScreen.App/LockScreen.App.csproj` (net10.0 ; Avalonia 12.2.2 + Avalonia.Desktop ; ProjectReference Platform avec `SetTargetFramework` conditionnel : `net10.0-windows10.0.26100` si Windows, sinon `net10.0`)
- Create: `tests/LockScreen.Core.Tests/LockScreen.Core.Tests.csproj` (xUnit 2.9.2, ProjectReference Core)

**Interfaces:**
- Consumes: rien
- Produces: solution + conventions de namespaces `LockScreen.Core`, `LockScreen.Platform`, `LockScreen.App`, `LockScreen.Core.Tests`.

- [ ] **Step 1: Créer sln + csproj + props.**
- [ ] **Step 2: `dotnet build LockScreen.sln -c Release`** → 0 warning, 0 erreur (les DEUX TFM Platform compilent sur macOS grâce à `EnableWindowsTargeting`).
- [ ] **Step 3: Commit** `Scaffolding solution Core/Platform/App/tests`.

---

### Task 3: Primitives Core + interfaces + KeyIdMap (source unique des constantes)

**Files:**
- Create: `src/LockScreen.Core/LockState.cs`, `KeyId.cs`, `InputEvent.cs`, `Enums.cs` (PhotoReason, PermissionKind, PermissionStatus), `IInputBlocker.cs`, `ICamera.cs`, `IPermissionService.cs`, `KeyIdMap.cs`
- Create: `tests/LockScreen.Core.Tests/Fakes/FakeInputBlocker.cs`, `FakeCamera.cs`, `FakePermissionService.cs`
- Test: `tests/LockScreen.Core.Tests/PrimitivesTests.cs`

**Interfaces (exact — toutes les tasks s'y rallient ; événements non nullables conformément au corps exact de la spec) :**

```csharp
namespace LockScreen.Core;
public enum LockState { NotConfigured, Free, Countdown, AwaitRelease, Blocked }
public readonly record struct KeyId(int Value);
public enum InputKind { KeyPressed, KeyReleased, MousePressed, MouseReleased, MouseMoved, MouseWheel, MouseDragged }
public readonly record struct InputEvent(InputKind Kind, KeyId? Key, int MouseButton);
public enum PhotoReason { FirstPress, WrongCodeEnter, EscapeMidEntry, AbandonFiveSeconds }
public enum PermissionKind { Accessibility, InputMonitoring, Camera }
public enum PermissionStatus { Granted, Denied, Unknown }

public interface IInputBlocker : IDisposable
{
    event Action<InputEvent> Input;
    Task StartListeningAsync(CancellationToken ct);
    void Block();
    void Unblock(); // idempotent, ne lance jamais
}
public interface ICamera
{
    Task<bool> IsAvailableAsync(CancellationToken ct);
    Task<byte[]?> CaptureJpegAsync(CancellationToken ct); // null en cas d'échec
}
public interface IPermissionService
{
    PermissionStatus Check();                    // agrégat : macOS = Accessibilité ET Input Monitoring
    void OpenSystemSettings(PermissionKind kind);
}

public static class KeyIdMap
{
    // Source UNIQUE des constantes (fusion Left/Right fait côté Platform) :
    public const int Escape = 1; public const int Enter = 28;
    public const int Shift = 20; public const int Control = 30; public const int Alt = 31; public const int Super = 32;
    public static KeyId Letter(char c);  // 'A'..'Z' → 41..66
    public static KeyId Digit(char c);   // '0'..'9' → 70..79
    public static bool IsModifier(KeyId k);      // Shift/Control/Alt/Super
    public static bool IsMainRowLetterOrDigit(KeyId k); // lettres/digits ligne principale uniquement
}
```

Fakes : `FakeInputBlocker` (compte Block/Unblock, Unblock idempotent, `Raise(InputEvent)`, `IsBlocked`) ; `FakeCamera` (dispo paramétrable, compteur de captures, `byte[]` fixe) ; `FakePermissionService` (statut paramétrable, compteur OpenSystemSettings).

- [ ] **Step 1: Écrire les types** avec les signatures exactes ci-dessus.
- [ ] **Step 2: Tests** `PrimitivesTests.cs` : `Fakes_implement_interfaces_and_Unblock_is_idempotent` ; `KeyId_is_value_based` ; `KeyIdMap_L_and_5_are_main_row` ; `KeyIdMap_IsModifier_true_for_Shift_false_for_L`.
- [ ] **Step 3: `dotnet test` → PASS** ; commit `Core : primitives, interfaces exactes, KeyIdMap source unique`.

---

### Task 4: Matcheurs (code, combinaison, raccourci global)

**Files:**
- Create: `src/LockScreen.Core/UnlockMatcher.cs`, `CombinationMatcher.cs`, `ShortcutMatcher.cs`
- Test: `tests/LockScreen.Core.Tests/MatchersTests.cs`

**Interfaces:**

```csharp
public sealed class UnlockMatcher   // code : buffer de KeyId (ligne principale), Entrée soumet
{
    public UnlockMatcher(TimeProvider time);
    public event Action<IReadOnlyList<KeyId>>? Submitted;
    public event Action? EscapeMidEntry;      // Échap pendant une saisie en cours
    public event Action? AbandonElapsed;      // 5 s sans frappe avec buffer non vide
    public IReadOnlyList<KeyId> Buffer { get; }
    public void Feed(KeyId key);   // IGNORE les KeyId hors IsMainRowLetterOrDigit (filtre unique ici ;
                                   // les modificateurs ne rentrent jamais dans le buffer du code) ; relance le timer 5 s
    public void Submit();          // buffer non vide ⇒ Submitted(buffer) puis Reset
    public void Reset();
}

public sealed class CombinationMatcher  // ≥2 modificateurs maintenus + 1 touche, SANS Entrée
{
    public CombinationMatcher();
    public event Action? Matched;
    public void SetExpected(IReadOnlyList<KeyId> combination); // attendu : modificateurs d'abord (≥2), touche ensuite
    public void OnKeyPressed(KeyId k);  // modificateur : ajouté au set tenu ; touche non-modif : compare (set == attendu ET k == touche attendue) ⇒ Matched
    public void OnKeyReleased(KeyId k); // retire du set tenu
    public void Reset();
}

public sealed class ShortcutMatcher   // même mécanique que CombinationMatcher, pour Settings.LockShortcut
{
    public ShortcutMatcher();
    public event Action? Hit;
    public void SetExpected(IReadOnlyList<KeyId> shortcut);
    public void OnKeyPressed(KeyId k); public void OnKeyReleased(KeyId k); public void Reset();
}
```

- [ ] **Step 1: Tests** : `Abandon_elapsed_after_5s` ; `Escape_with_buffer_raises_EscapeMidEntry` ; `Submit_raises_Submitted` ; `Feed_ignores_off_mainrow_keys` (Review Focus 2) ; `Combination_Matched_with_two_modifiers_and_key` ; `Combination_not_matched_with_one_modifier` ; `Shortcut_Hit_on_Ctrl_Alt_Shift_L` ; `Shortcut_no_hit_when_modifier_released_early`.
- [ ] **Step 2: run → FAIL**, implémenter, **run → PASS** ; commit `Core : UnlockMatcher, CombinationMatcher, ShortcutMatcher`.

---

### Task 5: SecretStore (PBKDF2) + règles F1 + Settings/SettingsStore JSON

**Files:**
- Create: `src/LockScreen.Core/SecretStore.cs`, `SecretRules.cs`, `Settings.cs`, `SettingsStore.cs`
- Test: `tests/LockScreen.Core.Tests/SecretStoreTests.cs`, `SettingsStoreTests.cs`

**Interfaces:**

```csharp
public sealed class SecretStore
{
    public void SetCode(IReadOnlyList<KeyId> code);            // Rfc2898DeriveBytes.Pbkdf2(codeBytes, salt16o, 100000, SHA256, 32o)
    public bool VerifyCode(IReadOnlyList<KeyId> code);         // re-dérive, comparaison constant-time
    public void SetCombination(IReadOnlyList<KeyId> seq);      // en clair (spec)
    public bool VerifyCombination(IReadOnlyList<KeyId> seq);
    public string CodeHashBase64 { get; } public string CodeSaltBase64 { get; }
}
public static class SecretRules  // F1
{
    public static bool IsValidCode(IReadOnlyList<KeyId> code);      // 4..32, tous IsMainRowLetterOrDigit
    public static bool IsValidCombination(IReadOnlyList<KeyId> seq); // ≥2 modificateurs distincts en tête + 1 touche non-modif
}
public sealed record Settings(bool Configured, IReadOnlyList<KeyId> LockShortcut, int MaxDurationMinutes,
    int CameraIndex, bool PhotosEnabled, bool LaunchAtStartup, string CodeHashBase64, string CodeSaltBase64,
    IReadOnlyList<KeyId> Combination);
public sealed class SettingsStore
{
    public SettingsStore(string filePath);
    public Settings Load();   // défauts : Configured=false, LockShortcut={Shift,Control,Alt,KeyIdMap.Letter('L')}, 60, CameraIndex=-1, PhotosEnabled=true, LaunchAtStartup=false
    public void Save(Settings s); // JSON ; MaxDurationMinutes clampé 1..480
}
```

`KeyId` sérialisé `{"Value":n}`.

- [ ] **Step 1: Tests** : `VerifyCode_true_after_SetCode` ; `VerifyCode_false_other_code` ; `IsValidCode_rejects_3_chars_and_33_chars_and_off_mainrow` ; `IsValidCombination_requires_two_modifiers` ; `SettingsStore_roundtrip_json` ; `MaxDuration_clamped` ; `Load_missing_file_defaults`.
- [ ] **Step 2: run → FAIL**, implémenter, **run → PASS** ; commit `Core : SecretStore PBKDF2, règles F1, SettingsStore JSON`.

---

### Task 6: PhotoPolicy (cadence 10 s, nom de fichier)

**Files:**
- Create: `src/LockScreen.Core/PhotoPolicy.cs`
- Test: `tests/LockScreen.Core.Tests/PhotoPolicyTests.cs`

**Interfaces:**

```csharp
public sealed class PhotoPolicy
{
    public PhotoPolicy(TimeProvider time);
    public bool CanCapture(DateTimeOffset now);       // 1 photo / 10 s glissantes
    public void RecordCapture(DateTimeOffset now);
    public string BuildFileName(DateTimeOffset now);  // heure LOCALE (comme proto phase 1) : "yyyyMMdd-HHmmss-fff.jpg"
}
```

- [ ] **Step 1: Tests** : `CanCapture_true_first` ; `CanCapture_false_within_10s` ; `CanCapture_true_after_10s` ; `BuildFileName_format` (13:14:15.123 local ⇒ `20261225-131415-123.jpg`).
- [ ] **Step 2: run → FAIL**, implémenter, **run → PASS** ; commit `Core : PhotoPolicy cadence 10 s + nom`.

---

### Task 7: LockStateMachine (états, countdown, F8, F17, permissions, auto-unlock)

**Files:**
- Create: `src/LockScreen.Core/LockStateMachine.cs`
- Test: `tests/LockScreen.Core.Tests/LockStateMachineTests.cs`

**Interfaces:**

```csharp
public sealed class LockStateMachine
{
    public LockStateMachine(TimeProvider time, SettingsStore store, SecretStore secrets,
                            PhotoPolicy policy, IPermissionService permissions);
    public LockState State { get; }
    public event Action<LockState>? StateChanged;
    public event Action<PhotoReason>? PhotoRequested;   // cadence F16 appliquée ici
    public event Action? BlockRequested;                // App ⇒ IInputBlocker.Block()
    public event Action? UnblockRequested;             // App ⇒ IInputBlocker.Unblock()
    public event Action<string>? UnblockedWithReason;  // "Manual", "AutoUnlock", "Error:<raison>"
    public void StartCountdown();   // Free seulement ; 3 s annulable
    public void CancelCountdown();  // Countdown → Free
    public void OnInput(InputEvent e); // KeyPressed/Released : set de touches tenues + matcheurs ;
                                       // MousePressed : FirstPress aussi (F14 « touche ou clic »)
    public void ForceUnblock(string reason); // ⇒ UnblockRequested + UnblockedWithReason("Error:"+reason) + Free
}
```

Comportements pinés par les tests :
- `StartCountdown` refusé si `NotConfigured` ; refusé si `Countdown` ou `Blocked` déjà (Review Focus 6) ; après 3 s ⇒ `AwaitRelease`.
- `AwaitRelease` → `Blocked` seulement quand set de touches tenues vide ; AVANT d'émettre `BlockRequested`, appelle `permissions.Check()` ; si `Denied` ⇒ `ForceUnblock("PermissionsDenied")` (Review Focus 5).
- Pendant `Blocked` : premier `KeyPressed` OU `MousePressed` ⇒ `PhotoRequested(FirstPress)` différé 3 s ; succès de déverrouillage (Submit code vérifié OU CombinationMatcher.Matched) annule le différé ⇒ `UnblockedWithReason("Manual")` + `UnblockRequested` + Free (Review Focus 4, F17) ; `Submitted` code invalide ⇒ `PhotoRequested(WrongCodeEnter)` et reste `Blocked` ; Échap ⇒ `EscapeMidEntry` ; abandon 5 s ⇒ `AbandonFiveSeconds`.
- **Déverrouillage par combinaison** : CombinationMatcher.Matched pendant `Blocked` ⇒ Manual unlock SANS Entrée.
- Auto-unlock : timer `MaxDurationMinutes` depuis entrée `Blocked` ⇒ `AutoUnlock` + `UnblockRequested`.
- `ForceUnblock` depuis tout état ⇒ `UnblockRequested`.

- [ ] **Step 1: Tests** : `Countdown_cancelled_returns_Free` ; `Blocked_only_after_all_keys_released` (Focus 1) ; `Block_refused_when_permission_denied` (Focus 5) ; `FirstPress_key_or_mouse_after_3s` ; `Unlock_within_3s_cancels_firstpress_photo` (Focus 4) ; `Unlock_by_combination_without_enter` ; `Wrong_code_stays_Blocked_with_photo` ; `Escape_raises_photo` ; `Abandon_5s_raises_photo` ; `AutoUnlock_after_max_duration` ; `ForceUnblock_from_Blocked` ; `StartCountdown_refused_when_NotConfigured` ; `StartCountdown_ignored_in_Countdown` (Focus 6) ; `Photo_cadence_10s_applied`.
- [ ] **Step 2: run → FAIL**, implémenter, **run → PASS** ; commit `Core : LockStateMachine complet`.

---

### Task 8: Platform — SharpHookInputBlocker + OpenCvSharpCamera + SystemPhotoStorage

**Files:**
- Create: `src/LockScreen.Platform/SharpHookKeyMap.cs` (KeyCode SharpHook → KeyIdMap ; Left/Right fusionnés)
- Create: `src/LockScreen.Platform/SharpHookInputBlocker.cs` (portage proto phase 1 : `SimpleGlobalHook`, `SuppressEvent` synchrone pendant Block, E/S hors handler, `Unblock` idempotent ne lance jamais)
- Create: `src/LockScreen.Platform/OpenCvSharpCamera.cs` (portage proto ; constructeur `OpenCvSharpCamera(int cameraIndex)`, -1 ⇒ device 0)
- Create: `src/LockScreen.Platform/SystemPhotoStorage.cs` (dossier local `LockScreen/Photos`, quota 200 → supprime la plus ancienne, nom via `PhotoPolicy.BuildFileName`, collision même ms : suffixe `-2`, `-3`… avant extension)

- [ ] **Step 1: Portage** depuis `protos/` vers les interfaces exactes ; tests unitaires impossibles (OS réel) — validation Tasks 12/13. Test machine-side : `SystemPhotoStorage` pris dans les tests Core ? NON (IO disque) → un test d'intégration léger dans Core.Tests avec dossier temp est acceptable pour le quota : `PhotoStorage_quota_200_deletes_oldest` (Review Focus 3) — placer ce test dans Core.Tests en référençant Platform ? NON : Core.Tests ne référence pas Platform. Décision : `SystemPhotoStorage` reçoit un `Func<string,string>` racine injectable ; le test de quota vit dans un nouveau projet `tests/LockScreen.Platform.Tests` ajouté ici (xUnit, ProjectReference Platform).
- [ ] **Step 2: `dotnet build LockScreen.sln -c Release`** → 0 warn 0 err (macOS, deux TFM).
- [ ] **Step 3: Commit** `Platform : blocker/hook, caméra, storage quota 200 + test`.

---

### Task 9: Platform — PermissionService + toasts natifs

**Files:**
- Create: `src/LockScreen.Platform/PermissionService.cs` (macOS : `AXIsProcessTrusted` + `IOHIDCheckAccess`(Input Monitoring) P/Invoke ; Windows : Granted hook, caméra via sonde ; `OpenSystemSettings` ouvre les panneaux adaptés)
- Create: `src/LockScreen.Platform/Notifications/INotificationService.cs` (`Task ShowAsync(string title, string body)`), `WinrtToastService.cs` (TFM windows, CsWinRT, `AppUserModelID` posé), `UnUserNotificationCenterService.cs` (net10.0 ; hors bundle .app : log + no-op), `NoOpNotificationService.cs` (Linux), `NotificationFactory.cs` (choix OS/TFM)

- [ ] **Step 1: Implémenter** ; WinRT compilé seulement sur TFM windows.
- [ ] **Step 2: build macOS (2 TFM) → 0 warn 0 err**.
- [ ] **Step 3: Commit** `Platform : PermissionService + toasts natifs`.

---

### Task 10: App — Program + TrayIconService + câblage complet

**Files:**
- Create: `src/LockScreen.App/App.axaml(.cs)`, `Program.cs`, `AppServices.cs`, `TrayIconService.cs`, `PhotoSessionCounter.cs`
- Modify: rien d'autre

Câblage (chaque ligne a un propriétaire) :
- `ShortcutMatcher` alimenté par `IInputBlocker.Input` pendant `Free` ⇒ `Hit` ⇒ `machine.StartCountdown()` (F6).
- `machine.OnInput` alimenté par `IInputBlocker.Input` pendant `Blocked`.
- `PhotoRequested` ⇒ si `PhotosEnabled` : `ICamera.CaptureJpegAsync` hors thread handler + `SystemPhotoStorage.Write` ; `PhotoSessionCounter.Increment()` si succès ; toast `INotificationService`.
- `StateChanged` ⇒ libellé tray + tooltip (compte à rebours) ; toast au `StartCountdown` (« Verrouillage dans 3 s »).
- `UnblockedWithReason` ⇒ toast « Déverrouillé (N photos) » avec `PhotoSessionCounter` (remis à zéro à chaque unlock) ; `UnblockRequested` ⇒ `IInputBlocker.Unblock()` dans try/catch.
- `BlockRequested` ⇒ try/catch : exception ⇒ `machine.ForceUnblock("Error:"+ex.GetType().Name)` ; `AppDomain.UnhandledException` + `ProcessExit` ⇒ `ForceUnblock` (j).
- Tray menu : état, « Verrouiller » (⇒ StartCountdown), « Annuler le compte à rebours » (actif seulement Countdown), « Réglages… », « Quitter ». Linux : message « blocage indisponible ici ».
- `AppServices` compose : `TimeProvider.System`, stores, matcheurs, machine, Platform par OS ; `Settings.CameraIndex` passé à `OpenCvSharpCamera`.

- [ ] **Step 1: Implémenter** ; fenêtre cachée tray-only (`ShutdownMode` adapté).
- [ ] **Step 2: build macOS → 0 warn 0 err** ; PAS de run blocage ici (Tasks 12/13).
- [ ] **Step 3: Commit** `App : tray, toasts, raccourci F6, câblage erreurs→ForceUnblock`.

---

### Task 11: App — AssistantWindow (F1–F5) + SettingsWindow

**Files:**
- Create: `src/LockScreen.App/AssistantWindow.axaml(.cs)`, `SettingsWindow.axaml(.cs)`
- Modify: `src/LockScreen.App/AppServices.cs` (ouvrir Assistant si `!Configured`)

- Assistant : combinaison saisie via capture d'événements hook (ou champs guidés), **validée par `SecretRules.IsValidCombination`** ; code **validé par `SecretRules.IsValidCode`** (4–32, double saisie identique) ; état `IPermissionService.Check()` + bouton « Ouvrir les réglages système » ; aperçu caméra 1 fps via `ICamera` ; fin ⇒ `Configured=true`.
- SettingsWindow : raccourci verrou, durée 1–480, caméra (liste via sonde, -1 = défaut), photos on/off, **champ « Lancement au démarrage » présent mais désactivé** (m) ; changement de code ⇒ ancien code requis (réutilise `UnlockMatcher`/saisie guidée + `VerifyCode`).

- [ ] **Step 1: Implémenter** ; build → 0 warn 0 err ; commit `App : assistant F1–F5 + réglages (champ launch désactivé)`.

---

### Task 12: Validation macOS

**Files:**
- Create: `docs/tests/phase-2-app.md` (procédures : assistant, verrou raccourci + toast, déverrouillage combo ET code, photo tentative ratée, auto-unlock 1 min, kill processus, permission retirée)
- Modify: `docs/superpowers/specs/2026-12-25-core-app-shell-design.md` (tableau résultats macOS)

- [ ] **Step 1: build Release → 0 warn 0 err**.
- [ ] **Step 2: run** ; assistant visible (preuve `screencapture`) ; tray présent.
- [ ] **Step 3: test blocage réel par l'utilisateur** ; consigner résultats.
- [ ] **Step 4: Commit** `Docs : procédures phase 2 + résultats macOS`.

---

### Task 13: Validation VM Windows pilotée par l'agent (MCP Parallels)

- [ ] **Step 1: déployer + build Release TFM windows dans la VM** → 0 warn 0 err.
- [ ] **Step 2: lancer l'app dans la VM** (`tools.parallels` vm_run/vm_open) ; assistant ; `vm_screenshot` : tray + toasts visibles ; test blocage réel dans la VM avec Notepad comme observeur (autorisation utilisateur du 25/12) + screenshot.
- [ ] **Step 3: consigner** dans `docs/tests/phase-2-app.md` ; commit.

---

## Self-review (révisée)

- Couverture spec : F1–F5 (T11), F6 (T4 ShortcutMatcher + T10 câblage), F7 (T7 countdown + toasts T10), F8 (T7), F9–F10 (T8/T10), F11 (T4 CombinationMatcher + T7), F12 (T7 aucun retour visuel : pas d'événement UI pendant saisie), F13 (T7 auto-unlock), F14–F17 (T6/T7), F18–F19 partiel (T8 storage + toast N photos T10 ; galerie non-goal), F20 (constraints), réglages (T11). Non-goals alignés sur le design doc.
- Cohérence des types : KeyIdMap source unique (T3) consommé par T4/T5/T7/T8 ; `FakeInputBlocker` nommé uniformément ; `event Action<InputEvent> Input` non nullable = spec.
- Review Focus : chaque ligne a son test dans sa task owner (1→T7, 2→T4, 3→T8, 4→T7, 5→T7, 6→T7).
- Proportion : signatures + noms de tests + assertions ; pas de corps de fonction sauf valeurs fixées par la spec.