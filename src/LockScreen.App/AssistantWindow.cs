using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Themes.Fluent;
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
    private sealed class PermissionRow
    {
        public PermissionRow(PermissionKind kind, TextBlock statusText, Button openButton)
        {
            Kind = kind;
            StatusText = statusText;
            OpenButton = openButton;
        }

        public PermissionKind Kind { get; }
        public TextBlock StatusText { get; }
        public Button OpenButton { get; }
        public PermissionStatus Status { get; set; } = PermissionStatus.Unknown;
    }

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
    private readonly TextBlock _permBadge;
    private readonly Button _recheckButton;
    private readonly TextBlock _hookStatus;
    private readonly List<PermissionRow> _permissionRows = new();
    private readonly DispatcherTimer _permissionRefreshTimer = new()
    {
        Interval = TimeSpan.FromSeconds(1),
    };
    private readonly Image _preview;
    private readonly TextBlock _previewPlaceholder;
    private readonly TextBlock _camStatus;
    private readonly TextBlock _cameraBadge;
    private readonly TextBlock _combStatus;
    private readonly TextBlock _combDisplay;
    private readonly TextBlock _combinationBadge;
    private readonly TextBlock _codeStatus;
    private readonly TextBlock _codeDisplay;
    private readonly TextBlock _codeBadge;
    private readonly Button _finishButton;
    private readonly TextBlock _finishHint;

    private Phase _phase = Phase.Permissions;
    private IReadOnlyList<KeyId>? _combination1;
    private IReadOnlyList<KeyId>? _code1;
    private Bitmap? _previewBitmap;
    private bool _isRechecking;

    public AssistantWindow(AppServices services)
    {
        _services = services;
        Styles.Add(new FluentTheme());

        Title = "LockScreen — Assistant de configuration";
        Width = 560;
        Height = 760;
        MinWidth = 540;
        MinHeight = 520;
        CanResize = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = CanvasBrush;

        var root = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(new GridLength(1, GridUnitType.Star)),
                new RowDefinition(GridLength.Auto),
            },
        };

        var heading = new StackPanel
        {
            Margin = new Thickness(20, 18, 20, 12),
            Spacing = 5,
        };
        heading.Children.Add(new TextBlock
        {
            Text = "LOCKSCREEN  /  PREMIÈRE CONFIGURATION",
            FontSize = 10,
            FontWeight = FontWeight.Bold,
            Foreground = AccentBrush,
        });
        heading.Children.Add(new TextBlock
        {
            Text = "Bienvenue dans LockScreen",
            FontSize = 25,
            FontWeight = FontWeight.SemiBold,
            Foreground = HeadingBrush,
        });
        heading.Children.Add(new TextBlock
        {
            Text = "Le verrouillage reste indisponible tant que la configuration n’est pas terminée.",
            FontSize = 12,
            Foreground = MutedBrush,
            TextWrapping = TextWrapping.Wrap,
        });
        root.Children.Add(heading);

        var content = new StackPanel
        {
            Margin = new Thickness(20, 0, 20, 12),
            Spacing = 0,
        };

        // --- Étape 1 : permissions ---
        _permBadge = CreateBadgeText("À VÉRIFIER");
        _permStatus = CreateBodyText("Ces états sont actualisés automatiquement chaque seconde.");
        _hookStatus = CreateBodyText("Écoute clavier/souris : vérification en cours…");
        var permissionDetails = new StackPanel { Spacing = 8 };
        permissionDetails.Children.Add(CreatePermissionRow(
            PermissionKind.Accessibility,
            "Accessibilité",
            "Autorise le contrôle clavier et souris.",
            out _));
        permissionDetails.Children.Add(CreatePermissionRow(
            PermissionKind.InputMonitoring,
            "Surveillance de la saisie",
            "Autorise l’écoute des événements clavier.",
            out _));
        permissionDetails.Children.Add(CreatePermissionRow(
            PermissionKind.Camera,
            "Autorisation Caméra",
            "État de l’accès système à la caméra.",
            out _));
        permissionDetails.Children.Add(_hookStatus);
        _recheckButton = CreateLinkButton("Revérifier l’écoute");
        _recheckButton.Click += async (_, _) => await RecheckAsync();
        permissionDetails.Children.Add(_recheckButton);
        content.Children.Add(CreateStepSection(
            "ÉTAPE 1 · ACCÈS",
            "Autorisations système",
            _permBadge,
            _permStatus,
            permissionDetails));

        // --- Étape 2 : caméra ---
        _cameraBadge = CreateBadgeText("VÉRIFICATION");
        _camStatus = CreateBodyText("Vérification de la caméra en cours…");
        _preview = new Image { Stretch = Avalonia.Media.Stretch.UniformToFill };
        _previewPlaceholder = new TextBlock
        {
            Text = "Vérification…",
            FontSize = 11,
            Foreground = Brushes.White,
            TextAlignment = TextAlignment.Center,
            TextWrapping = TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(8),
        };
        var previewContent = new Grid { ClipToBounds = true };
        previewContent.Children.Add(_preview);
        previewContent.Children.Add(_previewPlaceholder);
        var previewFrame = new Border
        {
            Width = 120,
            Height = 72,
            Background = PreviewBrush,
            CornerRadius = new CornerRadius(7),
            ClipToBounds = true,
            Child = previewContent,
            VerticalAlignment = VerticalAlignment.Top,
        };
        var cameraDetails = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(new GridLength(1, GridUnitType.Star)),
                new ColumnDefinition(GridLength.Auto),
            },
            ColumnSpacing = 12,
        };
        Grid.SetColumn(_camStatus, 0);
        Grid.SetColumn(previewFrame, 1);
        cameraDetails.Children.Add(_camStatus);
        cameraDetails.Children.Add(previewFrame);
        content.Children.Add(CreateStepSection(
            "ÉTAPE 2 · CAMÉRA",
            "Vérifier l’aperçu",
            _cameraBadge,
            cameraDetails));

        // --- Étape 3 : combinaison ---
        _combinationBadge = CreateBadgeText("EN ATTENTE");
        _combStatus = CreateBodyText(
            "Maintenez au moins 2 modificateurs (Maj, Ctrl, Alt, Super) puis appuyez sur une touche. Échap annule la capture.");
        _combDisplay = CreateBodyText("Les touches de la combinaison ne s’affichent pas.");
        content.Children.Add(CreateStepSection(
            "ÉTAPE 3 · COMBINAISON",
            "Créer la combinaison",
            _combinationBadge,
            _combStatus,
            CreateInfoBox(_combDisplay)));

        // --- Étape 4 : code ---
        _codeBadge = CreateBadgeText("EN ATTENTE");
        _codeStatus = CreateBodyText(
            "Tapez 4 à 32 touches de la ligne principale, puis Entrée. Échap efface la saisie en cours.");
        _codeDisplay = CreateBodyText("Le code reste masqué.");
        content.Children.Add(CreateStepSection(
            "ÉTAPE 4 · CODE",
            "Définir le code",
            _codeBadge,
            _codeStatus,
            CreateInfoBox(_codeDisplay)));

        var scroll = new ScrollViewer
        {
            Content = content,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Visible,
        };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);

        // --- Terminer ---
        _finishButton = new Button
        {
            Content = "Terminer la configuration",
            IsEnabled = false,
            Width = 188,
            MinHeight = 42,
            Padding = new Thickness(12, 8),
            HorizontalAlignment = HorizontalAlignment.Right,
            HorizontalContentAlignment = HorizontalAlignment.Center,
            Background = AccentBrush,
            Foreground = Brushes.White,
            BorderThickness = new Thickness(0),
            CornerRadius = new CornerRadius(8),
        };
        _finishButton.Click += (_, _) => Finish();
        _finishHint = CreateBodyText("Disponible après confirmation du code.");
        _finishHint.FontSize = 10;
        _finishHint.Foreground = HintBrush;

        var privacyNote = CreateBodyText("Le code et la combinaison ne sont pas affichés.");
        privacyNote.FontSize = 11;
        var footerText = new StackPanel
        {
            Spacing = 2,
            VerticalAlignment = VerticalAlignment.Center,
        };
        footerText.Children.Add(privacyNote);
        footerText.Children.Add(_finishHint);
        var footerContent = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(new GridLength(1, GridUnitType.Star)),
                new ColumnDefinition(GridLength.Auto),
            },
            ColumnSpacing = 16,
            Margin = new Thickness(20, 12, 20, 16),
        };
        footerContent.Children.Add(footerText);
        Grid.SetColumn(_finishButton, 1);
        footerContent.Children.Add(_finishButton);

        var footer = new Border
        {
            Background = Brushes.White,
            BorderBrush = CardBorderBrush,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = footerContent,
        };
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);

        Content = root;

        // Primitives de capture (thread UI uniquement : les événements du hook sont postés)
        _recorder.Completed += OnCombinationCaptured;
        _recorder.IncompleteKey += () => _combStatus.Text = "Pas assez de modificateurs : maintenez-en au moins 2, puis une touche.";
        _recorder.Cancelled += () => _combStatus.Text = "Capture annulée (Échap). Maintenez 2 modificateurs puis une touche.";

        _buffer.Submitted += OnCodeSubmitted;
        _buffer.Cleared += () => _codeStatus.Text = "Saisie effacée (Échap). Tapez le code puis Entrée.";
        _buffer.RejectedKey += () => _codeStatus.Text = "Touche ignorée : modificateurs et touches hors ligne principale non acceptés.";

        _permissionRefreshTimer.Tick += (_, _) =>
        {
            if (!_isRechecking)
            {
                RefreshPermissionRows();
            }
        };
        Closed += OnClosed;
        Loaded += async (_, _) => await InitializeAsync();
    }

    private static readonly IBrush CanvasBrush = new SolidColorBrush(Color.Parse("#F3F5F8"));
    private static readonly IBrush AccentBrush = new SolidColorBrush(Color.Parse("#2767A8"));
    private static readonly IBrush HeadingBrush = new SolidColorBrush(Color.Parse("#17212B"));
    private static readonly IBrush MutedBrush = new SolidColorBrush(Color.Parse("#687787"));
    private static readonly IBrush HintBrush = new SolidColorBrush(Color.Parse("#8A949F"));
    private static readonly IBrush CardBorderBrush = new SolidColorBrush(Color.Parse("#DCE3EA"));
    private static readonly IBrush BadgeBrush = new SolidColorBrush(Color.Parse("#E9F2FA"));
    private static readonly IBrush InfoBrush = new SolidColorBrush(Color.Parse("#F8FAFC"));
    private static readonly IBrush PreviewBrush = new SolidColorBrush(Color.Parse("#17212B"));

    private static TextBlock CreateBadgeText(string text) => new()
    {
        Text = text,
        FontSize = 10,
        FontWeight = FontWeight.SemiBold,
        Foreground = AccentBrush,
        TextWrapping = TextWrapping.Wrap,
    };

    private static TextBlock CreateBodyText(string text) => new()
    {
        Text = text,
        FontSize = 12,
        Foreground = MutedBrush,
        TextWrapping = TextWrapping.Wrap,
    };

    private static Button CreateLinkButton(string text) => new()
    {
        Content = text,
        Padding = new Thickness(0, 4),
        MinHeight = 28,
        Background = Brushes.Transparent,
        Foreground = AccentBrush,
        BorderThickness = new Thickness(0),
        HorizontalAlignment = HorizontalAlignment.Left,
    };

    private Border CreatePermissionRow(
        PermissionKind kind,
        string title,
        string description,
        out TextBlock statusText)
    {
        statusText = CreateBadgeText("VÉRIFICATION…");
        var statusBadge = new Border
        {
            Background = BadgeBrush,
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(9, 5),
            MinWidth = 100,
            Child = statusText,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var openButton = CreateLinkButton("Ouvrir");
        openButton.MinWidth = 76;
        openButton.IsEnabled = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
        openButton.Click += (_, _) => OpenSystemSettings(kind);
        _permissionRows.Add(new PermissionRow(kind, statusText, openButton));

        var rowContent = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(new GridLength(1, GridUnitType.Star)),
                new ColumnDefinition(GridLength.Auto),
                new ColumnDefinition(GridLength.Auto),
            },
            ColumnSpacing = 10,
        };
        var copy = new StackPanel { Spacing = 2 };
        copy.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 12,
            FontWeight = FontWeight.SemiBold,
            Foreground = HeadingBrush,
        });
        copy.Children.Add(new TextBlock
        {
            Text = description,
            FontSize = 10,
            Foreground = MutedBrush,
            TextWrapping = TextWrapping.Wrap,
        });
        rowContent.Children.Add(copy);
        Grid.SetColumn(statusBadge, 1);
        rowContent.Children.Add(statusBadge);
        Grid.SetColumn(openButton, 2);
        rowContent.Children.Add(openButton);

        return new Border
        {
            Background = InfoBrush,
            BorderBrush = CardBorderBrush,
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(10, 8),
            Child = rowContent,
        };
    }

    private static Border CreateInfoBox(Control content) => new()
    {
        Background = InfoBrush,
        BorderBrush = CardBorderBrush,
        BorderThickness = new Thickness(1),
        CornerRadius = new CornerRadius(7),
        Padding = new Thickness(12, 7),
        Child = content,
    };

    private static Border CreateStepSection(string eyebrow, string title, TextBlock badge, params Control[] details)
    {
        var header = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(new GridLength(1, GridUnitType.Star)),
                new ColumnDefinition(GridLength.Auto),
            },
        };
        header.Children.Add(new TextBlock
        {
            Text = eyebrow,
            FontSize = 10,
            FontWeight = FontWeight.Bold,
            Foreground = AccentBrush,
            VerticalAlignment = VerticalAlignment.Center,
        });

        var badgeBorder = new Border
        {
            Background = BadgeBrush,
            CornerRadius = new CornerRadius(7),
            Padding = new Thickness(10, 5),
            MinWidth = 135,
            Child = badge,
        };
        Grid.SetColumn(badgeBorder, 1);
        header.Children.Add(badgeBorder);

        var sectionContent = new StackPanel { Spacing = 8 };
        sectionContent.Children.Add(header);
        sectionContent.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 16,
            FontWeight = FontWeight.SemiBold,
            Foreground = HeadingBrush,
            TextWrapping = TextWrapping.Wrap,
        });
        foreach (var detail in details)
        {
            sectionContent.Children.Add(detail);
        }

        return new Border
        {
            Padding = new Thickness(14),
            Margin = new Thickness(0, 0, 0, 12),
            CornerRadius = new CornerRadius(12),
            BorderThickness = new Thickness(1),
            BorderBrush = CardBorderBrush,
            Background = Brushes.White,
            Child = sectionContent,
        };
    }

    private async Task InitializeAsync()
    {
        RefreshPermissionRows();
        _permissionRefreshTimer.Start();

        if (RuntimeInformation.IsOSPlatform(OSPlatform.Linux))
        {
            _hookStatus.Text = "Le blocage clavier/souris n'est pas disponible sur Linux X11.";
            _previewPlaceholder.Text = "Aperçu indisponible";
            _cameraBadge.Text = "INDISPONIBLE";
            _camStatus.Text = "La caméra ne peut pas être vérifiée sur cette plateforme.";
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
                        _cameraBadge.Text = "APERÇU OK";
                        _camStatus.Text = "Caméra disponible — aperçu ci-dessus.";
                        _previewPlaceholder.Text = "Aperçu en cours…";
                        _ = PreviewLoopAsync();
                    }
                    else
                    {
                        _cameraBadge.Text = "APERÇU INDISPONIBLE";
                        _previewPlaceholder.Text = "Aucun aperçu";
                        _camStatus.Text = "Aucun aperçu n’a pu être ouvert. Consultez séparément l’autorisation Caméra ci-dessus : " +
                                          "cette vérification ne distingue pas un accès refusé d’un périphérique absent. " +
                                          "La caméra reste facultative pour terminer la configuration.";
                    }
                });
            }
            catch (OperationCanceledException)
            {
                // fenêtre fermée : rien à faire
            }
            catch (Exception)
            {
                Dispatcher.UIThread.Post(() =>
                {
                    _cameraBadge.Text = "À VÉRIFIER";
                    _previewPlaceholder.Text = "Aperçu indisponible";
                    _camStatus.Text = "Caméra : vérification impossible (erreur). Avertissement seulement.";
                });
            }
        });

        // Permissions : accordées ⇒ démarrage du hook ⇒ capture possible immédiatement
        await RecheckAsync();
    }

    private void OpenSystemSettings(PermissionKind kind) => _services.Permissions.OpenSystemSettings(kind);

    private void RefreshPermissionRows()
    {
        bool supportsIndividualChecks = RuntimeInformation.IsOSPlatform(OSPlatform.OSX);
        foreach (var row in _permissionRows)
        {
            row.Status = _services.CheckPermission(row.Kind);
            row.StatusText.Text = supportsIndividualChecks
                ? row.Status switch
                {
                    PermissionStatus.Granted => "Accordée",
                    PermissionStatus.Denied => "Refusée",
                    _ => "Inconnue",
                }
                : "Non vérifiable ici";
            row.OpenButton.IsEnabled = supportsIndividualChecks;
            row.OpenButton.Content = supportsIndividualChecks ? "Ouvrir" : "Indisponible";
        }

        if (!supportsIndividualChecks)
        {
            _permBadge.Text = "NON VÉRIFIABLE";
            _permStatus.Text = "LockScreen ne peut pas lire séparément ces états sur cette plateforme.";
            return;
        }

        var accessibility = _permissionRows.Find(row => row.Kind == PermissionKind.Accessibility)?.Status
                            ?? PermissionStatus.Unknown;
        var inputMonitoring = _permissionRows.Find(row => row.Kind == PermissionKind.InputMonitoring)?.Status
                              ?? PermissionStatus.Unknown;
        if (accessibility == PermissionStatus.Granted && inputMonitoring == PermissionStatus.Granted)
        {
            _permBadge.Text = "ACCÈS REQUIS OK";
        }
        else if (accessibility == PermissionStatus.Denied || inputMonitoring == PermissionStatus.Denied)
        {
            _permBadge.Text = "ACTION REQUISE";
        }
        else
        {
            _permBadge.Text = "À VÉRIFIER";
        }

        _permStatus.Text = "Les trois autorisations sont consultées sans ouvrir de demande système.";
    }

    private async Task RecheckAsync()
    {
        if (_isRechecking)
        {
            return;
        }

        _isRechecking = true;
        try
        {
            var status = _services.Permissions.Check();
            if (status != PermissionStatus.Granted)
            {
                _hookStatus.Text = status == PermissionStatus.Denied
                    ? "Écoute inactive : accordez Accessibilité et Surveillance de la saisie."
                    : "Écoute inactive : l’état des autorisations doit être vérifié.";
                RefreshPermissionRows();
                return;
            }

            bool listening = await _services.RestartListeningAsync();
            if (!listening)
            {
                _hookStatus.Text = "L’écoute clavier/souris n’a pas pu démarrer. Réessayez.";
                RefreshPermissionRows();
                return;
            }

            _hookStatus.Text = "Écoute clavier/souris active.";
            RefreshPermissionRows();
            if (_phase == Phase.Permissions)
            {
                _phase = Phase.Combination1;
                // capture clavier possible dès maintenant (hook actif) : combinaison puis code
                _services.SetCaptureSink(OnCapturedInput);
                _combinationBadge.Text = "À SAISIR";
                _combStatus.Text = "1re saisie : maintenez au moins 2 modificateurs (Maj, Ctrl, Alt, Super) puis appuyez sur une touche.";
            }
        }
        finally
        {
            _isRechecking = false;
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
            _combinationBadge.Text = "À CONFIRMER";
            _combDisplay.Text = "Première saisie reçue. Rejouez la combinaison pour confirmer.";
            _combStatus.Text = "2e saisie : rejouez la même combinaison pour confirmer.";
            return;
        }

        if (_phase == Phase.Combination2)
        {
            if (_combination1 is { } first && first.SequenceEqual(sequence))
            {
                _combinationBadge.Text = "CONFIRMÉ";
                _combStatus.Text = "Combinaison confirmée.";
                _combDisplay.Text = "Les deux saisies correspondent.";
                EnterCodePhase();
            }
            else
            {
                _combination1 = null;
                _combinationBadge.Text = "À REFAIRE";
                _combDisplay.Text = "Les deux saisies diffèrent. Aucune touche n’est affichée.";
                _phase = Phase.Combination1;
                _combStatus.Text = "Les deux saisies diffèrent — recommencez la 1re saisie.";
            }
        }
    }

    private void EnterCodePhase()
    {
        _phase = Phase.Code1;
        _codeBadge.Text = "À SAISIR";
        _codeStatus.Text = "1re saisie : tapez 4 à 32 touches de la ligne principale, puis Entrée.";
        // le sink reste branché (phase Code1/Code2 prise en charge par OnCapturedInput)
    }

    private void OnCodeSubmitted(IReadOnlyList<KeyId> code)
    {
        if (!SecretRules.IsValidCode(code))
        {
            _codeBadge.Text = "À REFAIRE";
            _codeStatus.Text = "Code invalide : 4 à 32 touches de la ligne principale requises. Recommencez la saisie.";
            return;
        }

        if (_phase == Phase.Code1)
        {
            _code1 = code;
            _phase = Phase.Code2;
            _codeBadge.Text = "À CONFIRMER";
            _codeDisplay.Text = $"{new string('•', Math.Min(code.Count, 12))}  ·  {code.Count} touches capturées.";
            _codeStatus.Text = "2e saisie : rejouez le même code, puis Entrée, pour confirmer.";
            return;
        }

        if (_phase == Phase.Code2)
        {
            if (_code1 is { } first && first.SequenceEqual(code))
            {
                _codeBadge.Text = "CONFIRMÉ";
                _codeStatus.Text = "Code confirmé.";
                _codeDisplay.Text = $"{new string('•', Math.Min(code.Count, 12))}  ·  Code confirmé.";
                _finishButton.IsEnabled = true;
                _finishHint.Text = "Configuration prête à enregistrer.";
            }
            else
            {
                _code1 = null;
                _codeBadge.Text = "À REFAIRE";
                _codeDisplay.Text = "Les deux saisies diffèrent. Le code reste masqué.";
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
                        _previewPlaceholder.IsVisible = false;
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
        _permissionRefreshTimer.Stop();
        _services.SetCaptureSink(null);
        _previewCts.Cancel();
        _previewCts.Dispose();
        _previewBitmap?.Dispose();
    }
}
