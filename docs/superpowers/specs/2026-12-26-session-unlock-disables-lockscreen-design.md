# Déverrouillage de LockScreen au retour de session système

## Intention

Le blocage de LockScreen ne doit plus se terminer après une durée maximale. Sous Windows, l’utilisateur peut verrouiller la session du système (Windows+L ou le bouton Verrouiller après Ctrl+Alt+Suppr) ; lorsque Windows signale le retour à une session authentifiée, LockScreen désactive automatiquement son blocage, sans demander une seconde saisie. Le code et la combinaison propres à LockScreen restent des moyens alternatifs de déverrouillage direct.

## Approche retenue

Observer les événements de verrouillage et déverrouillage Windows via `Microsoft.Win32.SystemEvents.SessionSwitch`. Au verrouillage de session, cesser de supprimer les entrées sans quitter l’état LockScreen : l’écran sécurisé Windows doit recevoir le mot de passe/PIN. Au retour de session, faire sortir la machine d’état de LockScreen par son chemin normal (`UnblockRequested`).

Sur macOS, écouter `com.apple.screenIsLocked` et `com.apple.screenIsUnlocked` depuis `NSDistributedNotificationCenter`, via un processus `osascript` JXA dédié, puis publier les mêmes événements que le moniteur Windows. Le processus ne lit aucune entrée utilisateur : il observe uniquement les notifications système déjà validées dans la VM. Le retour d’une session authentifiée libère LockScreen par le même chemin Core.

Les autres options ne conviennent pas : conserver une durée maximale contredirait la demande ; demander le code LockScreen après le mot de passe système imposerait une double authentification non souhaitée ; tenter de lire le mot de passe système est hors de portée et ne doit pas être fait.

## Portée

- Retirer la durée maximale de l’interface et neutraliser le timer de déverrouillage automatique pour les installations existantes comme nouvelles.
- Préserver le paramètre sérialisé existant si nécessaire à la compatibilité des fichiers `settings.json`, mais ne plus l’utiliser pour libérer le blocage.
- À la notification fiable de retour de session Windows, désactiver LockScreen automatiquement si son état est bloqué ou en attente de déverrouillage.
- À la notification système de verrouillage, arrêter l’écoute globale clavier/souris tout en conservant l’état LockScreen bloqué ; l’OS gère l’authentification sans observation ou suppression d’entrée par LockScreen.
- À la notification de verrouillage du système, cesser entièrement l’écoute globale clavier/souris avant l’écran d’authentification. Conserver l’état LockScreen bloqué, mais ne plus transmettre d’événement d’entrée à la machine d’état ni aux captures de code/combinaison/photos.
- À la notification de déverrouillage du système, redémarrer l’écoute globale, purger/terminer d’abord les événements en attente du cycle verrouillé, puis libérer LockScreen par la transition Core normale. Un événement d’unlock reçu à l’état Libre ne doit pas créer de transition parasite.
- Annuler le compte à rebours LockScreen si la session système est verrouillée avant son terme afin qu’il ne bloque pas l’utilisateur après le retour.
- Garder le déverrouillage par code et combinaison LockScreen, ainsi que les autres réglages inchangés.
- Mettre à jour la documentation française et anglaise ; valider le comportement par build et scénarios produit Windows/macOS, sans exécuter les tests C# tant qu’ils sont désactivés dans les consignes du dépôt.

## Contraintes et non-objectifs

- Ne jamais observer, capturer ou valider le mot de passe Windows/macOS ; l’authentification appartient à l’OS.
- Ctrl+Alt+Suppr est une séquence sécurisée Windows et n’est pas un mécanisme d’intégration applicatif. Windows+L ou l’action Verrouiller du menu Ctrl+Alt+Suppr verrouille la session Windows ; l’app attend ensuite l’événement OS de déverrouillage.
- Le verrouillage système doit arrêter l’écoute clavier/souris afin que LockScreen n’observe ni ne supprime les entrées d’authentification.
- Linux reste hors du périmètre de verrouillage pris en charge.
- Le listener doit démarrer après l’abonnement des handlers d’`AppServices`, s’arrêter proprement avec l’application et ne pas bloquer le thread UI.
- Le listener macOS enregistre les deux observateurs, lit l’état courant (`CGSessionCopyCurrentDictionary`), émet `LOCKED`, `UNLOCKED` ou `UNKNOWN`, puis envoie `READY`. L’état initial `UNKNOWN` est traité comme indisponible et ne démarre pas le hook. Aucun hook d’entrée n’est démarré avant le handshake ; les notifications ultérieures restent observables.
- Si le listener macOS échoue au démarrage ou devient indisponible, ne jamais capturer d’entrées de l’écran système : arrêter l’écoute globale, annuler `Countdown`, utiliser `OnSystemSessionUnlocked()` uniquement dans `Blocked`/`AwaitRelease`, garder `Free`/`NotConfigured` inchangés, puis afficher un avertissement. Ne pas redémarrer le hook automatiquement ; relancer l’application rétablit l’observation.
- Le processus JXA ne doit ni enregistrer ni transmettre de saisies clavier, code, combinaison ou mot de passe.

## Décisions laissées à l’implémentation

Le moniteur expose `StartAsync(CancellationToken)` et ne s’abonne qu’après le câblage des handlers d’`AppServices`. Windows branche `SystemEvents.SessionSwitch` dans `StartAsync`, pas dans le constructeur. macOS attend le handshake JXA et publie l’état initial avant `READY`. Après `READY`, le hook ne démarre que si l’état initial est `UNLOCKED` et aucun `LOCKED` n’a été observé depuis ; `LOCKED` maintient le garde et le hook arrêté, `UNKNOWN` utilise le repli indisponible. Si le redémarrage du hook échoue après l’unlock, garder le hook arrêté, libérer Core via `OnSystemSessionUnlocked()` si nécessaire et afficher un avertissement ; le listener reste actif pour une nouvelle tentative lors d’un prochain retour de session. Arrêter et réaper le processus JXA lors de la fermeture. Sérialiser les transitions lock/unlock et le démarrage/arrêt du hook ; ignorer les événements d’entrée du cycle OS verrouillé. Un événement dupliqué ou reçu à l’état libre doit être sans effet.
