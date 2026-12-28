using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using LockScreen.Core;
using LockScreen.Platform;

namespace LockScreen.App;

/// <summary>
/// Fenêtre Réglages (spec « Réglages ») : raccourci de verrouillage, durée max (1–480), choix de
/// la caméra (sondage 0..3 + défaut), photos on/off, lancement au démarrage présent mais désactivé
/// (ruling m), changement de code (ancien code requis) et de combinaison (saisie deux fois).
/// Pure code. Le matcheur de raccourci global est suspendu tant la fenêtre est ouverte (frapper le
/// raccourci courant ne doit pas verrouiller). La capture clavier passe par le hook global pendant
/// les sessions de saisie uniquement ; hors session, le sink est libéré.
/// </summary>
public sealed class SettingsWindow : Window
{
    private enum CaptureSession
    {
        None,
        Shortcut,
        OldCode,
        NewCode1,
        NewCode2,
        Combination1,
        Combination2,
    }

    private readonly AppServices _services;
    private readonly CombinationRecorder _recorder = new();
    private readonly CodeEntryBuffer _buffer = new();

    private readonly TextBlock _shortcutValue;
    private readonly Button _shortcutButton;
    private readonly ComboBox _cameraCombo;
    private readonly CheckBox _photos;
    private readonly TextBlock _cameraStatus;
    private readonly TextBlock _codeStatus;
    private readonly Button _codeButton;
    private readonly TextBlock _combinationStatus;
    private readonly Button _combinationButton;
    private readonly TextBlock _saveStatus;
    private readonly CheckBox _overlayBlackBackground;
    private readonly CheckBox _overlayShowMessage;
    private readonly TextBox _overlayMessage;
    private readonly TextBlock _overlayMediaStatus;

    private CaptureSession _session = CaptureSession.None;
    private IReadOnlyList<KeyId>? _pendingShortcut;
    private IReadOnlyList<KeyId>? _newCode1;
    private IReadOnlyList<KeyId>? _newCombination1;
    private int _cameraCount; // caméras détectées (sondage)
    private int _desiredCameraIndex; // index persisté, réappliqué après le sondage
    private string _overlayMediaPath;

    public SettingsWindow(AppServices services)
    {
        _services = services;
        var settings = services.CurrentSettings;
        _overlayMediaPath = settings.LockOverlayMediaPath;

        Title = "LockScreen — Réglages";
        Width = 620;
        Height = 720;
        MinWidth = 540;
        MinHeight = 560;
        CanResize = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new Grid
        {
            RowDefinitions =
            {
                new RowDefinition(GridLength.Auto),
                new RowDefinition(new GridLength(1, GridUnitType.Star)),
                new RowDefinition(GridLength.Auto),
            },
        };

        _shortcutValue = new TextBlock { Text = KeyName.DescribeSequence(settings.LockShortcut), FontWeight = Avalonia.Media.FontWeight.Bold };
        _shortcutButton = new Button { Content = "Changer le raccourci…", HorizontalAlignment = HorizontalAlignment.Left };
        _shortcutButton.Click += (_, _) => StartShortcutCapture();

        _cameraCombo = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
        _cameraCombo.Items.Add("Par défaut");
        _cameraCombo.SelectedIndex = 0; // réappliqué après le sondage (les items arrivent plus tard)
        _desiredCameraIndex = settings.CameraIndex;
        _cameraStatus = new TextBlock { Text = "Sondage des caméras…", TextWrapping = TextWrapping.Wrap };

        _photos = new CheckBox { Content = "Prendre des photos lors des tentatives de déverrouillage", IsChecked = settings.PhotosEnabled };

        _overlayBlackBackground = new CheckBox
        {
            Content = "Afficher un écran noir",
            IsChecked = settings.LockOverlayBlackBackground,
        };

        _overlayShowMessage = new CheckBox
        {
            Content = "Afficher un message",
            IsChecked = settings.LockOverlayShowMessage,
        };
        _overlayMessage = new TextBox
        {
            Text = settings.LockOverlayMessage,
            PlaceholderText = "Texte affiché pendant le blocage",
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };

        var mediaButtons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var chooseMedia = new Button { Content = "Choisir un média…", HorizontalAlignment = HorizontalAlignment.Left };
        chooseMedia.Click += async (_, _) => await ChooseOverlayMediaAsync();
        mediaButtons.Children.Add(chooseMedia);
        var clearMedia = new Button { Content = "Retirer le média", HorizontalAlignment = HorizontalAlignment.Left };
        clearMedia.Click += (_, _) =>
        {
            _overlayMediaPath = "";
            UpdateOverlayMediaStatus();
        };
        mediaButtons.Children.Add(clearMedia);
        _overlayMediaStatus = new TextBlock { TextWrapping = TextWrapping.Wrap };
        UpdateOverlayMediaStatus();

        var launch = new CheckBox
        {
            Content = "Lancer au démarrage",
            IsChecked = settings.LaunchAtStartup,
            IsEnabled = false, // champ présent mais inactif (spec phase ultérieure)
        };

        _codeStatus = new TextBlock
        {
            Text = "Le code actuel n'est jamais affiché. Le changer exige de saisir l'ancien code.",
            TextWrapping = TextWrapping.Wrap,
        };
        _codeButton = new Button { Content = "Changer le code…", HorizontalAlignment = HorizontalAlignment.Left };
        _codeButton.Click += (_, _) => StartCodeChange();

        _combinationStatus = new TextBlock
        {
            Text = "La combinaison actuelle n'est jamais affichée. La changer exige deux saisies identiques.",
            TextWrapping = TextWrapping.Wrap,
        };
        _combinationButton = new Button { Content = "Changer la combinaison…", HorizontalAlignment = HorizontalAlignment.Left };
        _combinationButton.Click += (_, _) => StartCombinationChange();

        var accessSection = new StackPanel { Spacing = 10 };
        var shortcutRow = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
        shortcutRow.Children.Add(_shortcutValue);
        shortcutRow.Children.Add(_shortcutButton);
        accessSection.Children.Add(new TextBlock { Text = "Raccourci de verrouillage", FontWeight = FontWeight.SemiBold });
        accessSection.Children.Add(shortcutRow);

        var cameraSection = new StackPanel { Spacing = 10 };
        cameraSection.Children.Add(new TextBlock { Text = "Caméra", FontWeight = FontWeight.SemiBold });
        cameraSection.Children.Add(_cameraCombo);
        cameraSection.Children.Add(_cameraStatus);
        cameraSection.Children.Add(_photos);

        var displaySection = new StackPanel { Spacing = 10 };
        displaySection.Children.Add(_overlayBlackBackground);
        displaySection.Children.Add(_overlayShowMessage);
        displaySection.Children.Add(_overlayMessage);
        displaySection.Children.Add(mediaButtons);
        displaySection.Children.Add(_overlayMediaStatus);

        var securitySection = new StackPanel { Spacing = 10 };
        securitySection.Children.Add(new TextBlock { Text = "Code de déverrouillage", FontWeight = FontWeight.SemiBold });
        securitySection.Children.Add(_codeStatus);
        securitySection.Children.Add(_codeButton);
        securitySection.Children.Add(new TextBlock { Text = "Combinaison de déverrouillage", FontWeight = FontWeight.SemiBold });
        securitySection.Children.Add(_combinationStatus);
        securitySection.Children.Add(_combinationButton);
        securitySection.Children.Add(launch);
        securitySection.Children.Add(new TextBlock
        {
            Text = "Le lancement au démarrage est indisponible pour le moment.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brushes.Gray,
        });

        var content = new StackPanel
        {
            Margin = new Thickness(20, 0, 20, 16),
            Spacing = 14,
        };
        content.Children.Add(CreateSection("ACCÈS", accessSection));
        content.Children.Add(CreateSection("CAMÉRA ET TENTATIVES", cameraSection));
        content.Children.Add(CreateSection("ÉCRAN DE BLOCAGE", displaySection));
        content.Children.Add(CreateSection("SÉCURITÉ", securitySection));

        var heading = new StackPanel
        {
            Margin = new Thickness(20, 18, 20, 14),
            Spacing = 4,
        };
        heading.Children.Add(new TextBlock { Text = "Réglages", FontSize = 24, FontWeight = FontWeight.SemiBold });
        heading.Children.Add(new TextBlock
        {
            Text = "Configurez l’accès et ce qui s’affiche pendant le blocage.",
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brushes.Gray,
        });
        Grid.SetRow(heading, 0);
        root.Children.Add(heading);

        var scroll = new ScrollViewer
        {
            Content = content,
            HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
        };
        Grid.SetRow(scroll, 1);
        root.Children.Add(scroll);

        var saveButton = new Button { Content = "Enregistrer", HorizontalAlignment = HorizontalAlignment.Right, MinWidth = 120 };
        saveButton.Click += (_, _) => Save();
        _saveStatus = new TextBlock { TextWrapping = TextWrapping.Wrap };
        var footer = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition(new GridLength(1, GridUnitType.Star)),
                new ColumnDefinition(GridLength.Auto),
            },
            ColumnSpacing = 16,
            Margin = new Thickness(20, 12, 20, 16),
        };
        Grid.SetColumn(_saveStatus, 0);
        _saveStatus.VerticalAlignment = VerticalAlignment.Center;
        footer.Children.Add(_saveStatus);
        Grid.SetColumn(saveButton, 1);
        footer.Children.Add(saveButton);
        Grid.SetRow(footer, 2);
        root.Children.Add(footer);

        Content = root;

        // Primitives de capture (thread UI : événements postés)
        _recorder.Completed += OnCaptureCompleted;
        _recorder.IncompleteKey += () => SetSessionStatus("Maintenez au moins 2 modificateurs, puis une touche.");
        _recorder.Cancelled += () => EndSession("Capture annulée (Échap).");

        _buffer.Submitted += OnCodeSubmitted;
        _buffer.Cleared += () => SetSessionStatus("Saisie effacée (Échap).");
        _buffer.RejectedKey += () => SetSessionStatus("Touche ignorée : modificateurs et touches hors ligne principale non acceptés.");

        Closed += OnClosed;
        Loaded += (_, _) => _ = ProbeCamerasAsync();

        // Le matcheur global est suspendu tant la fenêtre est ouverte
        _services.PauseShortcutMatcher();
    }

    private static Border CreateSection(string title, Control content)
    {
        var sectionContent = new StackPanel { Spacing = 12 };
        sectionContent.Children.Add(new TextBlock
        {
            Text = title,
            FontSize = 11,
            FontWeight = FontWeight.Bold,
            Foreground = Brushes.SteelBlue,
        });
        sectionContent.Children.Add(content);

        return new Border
        {
            Padding = new Thickness(14),
            CornerRadius = new CornerRadius(10),
            BorderThickness = new Thickness(1),
            BorderBrush = Brushes.LightGray,
            Background = Brushes.White,
            Child = sectionContent,
        };
    }

    private async Task ProbeCamerasAsync()
    {
        // Sondage 0..3 en tâche de fond : chaque probe ouvre/ferme la caméra
        for (var i = 0; i < 4; i++)
        {
            try
            {
                bool available = await new OpenCvSharpCamera(i).IsAvailableAsync(CancellationToken.None);
                int index = i;
                Dispatcher.UIThread.Post(() =>
                {
                    _cameraCombo.Items.Add($"Caméra {index} ({(available ? "disponible" : "indisponible")})");
                    _cameraCount = index + 1;
                });
            }
            catch (Exception)
            {
                // probe ratée : on l'omet silencieusement
            }
        }

        Dispatcher.UIThread.Post(() =>
        {
            // réappliquer l'index persisté si la caméra correspondante a bien été sondée
            if (_desiredCameraIndex >= 0 && _desiredCameraIndex < _cameraCount)
            {
                _cameraCombo.SelectedIndex = _desiredCameraIndex + 1;
            }

            _cameraStatus.Text = _cameraCount == 0
                ? "Aucune caméra détectée — les photos seront indisponibles."
                : $"{_cameraCount} caméra(s) détectée(s). « Par défaut » utilise la caméra système.";
        });
    }

    // --- Sessions de capture (sink hook pendant la session uniquement) ---

    private void StartShortcutCapture()
    {
        _session = CaptureSession.Shortcut;
        _shortcutButton.IsEnabled = false;
        SetSessionStatus("Appuyez sur le nouveau raccourci : au moins 2 modificateurs + une touche. Échap annule.");
        _services.SetCaptureSink(OnCapturedInput);
    }

    private void StartCodeChange()
    {
        _session = CaptureSession.OldCode;
        _codeButton.IsEnabled = false;
        SetSessionStatus("Saisissez l'ANCIEN code, puis Entrée.");
        _services.SetCaptureSink(OnCapturedInput);
    }

    private void StartCombinationChange()
    {
        _session = CaptureSession.Combination1;
        _combinationButton.IsEnabled = false;
        SetSessionStatus("1re saisie : au moins 2 modificateurs + une touche.");
        _services.SetCaptureSink(OnCapturedInput);
    }

    private void EndSession(string message)
    {
        // router le message final selon la session terminée AVANT de la réinitialiser
        var previous = _session;
        _session = CaptureSession.None;
        _services.SetCaptureSink(null);
        _shortcutButton.IsEnabled = true;
        _codeButton.IsEnabled = true;
        _combinationButton.IsEnabled = true;
        switch (previous)
        {
            case CaptureSession.OldCode or CaptureSession.NewCode1 or CaptureSession.NewCode2:
                _codeStatus.Text = message;
                break;
            case CaptureSession.Combination1 or CaptureSession.Combination2:
                _combinationStatus.Text = message;
                break;
            default:
                _saveStatus.Text = message;
                break;
        }
    }

    private void SetSessionStatus(string message)
    {
        switch (_session)
        {
            case CaptureSession.Shortcut:
                _saveStatus.Text = message;
                break;
            case CaptureSession.OldCode:
            case CaptureSession.NewCode1:
            case CaptureSession.NewCode2:
                _codeStatus.Text = message;
                break;
            case CaptureSession.Combination1:
            case CaptureSession.Combination2:
                _combinationStatus.Text = message;
                break;
            default:
                _saveStatus.Text = message;
                break;
        }
    }

    private void OnCapturedInput(InputEvent e)
    {
        Dispatcher.UIThread.Post(() =>
        {
            switch (_session)
            {
                case CaptureSession.Shortcut:
                case CaptureSession.Combination1:
                case CaptureSession.Combination2:
                    _recorder.Feed(e);
                    break;
                case CaptureSession.OldCode:
                case CaptureSession.NewCode1:
                case CaptureSession.NewCode2:
                    _buffer.Feed(e);
                    break;
            }
        });
    }

    private void OnCaptureCompleted(IReadOnlyList<KeyId> sequence)
    {
        switch (_session)
        {
            case CaptureSession.Shortcut:
                _pendingShortcut = sequence;
                _shortcutValue.Text = KeyName.DescribeSequence(sequence);
                EndSession("Nouveau raccourci capturé — cliquez « Enregistrer » pour l'appliquer.");
                break;

            case CaptureSession.Combination1:
                _newCombination1 = sequence;
                _session = CaptureSession.Combination2;
                SetSessionStatus("Combinaison capturée. 2e saisie : rejouez-la pour confirmer.");
                break;

            case CaptureSession.Combination2:
                if (_newCombination1 is { } first && first.SequenceEqual(sequence))
                {
                    _services.ChangeCombination(sequence);
                    _newCombination1 = null;
                    EndSession("Combinaison changée et enregistrée.");
                }
                else
                {
                    _newCombination1 = null;
                    _session = CaptureSession.Combination1;
                    SetSessionStatus("Les deux saisies diffèrent — recommencez la 1re saisie.");
                }

                break;
        }
    }

    private void OnCodeSubmitted(IReadOnlyList<KeyId> code)
    {
        switch (_session)
        {
            case CaptureSession.OldCode:
                if (!_services.VerifyCode(code))
                {
                    SetSessionStatus("Ancien code incorrect. Recommencez, ou cliquez « Changer le code… » pour réessayer.");
                    return;
                }

                _session = CaptureSession.NewCode1;
                SetSessionStatus("Ancien code vérifié. 1re saisie du NOUVEAU code (4–32 touches, Entrée).");
                break;

            case CaptureSession.NewCode1:
                if (!SecretRules.IsValidCode(code))
                {
                    SetSessionStatus("Code invalide : 4 à 32 touches de la ligne principale. Recommencez la 1re saisie.");
                    return;
                }

                _newCode1 = code;
                _session = CaptureSession.NewCode2;
                SetSessionStatus("Nouveau code capturé. 2e saisie : rejouez-le, puis Entrée.");
                break;

            case CaptureSession.NewCode2:
                if (_newCode1 is { } first && first.SequenceEqual(code))
                {
                    _services.ChangeCode(code);
                    _newCode1 = null;
                    EndSession("Code changé et enregistré.");
                }
                else
                {
                    _newCode1 = null;
                    _session = CaptureSession.NewCode1;
                    SetSessionStatus("Les deux saisies diffèrent — recommencez la 1re saisie du nouveau code.");
                }

                break;
        }
    }

    private void Save()
    {
        var current = _services.CurrentSettings;
        var cameraIndex = _cameraCombo.SelectedIndex <= 0 ? -1 : _cameraCombo.SelectedIndex - 1;
        if (cameraIndex >= _cameraCount)
        {
            cameraIndex = -1; // sonde hors limites : retomber sur le défaut
        }

        _services.SaveSettings(current with
        {
            LockShortcut = _pendingShortcut ?? current.LockShortcut,
            CameraIndex = cameraIndex,
            PhotosEnabled = _photos.IsChecked == true,
            LockOverlayBlackBackground = _overlayBlackBackground.IsChecked == true,
            LockOverlayShowMessage = _overlayShowMessage.IsChecked == true,
            LockOverlayMessage = _overlayMessage.Text ?? "",
            LockOverlayMediaPath = _overlayMediaPath,
        });
        _pendingShortcut = null;
        _saveStatus.Text = "Réglages enregistrés.";
    }

    private async Task ChooseOverlayMediaAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choisir une image ou un GIF",
            AllowMultiple = false,
            FileTypeFilter =
            [
                new FilePickerFileType("Images et GIF")
                {
                    Patterns = ["*.gif", "*.png", "*.jpg", "*.jpeg"],
                },
            ],
        });

        if (files.Count == 0)
        {
            return;
        }

        var localPath = files[0].TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(localPath))
        {
            _overlayMediaStatus.Text = "Ce média n’est pas accessible par un chemin local.";
            return;
        }

        _overlayMediaPath = localPath;
        UpdateOverlayMediaStatus();
    }

    private void UpdateOverlayMediaStatus()
    {
        _overlayMediaStatus.Text = string.IsNullOrWhiteSpace(_overlayMediaPath)
            ? "Aucun média sélectionné."
            : File.Exists(_overlayMediaPath)
                ? $"Média : {Path.GetFileName(_overlayMediaPath)}"
                : $"Média introuvable : {Path.GetFileName(_overlayMediaPath)}";
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _services.SetCaptureSink(null);
        _services.ResumeShortcutMatcher();
    }
}
