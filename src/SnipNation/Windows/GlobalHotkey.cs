using System.Runtime.InteropServices;
using System.Windows.Interop;
using System.Windows.Threading;
using static SnipNation.Windows.NativeMethods;

namespace SnipNation.Windows;

internal enum CaptureShortcut
{
    Print = 1,
    Alternate = 2
}

internal sealed class GlobalHotkey : IDisposable
{
    private readonly HwndSource _messages = new(new HwndSourceParameters("SnipNation hotkey")
    {
        ParentWindow = new nint(-3) // HWND_MESSAGE
    });
    private readonly KeyboardCallback _printScreen;
    private Dispatcher? _keyboardDispatcher;
    private nint _hook;
    private bool _printHeld;

    internal GlobalHotkey()
    {
        _messages.AddHook(HandleMessage);
        _printScreen = HandlePrintScreen;
    }

    internal event Action? Pressed;
    internal CaptureShortcut? Registered { get; private set; }

    internal bool TryRegister(CaptureShortcut shortcut, bool renew = false)
    {
        if (Registered == shortcut && (!renew || shortcut != CaptureShortcut.Print))
            return true;

        if (shortcut == CaptureShortcut.Print)
        {
            _keyboardDispatcher ??= StartKeyboardDispatcher();
            if (!_keyboardDispatcher.Invoke(RegisterPrintScreen))
                return false;
            if (Registered == CaptureShortcut.Alternate)
                UnregisterHotKey(_messages.Handle, (int)CaptureShortcut.Alternate);
        }
        else
        {
            if (!RegisterHotKey(_messages.Handle, (int)shortcut, NoRepeat | ControlAndShift, PrintScreen))
                return false;
            _keyboardDispatcher?.Invoke(RemovePrintScreen);
        }

        Registered = shortcut;
        return true;
    }

    public void Dispose()
    {
        if (Registered == CaptureShortcut.Alternate)
            UnregisterHotKey(_messages.Handle, (int)CaptureShortcut.Alternate);
        Registered = null;
        _keyboardDispatcher?.Invoke(RemovePrintScreen);
        _keyboardDispatcher?.BeginInvokeShutdown(DispatcherPriority.Send);
        _messages.Dispose();
    }

    private static Dispatcher StartKeyboardDispatcher()
    {
        // Windows can remove a slow keyboard hook. Keep it responsive during capture and rendering.
        var ready = new TaskCompletionSource<Dispatcher>(TaskCreationOptions.RunContinuationsAsynchronously);
        var thread = new Thread(() =>
        {
            ready.SetResult(Dispatcher.CurrentDispatcher);
            Dispatcher.Run();
        }) { IsBackground = true, Name = "SnipNation keyboard shortcut" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        return ready.Task.GetAwaiter().GetResult();
    }

    private bool RegisterPrintScreen()
    {
        const int lowLevelKeyboard = 13;
        var hook = SetWindowsHookEx(lowLevelKeyboard, _printScreen, GetModuleHandle(null), 0);
        if (hook == 0)
            return false;

        RemovePrintScreen();
        _hook = hook;
        return true;
    }

    private void RemovePrintScreen()
    {
        if (_hook != 0)
        {
            UnhookWindowsHookEx(_hook);
            _hook = 0;
            _printHeld = false;
        }
    }

    private nint HandlePrintScreen(int code, nint message, nint data)
    {
        if (code == 0 && Marshal.ReadInt32(data) == PrintScreen)
        {
            if (message.ToInt32() == 0x0100)
            {
                if (!_printHeld && !IsDown(0x10) && !IsDown(0x11) && !IsDown(0x12) && !IsDown(0x5B) && !IsDown(0x5C))
                {
                    _printHeld = true;
                    _ = _messages.Dispatcher.InvokeAsync(() =>
                    {
                        if (Registered == CaptureShortcut.Print)
                            Pressed?.Invoke();
                    });
                }
                if (_printHeld)
                    return 1;
            }
            else if (message.ToInt32() is 0x0101 or 0x0105 && _printHeld)
            {
                _printHeld = false;
                return 1;
            }
        }
        return CallNextHookEx(0, code, message, data);
    }

    private static bool IsDown(int key) => GetAsyncKeyState(key) < 0;

    private nint HandleMessage(nint hwnd, int message, nint wParam, nint lParam, ref bool handled)
    {
        if (message == HotkeyMessage && Registered is { } shortcut && wParam.ToInt32() == (int)shortcut)
        {
            handled = true;
            Pressed?.Invoke();
        }
        return 0;
    }
}
