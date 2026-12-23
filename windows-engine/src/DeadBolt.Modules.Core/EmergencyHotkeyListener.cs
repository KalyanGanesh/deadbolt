using System.Runtime.InteropServices;
using DeadBolt.Core;

namespace DeadBolt.Modules.Core;

/// <summary>
/// Registers the global Windows emergency hotkey (Ctrl+Alt+Shift+U) on a lightweight
/// dedicated message-pump thread and invokes EmergencyExitCoordinator immediately when pressed.
/// Safely no-ops in headless / non-interactive sessions.
/// </summary>
internal sealed partial class EmergencyHotkeyListener(EmergencyExitCoordinator coordinator) : IDisposable
{
    private const int HotkeyId = 0xDB01;
    private const uint WM_HOTKEY = 0x0312;
    private const uint WM_QUIT = 0x0012;
    private const uint MOD_ALT = 0x0001;
    private const uint MOD_CONTROL = 0x0002;
    private const uint MOD_SHIFT = 0x0004;
    private const uint MOD_NOREPEAT = 0x4000;
    private const uint VK_U = 0x55;

    private Thread? _thread;
    private uint _threadId;
    private volatile bool _registered;

    public bool IsRegistered => _registered;

    public void Start()
    {
        if (!OperatingSystem.IsWindows() || _thread is not null) return;

        _thread = new Thread(MessageLoop)
        {
            IsBackground = true,
            Name = "DeadBolt-EmergencyHotkey",
        };
        _thread.Start();
    }

    private void MessageLoop()
    {
        _threadId = GetCurrentThreadId();
        try
        {
            _registered = RegisterHotKey(
                nint.Zero,
                HotkeyId,
                MOD_CONTROL | MOD_ALT | MOD_SHIFT | MOD_NOREPEAT,
                VK_U);

            if (!_registered) return;

            while (GetMessageW(out var msg, nint.Zero, 0, 0) > 0)
            {
                if (msg.message == WM_HOTKEY && msg.wParam == HotkeyId)
                {
                    coordinator.TriggerEmergencyExit("global_hotkey");
                }
            }
        }
        catch
        {
            // Non-interactive service/CI session without a desktop station.
        }
        finally
        {
            if (_registered)
            {
                UnregisterHotKey(nint.Zero, HotkeyId);
                _registered = false;
            }
        }
    }

    public void Dispose()
    {
        if (_threadId != 0 && OperatingSystem.IsWindows())
        {
            PostThreadMessageW(_threadId, WM_QUIT, nint.Zero, nint.Zero);
        }
        _thread?.Join(TimeSpan.FromSeconds(1));
        _thread = null;
        _threadId = 0;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int x;
        public int y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public nint hwnd;
        public uint message;
        public nint wParam;
        public nint lParam;
        public uint time;
        public POINT pt;
    }

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool RegisterHotKey(nint hWnd, int id, uint fsModifiers, uint vk);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool UnregisterHotKey(nint hWnd, int id);

    [LibraryImport("user32.dll")]
    private static partial int GetMessageW(out MSG lpMsg, nint hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool PostThreadMessageW(uint idThread, uint msg, nint wParam, nint lParam);

    [LibraryImport("kernel32.dll")]
    private static partial uint GetCurrentThreadId();
}
