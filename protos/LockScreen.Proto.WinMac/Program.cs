using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using OpenCvSharp;
using SharpHook;
using SharpHook.Data;

namespace LockScreen.Proto;

/// <summary>
/// Prototype jetable — phase 1.
/// Bloque clavier et souris pendant N secondes via SharpHook (SuppressEvent décidé de façon
/// synchrone dans le handler, aucun E/S dans le handler), prend une photo au premier appui
/// pendant le blocage, puis libère tout par minuterie avec watchdog.
/// Ne journalise aucune touche, aucun code, aucune combinaison : uniquement des comptages.
/// </summary>
internal static class Program
{
    private static int _listenSeconds = 3;
    private static int _blockSeconds = 15;
    private static int _blocked;
    private static int _captureQueued;
    private static int _hookRunning;
    private static SimpleGlobalHook? _hook;

    private static readonly Channel<string> CaptureRequests = Channel.CreateUnbounded<string>();
    private static readonly ConcurrentDictionary<string, int> TotalCounters = new(StringComparer.Ordinal);
    private static readonly ConcurrentDictionary<string, int> BlockedCounters = new(StringComparer.Ordinal);

    private static int Main(string[] args)
    {
        _listenSeconds = ParseArg(args, "--listen", 3);
        _blockSeconds = ParseArg(args, "--block", 15);

        Console.WriteLine($"LockScreen.Proto.WinMac — {RuntimeInformation.OSDescription}");
        Console.WriteLine($"Écoute : {_listenSeconds}s puis blocage : {_blockSeconds}s (libération par minuterie)");

        if (args.Contains("--probe"))
        {
            return ProbeCamera();
        }

        Console.WriteLine(CheckCamera() ? "[caméra] disponible" : "[caméra] INDISPONIBLE — la photo échouera");
        Console.WriteLine("Ouvre un éditeur de texte à côté de ce terminal.");
        Console.WriteLine($"Blocage automatique dans {_listenSeconds}s, pendant {_blockSeconds}s.");
        Console.WriteLine("Pendant le blocage : aucune frappe, aucun clic ni mouvement de souris ne doit rien produire ailleurs.");
        Console.WriteLine("La minuterie libère tout au bout du délai ; Ctrl+C libère aussi.");

        // Filets de sécurité : toute sortie doit libérer les entrées.
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; Release("Ctrl+C"); };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Release("ProcessExit");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Release("UnhandledException");
            Console.WriteLine($"[exception] {e.ExceptionObject}");
        };

        // SimpleGlobalHook : les handlers tournent sur le thread du hook, donc SuppressEvent
        // est pris en compte (EventLoopGlobalHook dispatche sur un autre thread, sans effet).
        var hook = new SimpleGlobalHook();
        _hook = hook;
        hook.HookEnabled += (_, _) => Console.WriteLine("[hook] activé");
        hook.HookDisabled += (_, _) => Console.WriteLine("[hook] désactivé");
        hook.KeyPressed += OnKeyPressed;
        hook.KeyReleased += OnKeyReleased;
        hook.MousePressed += OnMousePressed;
        hook.MouseReleased += OnMouseReleased;
        hook.MouseMoved += OnMouseMoved;
        hook.MouseDragged += OnMouseDragged;
        hook.MouseWheel += OnMouseWheel;

        // Le consommateur de photos tourne hors du thread du hook : aucune E/S dans un handler.
        _ = Task.Run(ConsumeCaptureRequestsAsync);

        // Minuteries : blocage automatique, libération, watchdog, arrêt dur.
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(_listenSeconds));
            EnterBlock();
            await Task.Delay(TimeSpan.FromSeconds(_blockSeconds));
            Release("minuterie");
        });
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(_listenSeconds + _blockSeconds + 5));
            if (Volatile.Read(ref _blocked) != 0)
            {
                Console.WriteLine("[watchdog] libération forcée");
                Release("watchdog");
            }
        });
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(_listenSeconds + _blockSeconds + 10));
            if (Volatile.Read(ref _hookRunning) != 0)
            {
                Console.WriteLine("[watchdog dur] le hook ne se libère pas — arrêt du processus");
                Environment.Exit(2);
            }
        });

        int exitCode = 0;
        try
        {
            Interlocked.Exchange(ref _hookRunning, 1);
            hook.Run(); // thread principal : requis sur macOS (run loop)
        }
        catch (HookException ex)
        {
            exitCode = 1;
            Console.WriteLine($"[hook] échec : {ex.Result}");
            if (ex.Result == UioHookResult.ErrorAxApiDisabled)
            {
                Console.WriteLine("→ Accorde la permission Accessibilité à ce terminal (Réglages > Confidentialité et sécurité > Accessibilité), puis relance.");
            }
        }
        finally
        {
            Interlocked.Exchange(ref _hookRunning, 0);
        }

        PrintSummary();
        return exitCode;
    }

    private static void OnKeyPressed(object? sender, KeyboardHookEventArgs e)
    {
        Count(TotalCounters, "KeyPressed");
        if (IsBlocked())
        {
            e.SuppressEvent = true;
            Count(BlockedCounters, "KeyPressed");
            TryQueueCapture("touche");
        }
    }

    private static void OnKeyReleased(object? sender, KeyboardHookEventArgs e)
    {
        Count(TotalCounters, "KeyReleased");
        if (IsBlocked())
        {
            e.SuppressEvent = true;
            Count(BlockedCounters, "KeyReleased");
        }
    }

    private static void OnMousePressed(object? sender, MouseHookEventArgs e)
    {
        Count(TotalCounters, "MousePressed");
        if (IsBlocked())
        {
            e.SuppressEvent = true;
            Count(BlockedCounters, "MousePressed");
            TryQueueCapture("clic");
        }
    }

    private static void OnMouseReleased(object? sender, MouseHookEventArgs e)
    {
        Count(TotalCounters, "MouseReleased");
        if (IsBlocked())
        {
            e.SuppressEvent = true;
            Count(BlockedCounters, "MouseReleased");
        }
    }

    private static void OnMouseMoved(object? sender, MouseHookEventArgs e)
    {
        // Le simple déplacement ne déclenche pas de photo (F14) mais doit être bloqué (F9).
        Count(TotalCounters, "MouseMoved");
        if (IsBlocked())
        {
            e.SuppressEvent = true;
            Count(BlockedCounters, "MouseMoved");
        }
    }

    private static void OnMouseDragged(object? sender, MouseHookEventArgs e)
    {
        Count(TotalCounters, "MouseDragged");
        if (IsBlocked())
        {
            e.SuppressEvent = true;
            Count(BlockedCounters, "MouseDragged");
        }
    }

    private static void OnMouseWheel(object? sender, MouseWheelHookEventArgs e)
    {
        Count(TotalCounters, "MouseWheel");
        if (IsBlocked())
        {
            e.SuppressEvent = true;
            Count(BlockedCounters, "MouseWheel");
        }
    }

    private static bool IsBlocked() => Volatile.Read(ref _blocked) != 0;

    private static void EnterBlock()
    {
        Interlocked.Exchange(ref _captureQueued, 0);
        Interlocked.Exchange(ref _blocked, 1);
        Console.WriteLine($"[block] BLOCAGE actif pendant {_blockSeconds}s — les entrées sont avalées");
    }

    private static void Release(string reason)
    {
        bool wasBlocked = Interlocked.Exchange(ref _blocked, 0) != 0;
        Console.WriteLine($"[unlock] {reason}" + (wasBlocked ? string.Empty : " (déjà libéré)") + " — entrées libérées");
        _hook?.Stop();
    }

    private static void TryQueueCapture(string source)
    {
        // Une seule photo par blocage ; le handler ne fait aucune E/S, il publie dans le Channel.
        if (Interlocked.Exchange(ref _captureQueued, 1) == 0)
        {
            _ = CaptureRequests.Writer.TryWrite(source);
        }
    }

    private static async Task ConsumeCaptureRequestsAsync()
    {
        await foreach (string source in CaptureRequests.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            Console.WriteLine($"[photo] demande ({source}) — capture en cours...");
            string? path = CapturePhoto();
            Console.WriteLine(path is null ? "[photo] ÉCHEC" : $"[photo] OK : {path}");
        }
    }

    private static bool CheckCamera()
    {
        try
        {
            using VideoCapture capture = new(0);
            using Mat frame = new();
            for (int i = 0; i < 3; i++)
            {
                if (!capture.Read(frame))
                {
                    return false;
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[caméra] exception : {ex.GetType().Name} : {ex.Message}");
            return false;
        }
    }

    private static int ProbeCamera()
    {
        Console.WriteLine("[probe] sonde caméra seule — aucun hook clavier/souris créé");
        if (!CheckCamera())
        {
            Console.WriteLine("[probe] caméra KO");
            return 1;
        }

        string? path = CapturePhoto();
        Console.WriteLine(path is null ? "[probe] écriture ÉCHEC" : $"[probe] photo : {path}");
        return path is null ? 1 : 0;
    }

    private static string? CapturePhoto()
    {
        try
        {
            using VideoCapture capture = new(0);
            using Mat frame = new();
            for (int i = 0; i < 5; i++) // frames de chauffe : la première est souvent sombre
            {
                if (!capture.Read(frame))
                {
                    return null;
                }
            }

            string folder = Path.Combine(Path.GetTempPath(), "LockScreen.Proto");
            Directory.CreateDirectory(folder);
            string name = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + ".jpg";
            string file = Path.Combine(folder, name);
            return Cv2.ImWrite(file, frame) ? file : null;
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[photo] exception : {ex.GetType().Name} : {ex.Message}");
            return null;
        }
    }

    private static void Count(ConcurrentDictionary<string, int> counters, string name)
        => counters.AddOrUpdate(name, 1, (string key, int value) => value + 1);

    private static void PrintSummary()
    {
        Console.WriteLine("--- Résumé des événements ---");
        if (TotalCounters.IsEmpty)
        {
            Console.WriteLine("(aucun événement reçu — vérifie les permissions du hook)");
            return;
        }

        foreach ((string name, int total) in TotalCounters.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            BlockedCounters.TryGetValue(name, out int blocked);
            Console.WriteLine($"{name,-16} total = {total,6}   pendant le blocage = {blocked,6}");
        }
    }

    private static int ParseArg(string[] args, string name, int defaultValue)
    {
        int index = Array.IndexOf(args, name);
        if (index >= 0 && index + 1 < args.Length
            && int.TryParse(args[index + 1], out int value) && value > 0)
        {
            return value;
        }

        return defaultValue;
    }
}