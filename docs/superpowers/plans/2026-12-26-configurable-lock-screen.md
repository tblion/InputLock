# Contenu personnalisable de l’écran de blocage — Plan d’implémentation

> **Pour les agents d’implémentation :** utiliser `subagent-driven-development` ou `executing-plans`. Les étapes sont cochées au fur et à mesure.

**Objectif :** laisser chaque personne composer le visuel pendant le blocage avec un fond noir, un message modifiable et/ou un média local statique ou GIF animé.

**Architecture :** persister les choix dans `Settings`; proposer les contrôles et le picker dans `SettingsWindow`; rendre un voile Avalonia par écran depuis un service piloté par `LockState.Blocked`. Un média manquant n’empêche jamais le blocage.

**Stack :** .NET 10, Avalonia 12.2.2, xUnit ; `Avalonia.Labs.Gif` 12.2.0 pour l’animation GIF.

**Spec :** `docs/superpowers/specs/2026-12-26-configurable-lock-screen-design.md`

## Contraintes générales

- Le Core reste indépendant de l’UI et de l’OS.
- Les options fond noir, message et média sont indépendantes et peuvent se combiner.
- Défauts : fond noir désactivé, message désactivé, texte « Écran verrouillé », aucun média.
- Le message et le média sont choisis/personnalisés par l’utilisateur ; aucun contenu Jurassic Park n’est embarqué/téléchargé.
- PNG/JPEG statiques et GIF animés en boucle ; conserver le ratio du média.
- Le service montre les éléments actifs uniquement en `LockState.Blocked`, sur chaque écran alors détecté, et ferme à toute sortie de cet état.
- Aucune API de veille, de verrouillage système ou d’extinction physique.
- Aucune exécution produit sur l’hôte ; validation UI dans les VM uniquement.
- Les tests C# sont désactivés temporairement par les consignes du dépôt; les écrire d’abord, puis les réactiver et les exécuter après validation que l’application est stable et fonctionnelle.

## Review Focus

- Ancien JSON : champs d’overlay absents doivent recevoir les défauts, mais les chaînes vides et booléens explicitement sauvegardés doivent être préservés (tests Task 1).
- Transition UI en attente : un callback `Blocked` ancien ne doit pas rouvrir le voile après une transition plus récente (test Task 3 avec génération/version de snapshot).
- Média invalide ou erreur de décodage GIF : le blocage et les autres éléments doivent rester affichés (tests Task 3 et vérification VM).
- Réconciliation d’écrans : pas de doublon après mise à jour répétée; ajout/retrait d’écran appliqué au cycle suivant, avec une fenêtre par écran actif (test Task 3).
- Arrêt urgent : la libération du hook ne doit pas attendre le Dispatcher; fermeture UI demandée au meilleur effort via Dispatcher (vérification VM d’arrêt/urgence).

---

### Task 1 : préférences persistées et migration JSON

**Fichiers :**
- Modifier : `src/LockScreen.Core/SettingsStore.cs`
- Modifier : `tests/LockScreen.Core.Tests/SettingsStoreTests.cs`

**Interfaces :**
- Ajouter à `Settings` : `bool LockOverlayBlackBackground`, `bool LockOverlayShowMessage`, `string LockOverlayMessage`, `string LockOverlayMediaPath`.
- `SettingsStore.Defaults()` : `false`, `false`, `"Écran verrouillé"`, `""`.
- `SettingsStore.Load()` migre explicitement les anciens JSON : champs absents => valeurs par défaut ; valeurs explicitement vides/false restent telles quelles.

- [ ] Ajouter `SettingsStore_missing_overlay_properties_uses_defaults` avec un JSON antérieur sans les quatre propriétés ; vérifier les quatre valeurs par défaut via le JSON retourné.
- [ ] Ajouter `SettingsStore_explicit_overlay_values_are_preserved` avec message vide, fond noir activé, message masqué et chemin média choisi ; vérifier que ces valeurs ne sont pas remplacées.
- [x] Ajouter les propriétés et la migration explicite dans `SettingsStore.Load()` ; mettre à jour le test roundtrip existant avec les quatre champs.
- [x] Après le smoke produit de base, réactiver les tests C# comme demandé par les consignes du dépôt; `dotnet test LockScreen.slnx -c Release --no-build` passe : 67 Core, 3 Platform, 11 App.

### Task 2 : préférences UI et choix du média

**Fichiers :**
- Modifier : `src/LockScreen.App/SettingsWindow.cs`
- Modifier : `src/LockScreen.App/LockScreen.App.csproj`

**Interfaces :**
- Contrôles indépendants : case fond noir ; case message + `TextBox` éditable ; bouton « Choisir un média… » et bouton « Retirer le média ».
- Le picker Avalonia accepte `.gif`, `.png`, `.jpg`, `.jpeg`; le chemin sélectionné est enregistré dans `LockOverlayMediaPath`.
- Ajouter `Avalonia.Labs.Gif` version `12.2.0`.

- [x] Ajouter les contrôles, initialisés depuis `CurrentSettings`; persister les valeurs dans `Save()` sans lier l’affichage du message au fond noir.
- [x] Utiliser le `StorageProvider` du top-level Avalonia pour ouvrir le picker ; annulation = aucun changement ; retrait = chemin vide.
- [x] Mettre à jour la documentation de validation pour les réglages et le picker.
- [ ] Dans la VM Windows, vérifier sélection/annulation/retrait de PNG/JPEG/GIF et persistance après relance.

### Task 3 : rendu multi-écrans et cycle de vie

**Fichiers :**
- Créer : `src/LockScreen.App/LockScreenOverlayService.cs`
- Modifier : `src/LockScreen.App/AppServices.cs`
- Modifier : `docs/tests/phase-2-app.md`

**Interfaces :**
- `LockScreenOverlayService.Update(LockState state, Settings settings)` affiche si au moins un élément est actif et `state == LockState.Blocked`.
- `LockScreenOverlayService.CloseAll()` ferme toutes les fenêtres ; appelé sur le thread UI lors de l’arrêt normal.
- Une fenêtre borderless/topmost par écran détecté ; fond noir ou transparent ; média centré en `Stretch.Uniform`, texte centré par-dessus.
- GIF via `Avalonia.Labs.Gif.GifImage` et `GifStreamSource.FromStream`; images statiques via `Bitmap`.
- Un média vide/manquant/illisible n’empêche ni le blocage ni l’affichage des autres éléments.

- [x] Ajouter un projet `tests/LockScreen.App.Tests` référençant App et Core, avec une factory de fenêtre injectable et des écrans factices; tester aucune option, chaque élément actif, combinaisons, transition hors `Blocked`, mises à jour répétées, ajout/retrait d’écran au cycle suivant et callback `Blocked` obsolète.
- [x] Créer les fenêtres d’overlay et disposer la source GIF (qui possède son flux) et les bitmaps au changement de média/fermeture; absorber les exceptions de chargement initial et de décodage par fenêtre pour préserver les autres couches et écrans.
- [x] Réconcilier un snapshot versionné sous `_gate` via `Dispatcher.UIThread`; sur le thread UI ignorer tout snapshot dont la version n’est pas la plus récente, puis fermer/créer les fenêtres selon les écrans du cycle. `EmergencyRelease` poste la fermeture sans l’attendre; `Dispose` fait la fermeture UI normale avant le shutdown.
- [ ] Dans la VM Windows, vérifier les combinaisons noir seul, message seul, média seul, noir+message+GIF, média manquant, un écran puis plusieurs écrans, déverrouillage et arrêt forcé.
- [x] Exécuter dans la VM Windows `dotnet build LockScreen.slnx -c Release` ; 0 avertissement/erreur. Après la stabilité de base, `dotnet test LockScreen.slnx -c Release --no-build` : 81 réussis, 0 échec.

## Auto-revue

- Couverture : migration/persistance en tâche 1 ; choix de fichier et édition du message en tâche 2 ; rendu, transitions et nettoyage en tâche 3.
- Aucun média de film n’est fourni ; le chemin ne pointe que vers un fichier choisi localement.
- Test Core = logique pure ; aucun test automatise le blocage réel. Tous les scénarios produit sont exécutés dans les VM uniquement.
- Les tâches sont séquentielles ; les propriétés de Task 1 sont consommées par Tasks 2 et 3.
