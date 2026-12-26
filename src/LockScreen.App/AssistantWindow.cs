using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using LockScreen.Core;
using System.Runtime.InteropServices;

namespace LockScreen.App;

/// <summary>
/// Assistant premier lancement (F1–F5), pure code : permissions d'abord (sans elles le hook ne
/// démarre pas sur macOS — chicken-and-egg résolu par l'ordre des étapes + RestartListening),
/// combinaison saisie deux fois, code saisi deux fois, aperçu caméra (1 fps, avertissement seul
/// si indisponible — jamais un blocage dur). La capture clavier passe par le hook global
/// (AppServices.SetCaptureSink) : source unique de mapping (SharpHookKeyMap), aucun caractère
/// comparé ni journalisé (F20). « Terminer » exige : permissions + hook actifs, combinaison et
/// code confirmés deux fois.
/// </summary>
public sealed class AssistantWindow : Window
{
    private enum Phase
    {
        Permissions,
        Combination1,
        Combination2,
        Code1,
        Code2,
    }

    private readonly AppServices _services;
    private readonly CombinationRecorder _recorder = new();
    private readonly CodeEntryBuffer _buffer = new();
    private readonly CancellationTokenSource _previewCts = new();

    private readonly TextBlock _permStatus;
    private readonly Button _openSettingsButton;
    private readonly Button _recheckButton;
    private readonly Image _preview;
    private readonly TextBlock _camStatus;
    private readonly TextBlock _combStatus;
    private readonly TextBlock _combDisplay;
    private readonly TextBlock _codeStatus;
    private readonly TextBlock _codeDisplay;
    private readonly Button _finishButton;

    private Phase _phase = Phase.Permissions;
    private IReadOnlyList<KeyId>? _combination1;
    private IReadOnlyList<KeyId>? _code1;
    private Bitmap? _previewBitmap;

    public AssistantWindow(AppServices services)
    {
        _services = services;

        Title = "LockScreen — Assistant de configuration";
        Width = 560;
        Height = 760;
        CanResize = false;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new StackPanel { Margin = new Thickness(20), Spacing = 12 };

        root.Children.Add(new TextBlock
        {
            Text = "Bienvenue dans LockScreen",
            FontSize = 18,
            FontWeight = Avalonia.Media.FontWeight.Bold,
        });
        root.Children.Add(new TextBlock
        {
            Text = "LockScreen bloque clavier et souris tout en laissant l'écran visible, et " +
                   "photographie les tentatives de déverrouillage. Configurons les secrets.",
            TextWrapping = TextWrapping.Wrap,
        });

        // --- Étape 1 : permissions ---
        root.Children.Add(new TextBlock { Text = "1. Permissions système", FontWeight = Avalonia.Media.FontWeight.Bold });
        _permStatus = new TextBlock { TextWrapping = TextWrapping.Wrap };
        root.Children.Add(_permStatus);

        var permButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _openSettingsButton = new Button { Content = "Ouvrir les réglages système" };
        _openSettingsButton.Click += (_, _) => OpenSystemSettings();
        _recheckButton = new Button { Content = "Revérifier" };
        _recheckButton.Click += async (_, _) => await RecheckAsync();
        permButtons.Children.Add(_openSettingsButton);
        permButtons.Children.Add(_recheckButton);
        root.Children.Add(permButtons);

        // --- Étape 2 : caméra ---
        root.Children.Add(new TextBlock { Text = "2. Caméra (aperçu)", FontWeight = Avalonia.Media.FontWeight.Bold });
        _preview = new Image { Height = 200, Stretch = Avalonia.Media.Stretch.Uniform };
        root.Children.Add(_preview);
        _camStatus = new TextBlock { Text = "Vérification…", TextWrapping = TextWrapping.Wrap };
        root.Children.Add(_camStatus);

        // --- Étape 3 : combinaison ---
        root.Children.Add(new TextBlock { Text = "3. Combinaison de déverrouillage (saisie deux fois)", FontWeight = Avalonia.Media.FontWeight.Bold });
        _combStatus = new TextBlock { Text = "Maintenez au moins 2 modificateurs (Maj, Ctrl, Alt, Super) puis appuyez sur une touche. Échap annule la capture.", TextWrapping = TextWrapping.Wrap };
        root.Children.Add(_combStatus);
        _combDisplay = new TextBlock { FontWeight = Avalonia.Media.FontWeight.Bold };
        root.Children.Add(_combDisplay);

        // --- Étape 4 : code ---
        root.Children.Add(new TextBlock { Text = "4. Code de déverrouillage (saisie deux fois)", FontWeight = Avalonia.Media.FontWeight.Bold });
        _codeStatus = new TextBlock { Text = "Tapez 4 à 32 touches de la ligne principale, puis Entrée. Échap efface la saisie en cours.", TextWrapping = TextWrapping.Wrap };
        root.Children.Add(_codeStatus);
        _codeDisplay = new TextBlock { FontWeight = Avalonia.Media.FontWeight.Bold };
        root.Children.Add(_codeDisplay);

        // --- Terminer ---
        _finishButton = new Button { Content = "Terminer la configuration", IsEnabled = false, HorizontalAlignment = HorizontalAlignment.Left };
        _finishButton.Click += (_, _) => Finish();
        root.Children.Add(_finishButton);

        Content = new ScrollViewer { Content = root };

        // Primitives de capture (thread UI uniquement : les événements du hook sont postés)
        _recorder.Completed += OnCombinationCaptured;
        _recorder.IncompleteKey += () => _combStatus.Text = "Pas assez de modificateurs : maintenez-en au moins 2, puis une touche.";
        _recorder.Cancelled += () => _combStatus.Text = "Capture annulée (Échap). Maintenez 2 modificateurs puis une touche.";

        _buffer.Submitted += OnCodeSubmitted;
        _buffer.Cleared += () => _codeStatus.Text = "Saisie effacée (Échap). Tapez le code puis Entrée.";
        _buffer.RejectedKey += () => _codeStatus.Text = "Touche ignorée : modificateurs et touches hors ligne principale non acceptés.";

        Closed += OnClosed;
        Loaded += async (_, _) => await InitializeAsync();
    }

    private async Task InitializeAsync()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            _permStatus.Text = "Le blocage clavier/souris n'est pas disponible sur cette plateforme " +
                               "(Linux X11 : phase 4). L'assistant ne peut pas capturer de touches ici.";
            return;
        }

        // Caméra : aperçu 1 fps si disponible, avertissement seul sinon (jamais un blocage dur)
        _ = Task.Run(async () =>
        {
            try
            {
                bool available = await _services.Camera.IsAvailableAsync(_previewCts.Token);
                Dispatcher.UIThread.Post(() =>
                {
                    if (available)
                    {
                        _camStatus.Text = "Caméra disponible — aperçu ci-dessus.";
                        _ = PreviewLoopAsync();
                    }
                    else
                    {
                        _camStatus.Text = "Caméra indisponible : les photos de tentatives ne pourront pas être prises. " +
                                          "Vous pouvez quand même terminer la configuration (la photosensité restera activable plus tard dans les réglages).";
                    }
                });
            }
            catch (OperationCanceledException)
            {
                // fenêtre fermée : rien à faire
            }
            catch (Exception)
            {
                Dispatcher.UIThread.Post(() => _camStatus.Text = "Caméra : vérification impossible (erreur). Avertissement seulement.");
            }
        });

        // Permissions : accordées ⇒ démarrage du hook ⇒ capture possible immédiatement
        await RecheckAsync();
    }

    private void OpenSystemSettings()
    {
        _services.Permissions.OpenSystemSettings(PermissionKind.Accessibility);
        _services.Permissions.OpenSystemSettings(PermissionKind.InputMonitoring);
    }

    private async Task RecheckAsync()
    {
        var status = _services.Permissions.Check();
        if (status != PermissionStatus.Granted)
        {
            _permStatus.Text = status == PermissionStatus.Denied
                ? "Permissions refusées : accordez Accessibilité et Input Monitoring à LockScreen dans les réglages système, puis « Revérifier »."
                : "Permissions inconnues : cliquez « Revérifier » après avoir accordé Accessibilité et Input Monitoring.";
            return;
        }

        bool listening = await _services.RestartListeningAsync();
        if (!listening)
        {
            _permStatus.Text = "Permissions accordées mais le hook clavier/souris n'a pas pu démarrer. Réessayez « Revérifier ».";
            return;
        }

        _permStatus.Text = "Permissions accordées, écoute clavier/souris active.";
        if (_phase == Phase.Permissions)
        {
            _phase = Phase.Combination1;
            // capture clavier possible dès maintenant (hook actif) : combinaison puis code
            _services.SetCaptureSink(OnCapturedInput);
            _combStatus.Text = "1re saisie : maintenez au moins 2 modificateurs (Maj, Ctrl, Alt, Super) puis appuyez sur une touche.";
        }
    }

    /// <summary>
    /// Sink de capture branché sur le hook global : appelé depuis le thread consommateur,
    /// tout est posté sur le thread UI (primitives non thread-safe, ordre des événements préservé).
    /// </summary>
    private void OnCapturedInput(InputEvent e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            switch (_phase)
            {
                case Phase.Combination1:
                case Phase.Combination2:
                    _recorder.Feed(e);
                    break;
                case Phase.Code1:
                case Phase.Code2:
                    _buffer.Feed(e);
                    break;
            }
        });
    }

    private void OnCombinationCaptured(IReadOnlyList<KeyId> sequence)
    {
        if (_phase == Phase.Combination1)
        {
            _combination1 = sequence;
            _phase = Phase.Combination2;
            _combDisplay.Text = "Capturée : " + KeyName.DescribeSequence(sequence);
            _combStatus.Text = "2e saisie : rejouez la même combinaison pour confirmer.";
            return;
        }

        if (_phase == Phase.Combination2)
        {
            if (_combination1 is { } first && first.SequenceEqual(sequence))
            {
                _combStatus.Text = "Combinaison confirmée.";
                EnterCodePhase();
            }
            else
            {
                _combination1 = null;
                _combDisplay.Text = string.Empty;
                _phase = Phase.Combination1;
                _combStatus.Text = "Les deux saisies diffèrent — recommencez la 1re saisie.";
            }
        }
    }

    private void EnterCodePhase()
    {
        _phase = Phase.Code1;
        _codeStatus.Text = "1re saisie : tapez 4 à 32 touches de la ligne principale, puis Entrée.";
        // le sink reste branché (phase Code1/Code2 prise en charge par OnCapturedInput)
    }

    private void OnCodeSubmitted(IReadOnlyList<KeyId> code)
    {
        if (!SecretRules.IsValidCode(code))
        {
            _codeStatus.Text = "Code invalide : 4 à 32 touches de la ligne principale requises. Recommencez la saisie.";
            return;
        }

        if (_phase == Phase.Code1)
        {
            _code1 = code;
            _phase = Phase.Code2;
            _codeDisplay.Text = $"{code.Count} touches capturées.";
            _codeStatus.Text = "2e saisie : rejouez le même code, puis Entrée, pour confirmer.";
            return;
        }

        if (_phase == Phase.Code2)
        {
            if (_code1 is { } first && first.SequenceEqual(code))
            {
                _codeStatus.Text = "Code confirmé.";
                _codeDisplay.Text = "Code confirmé.";
                _finishButton.IsEnabled = true;
            }
            else
            {
                _code1 = null;
                _codeDisplay.Text = string.Empty;
                _phase = Phase.Code1;
                _codeStatus.Text = "Les deux codes diffèrent — recommencez la 1re saisie.";
            }
        }
    }

    private void Finish()
    {
        if (_combination1 is not { } combination || _code1 is not { } code)
        {
            return; // gardé par IsEnabled, vérifié quand même
        }

        _services.SetCaptureSink(null);
        _services.CompleteAssistantConfiguration(combination, code);
        Close();
    }

    private async Task PreviewLoopAsync()
    {
        try
        {
            while (!_previewCts.IsCancellationRequested)
            {
                byte[]? jpeg = await _services.Camera.CaptureJpegAsync(_previewCts.Token);
                if (jpeg is not null)
                {
                    Bitmap bitmap;
                    using (var stream = new MemoryStream(jpeg))
                    {
                        bitmap = new Bitmap(stream); // décodage immédiat (API sondée)
                    }

                    Dispatcher.UIThread.Post(() =>
                    {
                        var old = _preview.Source as Bitmap;
                        _preview.Source = bitmap;
                        _previewBitmap = bitmap;
                        old?.Dispose();
                    });
                }

                await Task.Delay(1000, _previewCts.Token); // 1 fps
            }
        }
        catch (OperationCanceledException)
        {
            // fenêtre fermée : sortie propre
        }
        catch (Exception)
        {
            // aperçu best effort : une erreur coupe la boucle sans jamais toucher au reste
        }
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _services.SetCaptureSink(null);
        _previewCts.Cancel();
        _previewCts.Dispose();
        _previewBitmap?.Dispose();
    }
}