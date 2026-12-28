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
    private static readonly Lazy<IntPtr> AvFoundationHandle = new(LoadAvFoundation);

    public PermissionStatus Check()
    {
        if (RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            return CheckMacOs();
        }

        // Windows et Linux X11 : pas de garde système pour le hook ni la caméra
        return PermissionStatus.Granted;
    }

    /// <summary>Vérifie une autorisation séparément, sans déclencher de demande d'accès.</summary>
    public PermissionStatus Check(PermissionKind kind)
    {
        if (!RuntimeInformation.IsOSPlatform(OSPlatform.OSX))
        {
            return PermissionStatus.Unknown;
        }

        return kind switch
        {
            PermissionKind.Accessibility => CheckAccessibility(),
            PermissionKind.InputMonitoring => CheckInputMonitoring(),
            PermissionKind.Camera => CheckCamera(),
            _ => PermissionStatus.Unknown,
        };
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
        PermissionStatus accessibility = CheckAccessibility();
        if (accessibility != PermissionStatus.Granted)
        {
            return accessibility;
        }

        return CheckInputMonitoring();
    }

    private static PermissionStatus CheckAccessibility()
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

        return trusted ? PermissionStatus.Granted : PermissionStatus.Denied;
    }

    private static PermissionStatus CheckInputMonitoring()
    {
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

    private static PermissionStatus CheckCamera()
    {
        try
        {
            if (AvFoundationHandle.Value == IntPtr.Zero)
            {
                return PermissionStatus.Unknown;
            }

            IntPtr nsStringClass = objc_getClass("NSString");
            if (nsStringClass == IntPtr.Zero)
            {
                return PermissionStatus.Unknown;
            }

            IntPtr stringSelector = sel_registerName("stringWithUTF8String:");
            if (stringSelector == IntPtr.Zero)
            {
                return PermissionStatus.Unknown;
            }

            IntPtr mediaType = objc_msgSend_string(nsStringClass, stringSelector, "vide");
            if (mediaType == IntPtr.Zero)
            {
                return PermissionStatus.Unknown;
            }

            IntPtr captureDeviceClass = objc_getClass("AVCaptureDevice");
            if (captureDeviceClass == IntPtr.Zero)
            {
                return PermissionStatus.Unknown;
            }

            IntPtr authorizationSelector = sel_registerName("authorizationStatusForMediaType:");
            if (authorizationSelector == IntPtr.Zero)
            {
                return PermissionStatus.Unknown;
            }

            long status = objc_msgSend_long(captureDeviceClass, authorizationSelector, mediaType);

            return status switch
            {
                0 => PermissionStatus.Unknown, // non déterminée : aucune demande n'est lancée
                1 or 2 => PermissionStatus.Denied,
                3 => PermissionStatus.Granted,
                _ => PermissionStatus.Unknown,
            };
        }
        catch (Exception)
        {
            return PermissionStatus.Unknown;
        }
    }

    private static IntPtr LoadAvFoundation()
    {
        try
        {
            return NativeLibrary.TryLoad(
                "/System/Library/Frameworks/AVFoundation.framework/AVFoundation",
                out IntPtr handle)
                ? handle
                : IntPtr.Zero;
        }
        catch (Exception)
        {
            return IntPtr.Zero;
        }
    }

    [DllImport("/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices")]
    private static extern bool AXIsProcessTrusted();

    [DllImport("/System/Library/Frameworks/IOKit.framework/IOKit")]
    private static extern int IOHIDCheckAccess(int requestType);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_getClass")]
    private static extern IntPtr objc_getClass(string name);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "sel_registerName")]
    private static extern IntPtr sel_registerName(string name);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern IntPtr objc_msgSend_string(IntPtr receiver, IntPtr selector, string value);

    [DllImport("/usr/lib/libobjc.A.dylib", EntryPoint = "objc_msgSend")]
    private static extern long objc_msgSend_long(IntPtr receiver, IntPtr selector, IntPtr value);
}
