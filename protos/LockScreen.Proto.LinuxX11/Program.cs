using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading.Channels;
using OpenCvSharp;

namespace LockScreen.Proto.LinuxX11;

/// <summary>
/// Prototype jetable — phase 1 (Linux X11).
/// Bloque clavier et souris via XGrabKeyboard/XGrabPointer (P/Invoke libX11) pendant N secondes,
/// compte les événements qui parviennent à notre client pendant le grab, prend une photo au
/// premier appui, puis libère tout par minuterie avec watchdog.
/// Wayland : détecté et refusé (hors périmètre).
/// </summary>
internal static class Program
{
    private static int _blockSeconds = 15;
    private static int _grabbed;
    private static int _captureQueued;
    private static IntPtr _display;

    private static readonly Channel<string> CaptureRequests = Channel.CreateUnbounded<string>();
    private static readonly ConcurrentDictionary<string, int> Counters = new(StringComparer.Ordinal);

    private static int Main(string[] args)
    {
        // Wayland est hors périmètre : détecter et refuser de bloquer, avec un message clair.
        string? sessionType = Environment.GetEnvironmentVariable("XDG_SESSION_TYPE");
        if (string.Equals(sessionType, "wayland", StringComparison.OrdinalIgnoreCase))
        {
            Console.WriteLine("[refus] Session Wayland détectée : LockScreen ne bloque pas sous Wayland (hors périmètre).");
            return 1;
        }

        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("DISPLAY")))
        {
            Console.WriteLine("[refus] Variable DISPLAY absente : aucune session X11 détectée.");
            return 1;
        }

        _blockSeconds = ParseArg(args, "--block", 15);
        Console.WriteLine($"LockScreen.Proto.LinuxX11 — blocage : {_blockSeconds}s (XGrabKeyboard + XGrabPointer)");

        if (args.Contains("--probe"))
        {
            return ProbeCamera();
        }

        Console.WriteLine(CheckCamera() ? "[caméra] disponible" : "[caméra] INDISPONIBLE — la photo échouera");
        Console.WriteLine("Ouvre un éditeur de texte à côté de ce terminal.");
        Console.WriteLine("Blocage automatique dans 3s, libération par minuterie.");
        Console.WriteLine("Pendant le blocage : aucune frappe, aucun clic ni mouvement de souris ne doit rien produire ailleurs.");

        _display = X11.XOpenDisplay(null);
        if (_display == IntPtr.Zero)
        {
            Console.WriteLine("[erreur] XOpenDisplay a échoué");
            return 1;
        }

        // Filets de sécurité : toute sortie doit relâcher le grab.
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; Release("Ctrl+C"); };
        AppDomain.CurrentDomain.ProcessExit += (_, _) => Release("ProcessExit");
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
        {
            Release("UnhandledException");
            Console.WriteLine($"[exception] {e.ExceptionObject}");
        };

        // Le consommateur de photos tourne hors de la boucle X11 : aucune E/S dans la boucle de comptage.
        _ = Task.Run(ConsumeCaptureRequestsAsync);

        Console.WriteLine("Blocage dans 3s...");
        Thread.Sleep(3000);

        if (!Grab())
        {
            return 1; // grab échoué (autre application qui le tient ?) : tout est annulé
        }

        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(_blockSeconds));
            Release("minuterie");
        });
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(_blockSeconds + 5));
            if (Volatile.Read(ref _grabbed) != 0)
            {
                Console.WriteLine("[watchdog] libération forcée");
                Release("watchdog");
            }
        });
        _ = Task.Run(async () =>
        {
            await Task.Delay(TimeSpan.FromSeconds(_blockSeconds + 10));
            if (Volatile.Read(ref _grabbed) != 0)
            {
                Console.WriteLine("[watchdog dur] arrêt du processus");
                Environment.Exit(2);
            }
        });

        CountEventsUntilReleased();

        PrintSummary();
        _ = X11.XCloseDisplay(_display);
        return 0;
    }

    private static bool Grab()
    {
        // Le grab vise la fenêtre racine : avec owner_events=false, toutes les entrées
        // sont ensuite rapportées à notre client (patron classique des verrous X11).
        IntPtr root = (IntPtr)X11.XRootWindow(_display, X11.XDefaultScreen(_display));

        int keyboardStatus = X11.XGrabKeyboard(
            _display, root, false,
            1 /* GrabModeAsync */, 1 /* GrabModeAsync */, 0 /* CurrentTime */);
        if (keyboardStatus != 0)
        {
            Console.WriteLine($"[erreur] XGrabKeyboard a échoué (status {keyboardStatus}) — une autre application tient peut-être le grab. Blocage annulé.");
            return false;
        }

        ulong eventMask = X11.ButtonPressMask | X11.ButtonReleaseMask | X11.EnterWindowMask | X11.LeaveWindowMask
                          | X11.PointerMotionMask | X11.Button1MotionMask | X11.Button2MotionMask
                          | X11.Button3MotionMask | X11.Button4MotionMask | X11.Button5MotionMask;
        int pointerStatus = X11.XGrabPointer(
            _display, root, false, eventMask,
            1 /* GrabModeAsync */, 1 /* GrabModeAsync */, IntPtr.Zero, 0 /* CurrentTime */);
        if (pointerStatus != 0)
        {
            Console.WriteLine($"[erreur] XGrabPointer a échoué (status {pointerStatus}) — blocage annulé.");
            _ = X11.XUngrabKeyboard(_display, 0);
            return false;
        }

        Interlocked.Exchange(ref _captureQueued, 0);
        Interlocked.Exchange(ref _grabbed, 1);
        Console.WriteLine($"[block] BLOCAGE X11 actif pendant {_blockSeconds}s — les entrées sont grabs");
        return true;
    }

    private static void CountEventsUntilReleased()
    {
        XEventBuffer eventBuffer = default;
        while (Volatile.Read(ref _grabbed) != 0)
        {
            if (X11.XPending(_display) > 0)
            {
                X11.XNextEvent(_display, ref eventBuffer);
                HandleEvent(eventBuffer.type);
            }
            else
            {
                Thread.Sleep(10);
            }
        }
    }

    private static void HandleEvent(int type)
    {
        string name = type switch
        {
            2 => "KeyPress",
            3 => "KeyRelease",
            4 => "ButtonPress",
            5 => "ButtonRelease",
            6 => "MotionNotify",
            7 => "EnterNotify",
            8 => "LeaveNotify",
            _ => $"Type{type}",
        };
        Counters.AddOrUpdate(name, 1, (string key, int value) => value + 1);

        // Première touche ou premier clic pendant le blocage → photo (F14) ; le simple déplacement ne compte pas.
        if (type is 2 or 4)
        {
            TryQueueCapture(name);
        }
    }

    private static void Release(string reason)
    {
        if (Interlocked.Exchange(ref _grabbed, 0) != 0)
        {
            if (_display != IntPtr.Zero)
            {
                _ = X11.XUngrabKeyboard(_display, 0);
                _ = X11.XUngrabPointer(_display, 0);
            }

            Console.WriteLine($"[unlock] {reason} — grab relâché");
        }
    }

    private static void TryQueueCapture(string source)
    {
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
        Console.WriteLine("[probe] sonde caméra seule — aucun grab X11 créé");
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

    private static void PrintSummary()
    {
        Console.WriteLine("--- Résumé des événements reçus pendant le grab ---");
        if (Counters.IsEmpty)
        {
            Console.WriteLine("(aucun événement reçu)");
            return;
        }

        foreach ((string name, int total) in Counters.OrderBy(pair => pair.Key, StringComparer.Ordinal))
        {
            Console.WriteLine($"{name,-16} total = {total,6}");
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

/// <summary>
/// Tampon volontairement plus large que sizeof(XEvent) sur 64 bits : seul le champ type est lu.
/// </summary>
[StructLayout(LayoutKind.Sequential)]
internal struct XEventBuffer
{
    public int type;

    public long b00, b01, b02, b03, b04, b05, b06, b07;
    public long b08, b09, b10, b11, b12, b13, b14, b15;
    public long b16, b17, b18, b19, b20, b21, b22, b23;
    public long b24, b25, b26, b27, b28, b29, b30, b31;
}

/// <summary>
/// P/Invoke minimal sur libX11 pour le blocage X11 (valeurs stables de X.h).
/// </summary>
internal static partial class X11
{
    private const string Library = "libX11.so.6";

    internal const ulong ButtonPressMask = 1UL << 8;
    internal const ulong ButtonReleaseMask = 1UL << 9;
    internal const ulong EnterWindowMask = 1UL << 10;
    internal const ulong LeaveWindowMask = 1UL << 11;
    internal const ulong PointerMotionMask = 1UL << 12;
    internal const ulong Button1MotionMask = 1UL << 20;
    internal const ulong Button2MotionMask = 1UL << 21;
    internal const ulong Button3MotionMask = 1UL << 22;
    internal const ulong Button4MotionMask = 1UL << 23;
    internal const ulong Button5MotionMask = 1UL << 24;

    [LibraryImport(Library, EntryPoint = "XOpenDisplay")]
    public static partial IntPtr XOpenDisplay([MarshalAs(UnmanagedType.LPStr)] string? displayName);

    [LibraryImport(Library, EntryPoint = "XCloseDisplay")]
    public static partial int XCloseDisplay(IntPtr display);

    [LibraryImport(Library, EntryPoint = "XDefaultScreen")]
    public static partial int XDefaultScreen(IntPtr display);

    [LibraryImport(Library, EntryPoint = "XRootWindow")]
    public static partial ulong XRootWindow(IntPtr display, int screen);

    [LibraryImport(Library, EntryPoint = "XGrabKeyboard")]
    public static partial int XGrabKeyboard(IntPtr display, IntPtr grabWindow, [MarshalAs(UnmanagedType.I1)] bool ownerEvents, int grabMode, int pointerMode, ulong time);

    [LibraryImport(Library, EntryPoint = "XGrabPointer")]
    public static partial int XGrabPointer(IntPtr display, IntPtr grabWindow, [MarshalAs(UnmanagedType.I1)] bool ownerEvents, ulong eventMask, int grabMode, int pointerMode, IntPtr cursor, ulong time);

    [LibraryImport(Library, EntryPoint = "XUngrabKeyboard")]
    public static partial int XUngrabKeyboard(IntPtr display, ulong time);

    [LibraryImport(Library, EntryPoint = "XUngrabPointer")]
    public static partial int XUngrabPointer(IntPtr display, ulong time);

    [LibraryImport(Library, EntryPoint = "XPending")]
    public static partial int XPending(IntPtr display);

    [LibraryImport(Library, EntryPoint = "XNextEvent")]
    public static partial void XNextEvent(IntPtr display, ref XEventBuffer eventBuffer);
}