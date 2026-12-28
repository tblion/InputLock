# LockScreen — consignes agent

## Vérification

- Exécuter tests, diagnostics et validations produit uniquement dans une VM Parallels adaptée, jamais sur l’hôte. Si elle est indisponible ou ne démarre pas, signaler le blocage au lieu de basculer sur l’hôte.
- VM macOS de validation : `OS X`, compte `parralel`. Les identifiants locaux sont dans `vm.md`, ignoré par Git ; ne pas les recopier dans des fichiers suivis, des logs ou les réponses.
- Pour valider une modification dans la VM, remplacer et relancer l’application LockScreen existante sans demander d’autorisation intermédiaire ; éviter de multiplier les versions et préserver une sauvegarde restaurable. Traiter les éventuelles demandes d’autorisations système nécessaires.
- Les tests C# sont temporairement désactivés par consigne utilisateur : ne pas lancer `dotnet test` avant leur réactivation.
- Build Release dans la VM : `dotnet build LockScreen.slnx -c Release`. Lancer l’application : `dotnet run --project src/LockScreen.App/LockScreen.App.csproj -c Release --no-build`.
- Les tests automatisés ne doivent pas activer le blocage réel. Pour les scénarios manuels, suivre `docs/tests/phase-2-app.md`, ne jamais consigner les touches du code ou de la combinaison et garder un moyen immédiat de récupérer la VM.

## Architecture à préserver

- `LockScreen.slnx` regroupe l’application, le cœur, la plateforme et les projets de tests. `Directory.Build.props` active nullable, implicit usings et warnings-as-errors.
- `src/LockScreen.App` est une application Avalonia tray-only : `Program.cs` démarre le lifetime desktop et `App.cs` configure l’arrêt explicite, sans fenêtre principale au démarrage.
- `src/LockScreen.Core` reste indépendant de l’OS. Les intégrations clavier/caméra sont dans `src/LockScreen.Platform`; `src/LockScreen.Platform.WinRT` est Windows-only et n’est référencé par l’App que sous Windows.
- LockScreen ne verrouille pas la session OS. Sous Windows et macOS, un verrouillage système arrête l’écoute clavier/souris sans effacer l’état LockScreen ; le retour à la session authentifiée relance l’écoute puis libère LockScreen. Le code et la combinaison restent des moyens de déverrouillage direct.
