using System.Runtime.InteropServices;
using Avalonia.Threading;

namespace Translator.Services;

public enum GlobalHotkeyAction
{
    ScreenshotTranslate = 1,
    SelectionTranslate = 2
}

/// <summary>
/// Cross-platform global hotkey manager (NativeAOT-safe).
/// Registers/unregisters OS-level global hotkeys on macOS (Carbon RegisterEventHotKey)
/// and Windows (user32 RegisterHotKey). Releases hotkeys cleanly when disabled or on exit.
/// </summary>
public sealed partial class GlobalHotkeyService : IDisposable
{
    private readonly Dictionary<int, IntPtr> _macRefs = new();
    private readonly Dictionary<int, Action> _callbacks = new();
    private GCHandle _macHandlerPin;
    private IntPtr _macEventHandlerRef;

    private CancellationTokenSource? _winLoopCts;
    private uint _winThreadId;
    private readonly Dictionary<int, (uint Modifiers, uint Vk)> _winRegistrations = new();
    private readonly object _gate = new();

    public bool TryRegister(GlobalHotkeyAction action, string shortcutText, Action callback, out string? error)
    {
        Unregister(action);
        error = null;

        if (!TryParseShortcut(shortcutText, out var ctrl, out var alt, out var shift, out var meta, out var keyChar))
        {
            error = "快捷键格式无效";
            return false;
        }

        var id = (int)action;
        lock (_gate)
            _callbacks[id] = callback;

        if (OperatingSystem.IsMacOS())
        {
            return RegisterMac(id, ctrl, alt, shift, meta, keyChar, out error);
        }

        if (OperatingSystem.IsWindows())
        {
            return RegisterWindows(id, ctrl, alt, shift, meta, keyChar, out error);
        }

        // Linux global hotkeys vary by Wayland compositor/DE; handled via desktop shortcuts or in-app fallback
        return true;
    }

    public void Unregister(GlobalHotkeyAction action)
    {
        var id = (int)action;
        lock (_gate)
            _callbacks.Remove(id);

        if (OperatingSystem.IsMacOS())
        {
            if (_macRefs.Remove(id, out var hotKeyRef) && hotKeyRef != IntPtr.Zero)
                UnregisterEventHotKey(hotKeyRef);
        }
        else if (OperatingSystem.IsWindows())
        {
            lock (_gate)
                _winRegistrations.Remove(id);
            RestartWindowsLoop();
        }
    }

    public static bool TryParseShortcut(
        string? shortcut,
        out bool ctrl,
        out bool alt,
        out bool shift,
        out bool meta,
        out char keyChar)
    {
        ctrl = alt = shift = meta = false;
        keyChar = '\0';

        if (string.IsNullOrWhiteSpace(shortcut))
            return false;

        var tokens = shortcut
            .Replace("+", " ")
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var raw in tokens)
        {
            var t = raw.Trim();
            if (t is "⌃" or "Ctrl" or "Control" or "ctrl" or "control") { ctrl = true; continue; }
            if (t is "⌥" or "Alt" or "Option" or "alt" or "option") { alt = true; continue; }
            if (t is "⇧" or "Shift" or "shift") { shift = true; continue; }
            if (t is "⌘" or "Cmd" or "Command" or "Super" or "Meta" or "Win") { meta = true; continue; }
            if (t.Length == 1 && char.IsLetterOrDigit(t[0]))
            {
                keyChar = char.ToUpperInvariant(t[0]);
            }
        }

        return keyChar != '\0' && (ctrl || alt || shift || meta);
    }

    private void DispatchAction(int id)
    {
        Action? cb;
        lock (_gate)
            _callbacks.TryGetValue(id, out cb);

        if (cb is not null)
            Dispatcher.UIThread.Post(cb);
    }

    #region macOS Carbon Hotkeys

    private delegate int CarbonEventHandlerDelegate(IntPtr nextHandler, IntPtr theEvent, IntPtr userData);

    [StructLayout(LayoutKind.Sequential)]
    private struct EventTypeSpec
    {
        public uint EventClass;
        public uint EventKind;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct EventHotKeyID
    {
        public uint Signature;
        public uint Id;
    }

    private bool RegisterMac(int id, bool ctrl, bool alt, bool shift, bool meta, char keyChar, out string? error)
    {
        error = null;
        if (!TryMapMacKeyCode(keyChar, out var keyCode))
        {
            error = $"不支持的按键：{keyChar}";
            return false;
        }

        EnsureMacEventHandler();

        uint modifiers = 0;
        if (meta) modifiers |= 1u << 8;  // cmdKey
        if (shift) modifiers |= 1u << 9; // shiftKey
        if (alt) modifiers |= 1u << 11;  // optionKey
        if (ctrl) modifiers |= 1u << 12; // controlKey

        var hotKeyId = new EventHotKeyID { Signature = 0x54524E53, Id = (uint)id }; // 'TRNS'
        var status = RegisterEventHotKey(keyCode, modifiers, hotKeyId, GetApplicationEventTarget(), 0, out var hotKeyRef);
        if (status != 0 || hotKeyRef == IntPtr.Zero)
        {
            error = "快捷键已被其他应用占用";
            return false;
        }

        _macRefs[id] = hotKeyRef;
        return true;
    }

    private void EnsureMacEventHandler()
    {
        if (_macEventHandlerRef != IntPtr.Zero)
            return;

        CarbonEventHandlerDelegate handler = OnMacHotKeyEvent;
        _macHandlerPin = GCHandle.Alloc(handler);
        var spec = new EventTypeSpec
        {
            EventClass = 0x6B657962, // 'keyb' kEventClassKeyboard
            EventKind = 6            // kEventHotKeyPressed
        };
        InstallEventHandler(
            GetApplicationEventTarget(),
            Marshal.GetFunctionPointerForDelegate(handler),
            1,
            ref spec,
            IntPtr.Zero,
            out _macEventHandlerRef);
    }

    private int OnMacHotKeyEvent(IntPtr nextHandler, IntPtr theEvent, IntPtr userData)
    {
        const uint kEventParamDirectObject = 0x2D2D2D2D; // '----'
        const uint typeEventHotKeyID = 0x686B6964;       // 'hkid'

        var status = GetEventParameter(
            theEvent,
            kEventParamDirectObject,
            typeEventHotKeyID,
            IntPtr.Zero,
            (uint)Marshal.SizeOf<EventHotKeyID>(),
            IntPtr.Zero,
            out var hotKeyId);

        if (status == 0)
        {
            DispatchAction((int)hotKeyId.Id);
            return 0;
        }

        return -9874; // eventNotHandledErr
    }

    private static bool TryMapMacKeyCode(char c, out uint keyCode)
    {
        keyCode = c switch
        {
            'A' => 0x00, 'S' => 0x01, 'D' => 0x02, 'F' => 0x03, 'H' => 0x04, 'G' => 0x05,
            'Z' => 0x06, 'X' => 0x07, 'C' => 0x08, 'V' => 0x09, 'B' => 0x0B, 'Q' => 0x0C,
            'W' => 0x0D, 'E' => 0x0E, 'R' => 0x0F, 'Y' => 0x10, 'T' => 0x11, '1' => 0x12,
            '2' => 0x13, '3' => 0x14, '4' => 0x15, '6' => 0x16, '5' => 0x17, '9' => 0x19,
            '7' => 0x1A, '8' => 0x1C, '0' => 0x1D, 'O' => 0x1F, 'U' => 0x20, 'I' => 0x22,
            'P' => 0x23, 'L' => 0x25, 'J' => 0x26, 'K' => 0x28, 'N' => 0x2D, 'M' => 0x2E,
            _ => 0xFF
        };
        return keyCode != 0xFF;
    }

    private const string CarbonLib = "/System/Library/Frameworks/Carbon.framework/Carbon";
    [DllImport(CarbonLib)] private static extern IntPtr GetApplicationEventTarget();
    [DllImport(CarbonLib)] private static extern int RegisterEventHotKey(uint inHotKeyCode, uint inHotKeyModifiers, EventHotKeyID inHotKeyID, IntPtr inTarget, uint inOptions, out IntPtr outRef);
    [DllImport(CarbonLib)] private static extern int UnregisterEventHotKey(IntPtr inHotKeyRef);
    [DllImport(CarbonLib)] private static extern int InstallEventHandler(IntPtr inTarget, IntPtr inHandler, uint inNumTypes, ref EventTypeSpec inList, IntPtr inUserData, out IntPtr outRef);
    [DllImport(CarbonLib)] private static extern int RemoveEventHandler(IntPtr inHandlerRef);
    [DllImport(CarbonLib)] private static extern int GetEventParameter(IntPtr inEvent, uint inName, uint inDesiredType, IntPtr outActualType, uint inBufferSize, IntPtr outActualSize, out EventHotKeyID outData);

    #endregion

    #region Windows RegisterHotKey

    private bool RegisterWindows(int id, bool ctrl, bool alt, bool shift, bool meta, char keyChar, out string? error)
    {
        error = null;
        uint mods = 0x4000; // MOD_NOREPEAT
        if (alt) mods |= 0x0001;
        if (ctrl) mods |= 0x0002;
        if (shift) mods |= 0x0004;
        if (meta) mods |= 0x0008;

        lock (_gate)
            _winRegistrations[id] = (mods, keyChar);

        RestartWindowsLoop();
        return true;
    }

    private void RestartWindowsLoop()
    {
        if (!OperatingSystem.IsWindows()) return;

        var oldCts = _winLoopCts;
        var oldThread = _winThreadId;
        _winLoopCts = null;
        _winThreadId = 0;

        if (oldCts is not null)
        {
            oldCts.Cancel();
            if (oldThread != 0)
                PostThreadMessage(oldThread, 0x0012 /* WM_QUIT */, IntPtr.Zero, IntPtr.Zero);
            oldCts.Dispose();
        }

        List<(int Id, uint Mods, uint Vk)> snapshot;
        lock (_gate)
        {
            if (_winRegistrations.Count == 0) return;
            snapshot = _winRegistrations.Select(kv => (kv.Key, kv.Value.Modifiers, kv.Value.Vk)).ToList();
        }

        var cts = new CancellationTokenSource();
        _winLoopCts = cts;
        var thread = new Thread(() =>
        {
            _winThreadId = GetCurrentThreadId();
            var registered = new List<int>();
            foreach (var (id, mods, vk) in snapshot)
            {
                if (RegisterHotKey(IntPtr.Zero, id, mods, vk))
                    registered.Add(id);
            }

            while (!cts.IsCancellationRequested && GetMessage(out var msg, IntPtr.Zero, 0, 0) > 0)
            {
                if (msg.Message == 0x0312 /* WM_HOTKEY */)
                    DispatchAction((int)msg.WParam);
            }

            foreach (var id in registered)
                UnregisterHotKey(IntPtr.Zero, id);
        })
        {
            IsBackground = true,
            Name = "TranslatorGlobalHotkeys"
        };
        thread.Start();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WinMsg
    {
        public IntPtr Hwnd;
        public uint Message;
        public IntPtr WParam;
        public IntPtr LParam;
        public uint Time;
        public int PtX;
        public int PtY;
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern bool RegisterHotKey(IntPtr hWnd, int id, uint fsModifiers, uint vk);
    [DllImport("user32.dll", SetLastError = true)] private static extern bool UnregisterHotKey(IntPtr hWnd, int id);
    [DllImport("user32.dll")] private static extern int GetMessage(out WinMsg lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);
    [DllImport("user32.dll")] private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("kernel32.dll")] private static extern uint GetCurrentThreadId();

    #endregion

    public void Dispose()
    {
        if (OperatingSystem.IsMacOS())
        {
            foreach (var hotKeyRef in _macRefs.Values)
            {
                if (hotKeyRef != IntPtr.Zero)
                    UnregisterEventHotKey(hotKeyRef);
            }
            _macRefs.Clear();

            if (_macEventHandlerRef != IntPtr.Zero)
            {
                RemoveEventHandler(_macEventHandlerRef);
                _macEventHandlerRef = IntPtr.Zero;
            }

            if (_macHandlerPin.IsAllocated)
                _macHandlerPin.Free();
        }
        else if (OperatingSystem.IsWindows())
        {
            lock (_gate)
                _winRegistrations.Clear();
            RestartWindowsLoop();
        }
    }
}
