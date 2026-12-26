using LockScreen.Core;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace LockScreen.Platform;

/// <summary>
/// Permissions système : macOS = Accessibilité (AXIsProcessTrusted) ET Input Monitoring
/// (IOHIDCheckAccess, agrégé) ; Windows = aucun modèle de permission pour le hook (validé par
/// sonde caméra au premier usage) ; Linux X11 = pas de garde (spec, Wayland hors périmètre).
/// Constantes vérifiées dans les en-têtes SDK (IOHIDLib.h, AXUIElement.h) et sondées en réel
/// sur macOS 27.3.1 (Task 9, 26/12/2026).
/// </summary>
public sealed class PermissionService : IPermissionService
{
    private const int ListenEventRequest = 1; // kIOHIDRequestTypeListenEvent (IOHIDLib.h)
    private const int AccessGranted = 0;      // kIOHIDAccessTypeGranted (IOHIDLib.h)

    public PermissionStatus Check()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            return CheckMacOs();
        }

        // Windows et Linux X11 : pas de garde système pour le hook ni la caméra
        return PermissionStatus.Granted;
    }

    /// <summary>Ouvre le panneau système adapté (macOS) ; no-op ailleurs.</summary>
    public void OpenSystemSettings(PermissionKind kind)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            return;
        }

        string? url = kind switch
        {
            PermissionKind.Accessibility => "x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility",
            PermissionKind.InputMonitoring => "x-apple.systempreferences:com.apple.preference.security?Privacy_ListenEvent",
            PermissionKind.Camera => "x-apple.systempreferences:com.apple.preference.security?Privacy_Camera",
            _ => null,
        };

        if (url is null)
        {
            return;
        }

        try
        {
            var startInfo = new ProcessStartInfo("/usr/bin/open") { UseShellExecute = false };
            startInfo.ArgumentList.Add(url);
            Process.Start(startInfo);
        }
        catch (Exception)
        {
            // ouvrir les réglages ne doit jamais faire planter l'app
        }
    }

    private static PermissionStatus CheckMacOs()
    {
        bool trusted;
        try
        {
            trusted = AXIsProcessTrusted();
        }
        catch (Exception)
        {
            return PermissionStatus.Unknown;
        }

        if (!trusted)
        {
            return PermissionStatus.Denied;
        }

        try
        {
            return IOHIDCheckAccess(ListenEventRequest) == AccessGranted
                ? PermissionStatus.Granted
                : PermissionStatus.Denied;
        }
        catch (Exception)
        {
            return PermissionStatus.Unknown;
        }
    }

    [DllImport("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices")]
    private static extern bool AXIsProcessTrusted();

    [DllImport("/System/Library/Frameworks/IOKit.framework/IOKit")]
    private static extern int IOHIDCheckAccess(int requestType);
}