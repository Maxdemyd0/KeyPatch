using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using System.Runtime.InteropServices;
using System.Threading;
using KeyPatch.Core.Models;
using KeyPatch.Windows.Input;
using KeyPatch.Windows.Spelling;

namespace KeyPatch.Windows.Hooks;

public sealed class KeyboardHookService : IDisposable
{
    private IntPtr _hookHandle = IntPtr.Zero;
    private NativeMethods.LowLevelKeyboardProc _proc;

    private readonly StringBuilder _wordBuffer = new(64);
    private static int _injectionGuard = 0;

    private static readonly HashSet<char> WordDelimiters = new(" \t\r\n.,!?:;\"'()[]{}<>-_/\\".ToCharArray());

    private readonly Func<List<CorrectionEntry>> _getCorrectionsSnapshot;
    private readonly Func<string, string?>? _getAutomaticSuggestion;
    private readonly CancellationTokenSource _cts = new();

    public KeyboardHookService(
        Func<List<CorrectionEntry>> getCorrectionsSnapshot,
        Func<string, string?>? getAutomaticSuggestion = null)
    {
        _getCorrectionsSnapshot = getCorrectionsSnapshot ?? throw new ArgumentNullException(nameof(getCorrectionsSnapshot));
        _getAutomaticSuggestion = getAutomaticSuggestion;
        _proc = HookCallback;
    }

    public void Start()
    {
        if (_hookHandle != IntPtr.Zero)
            return;

        IntPtr moduleHandle = NativeMethods.GetModuleHandle(IntPtr.Zero);
        _hookHandle = NativeMethods.SetWindowsHookEx(NativeMethods.WH_KEYBOARD_LL, _proc, moduleHandle, 0);

        if (_hookHandle == IntPtr.Zero)
        {
            throw new InvalidOperationException("Failed to install keyboard hook.");
        }
    }

    public void Dispose()
    {
        _cts.Cancel();

        if (_hookHandle != IntPtr.Zero)
        {
            NativeMethods.UnhookWindowsHookEx(_hookHandle);
            _hookHandle = IntPtr.Zero;
        }
    }

    private IntPtr HookCallback(int nCode, IntPtr wParam, IntPtr lParam)
    {
        try
        {
            if (nCode >= 0)
            {
                var kb = Marshal.PtrToStructure<NativeMethods.KBDLLHOOKSTRUCT>(lParam);

                const int LLKHF_INJECTED = 0x10;
                if ((kb.flags & LLKHF_INJECTED) != 0)
                {
                    return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
                }

                bool isKeyDown = wParam == (IntPtr)NativeMethods.WM_KEYDOWN || wParam == (IntPtr)NativeMethods.WM_SYSKEYDOWN;
                bool isKeyUp = wParam == (IntPtr)NativeMethods.WM_KEYUP || wParam == (IntPtr)NativeMethods.WM_SYSKEYUP;

                if (isKeyDown)
                {
                    var result = HandleKeyDown(kb.vkCode);

                    if (result.suppress)
                    {
                        Task.Run(() => ProcessCompletedWordDeferred(result.originalWord, result.originalLength, result.delimiter), _cts.Token);

                        return (IntPtr)1;
                    }
                }
                else if (isKeyUp)
                {
                }
            }
        }
        catch
        {
        }

        return NativeMethods.CallNextHookEx(_hookHandle, nCode, wParam, lParam);
    }

    private (bool suppress, string originalWord, int originalLength, char delimiter) HandleKeyDown(uint vk)
    {
        if (IsNavigationOrFocusKey(vk))
        {
            lock (_wordBuffer)
            {
                _wordBuffer.Clear();
            }
            return (false, string.Empty, 0, '\0');
        }

        if (vk == NativeMethods.VK_BACK)
        {
            lock (_wordBuffer)
            {
                if (_wordBuffer.Length > 0)
                    _wordBuffer.Remove(_wordBuffer.Length - 1, 1);
            }
            return (false, string.Empty, 0, '\0');
        }

        if (TryGetCharFromKey((int)vk, out char ch))
        {
            if (WordDelimiters.Contains(ch))
            {
                string word;
                int length;
                lock (_wordBuffer)
                {
                    word = _wordBuffer.ToString();
                    length = word.Length;
                    _wordBuffer.Clear();
                }

                char delimiter = ch;

                if (!string.IsNullOrEmpty(word))
                {
                    return (true, word, length, delimiter);
                }

                return (false, string.Empty, 0, '\0');
            }

            lock (_wordBuffer)
            {
                _wordBuffer.Append(ch);

                if (_wordBuffer.Length > 128)
                    _wordBuffer.Remove(0, _wordBuffer.Length - 128);
            }

            return (false, string.Empty, 0, '\0');
        }

        lock (_wordBuffer)
        {
            _wordBuffer.Clear();
        }

        return (false, string.Empty, 0, '\0');
    }

    private async Task ProcessCompletedWordDeferred(string typedWord, int originalLength, char delimiter)
    {
        try
        {
            List<CorrectionEntry> corrections = _getCorrectionsSnapshot();
            if (corrections is null || corrections.Count == 0)
            {
                Interlocked.Exchange(ref _injectionGuard, 1);
                try
                {
                    InputInjector.InjectCorrection(0, string.Empty, delimiter);
                }
                finally
                {
                    Interlocked.Exchange(ref _injectionGuard, 0);
                }
                return;
            }

            CorrectionEntry? match = null;
            foreach (var c in corrections)
            {
                if (!c.IsEnabled) continue;
                if (string.Equals(c.Typed, typedWord, StringComparison.OrdinalIgnoreCase))
                {
                    match = c;
                    break;
                }
            }

            string? replacement = match?.Replacement;
            if (replacement is null)
            {
                replacement = _getAutomaticSuggestion?.Invoke(typedWord) ??
                    WindowsSpellChecker.GetConservativeSuggestion(typedWord);
            }

            if (replacement is null)
            {
                Interlocked.Exchange(ref _injectionGuard, 1);
                try
                {
                    InputInjector.InjectCorrection(0, string.Empty, delimiter);
                }
                finally
                {
                    Interlocked.Exchange(ref _injectionGuard, 0);
                }

                return;
            }

            replacement = PreserveCapitalization(typedWord, replacement);

            await Task.Run(() =>
            {
                try
                {
                    Interlocked.Exchange(ref _injectionGuard, 1);
                    InputInjector.InjectCorrection(originalLength, replacement, delimiter);
                }
                finally
                {
                    Interlocked.Exchange(ref _injectionGuard, 0);
                }
            });
        }
        catch
        {
        }
    }

    private static string PreserveCapitalization(string typed, string replacement)
    {
        if (string.IsNullOrEmpty(typed) || string.IsNullOrEmpty(replacement))
            return replacement;

        if (typed.ToUpperInvariant() == typed)
            return replacement.ToUpperInvariant();

        if (char.IsUpper(typed[0]))
            return char.ToUpperInvariant(replacement[0]) + (replacement.Length > 1 ? replacement.Substring(1) : string.Empty);

        if (typed.ToLowerInvariant() == typed)
            return replacement.ToLowerInvariant();

        return replacement;
    }

    private bool TryGetCharFromKey(int virtualKey, out char ch)
    {
        ch = '\0';

        byte[] keyboardState = new byte[256];
        if (!NativeMethods.GetKeyboardState(keyboardState))
            return false;

        uint scanCode = NativeMethods.MapVirtualKey((uint)virtualKey, NativeMethods.MAPVK_VK_TO_VSC);
        StringBuilder sb = new(5);

        int result = NativeMethods.ToUnicodeEx((uint)virtualKey, scanCode, keyboardState, sb, sb.Capacity, 0, NativeMethods.GetKeyboardLayout(0));
        if (result > 0)
        {
            ch = sb[0];
            return true;
        }

        return false;
    }

    private bool IsNavigationOrFocusKey(uint vk)
    {
        if (vk == NativeMethods.VK_LEFT || vk == NativeMethods.VK_RIGHT || vk == NativeMethods.VK_UP || vk == NativeMethods.VK_DOWN)
            return true;
        if (vk == NativeMethods.VK_HOME || vk == NativeMethods.VK_END || vk == NativeMethods.VK_PRIOR || vk == NativeMethods.VK_NEXT)
            return true;
        if (vk == NativeMethods.VK_TAB || vk == NativeMethods.VK_ESCAPE || vk == NativeMethods.VK_DELETE)
            return true;
        if (vk >= NativeMethods.VK_F1 && vk <= NativeMethods.VK_F24)
            return true;
        if (vk == NativeMethods.VK_CONTROL || vk == NativeMethods.VK_MENU || vk == NativeMethods.VK_LWIN || vk == NativeMethods.VK_RWIN)
            return true;

        return false;
    }

    private static class NativeMethods
    {
        public const int WH_KEYBOARD_LL = 13;
        public const int WM_KEYDOWN = 0x0100;
        public const int WM_KEYUP = 0x0101;
        public const int WM_SYSKEYDOWN = 0x0104;
        public const int WM_SYSKEYUP = 0x0105;

        public const int VK_BACK = 0x08;
        public const int VK_TAB = 0x09;
        public const int VK_ESCAPE = 0x1B;
        public const int VK_DELETE = 0x2E;
        public const int VK_LEFT = 0x25;
        public const int VK_UP = 0x26;
        public const int VK_RIGHT = 0x27;
        public const int VK_DOWN = 0x28;
        public const int VK_HOME = 0x24;
        public const int VK_END = 0x23;
        public const int VK_PRIOR = 0x21;
        public const int VK_NEXT = 0x22;
        public const int VK_CONTROL = 0x11;
        public const int VK_MENU = 0x12;
        public const int VK_LWIN = 0x5B;
        public const int VK_RWIN = 0x5C;
        public const int VK_F1 = 0x70;
        public const int VK_F24 = 0x87;

        public const int MAPVK_VK_TO_VSC = 0;

        [StructLayout(LayoutKind.Sequential)]
        public struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [UnmanagedFunctionPointer(CallingConvention.Winapi)]
        public delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("user32.dll", SetLastError = true)]
        public static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        public static extern bool UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        public static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll", CharSet = CharSet.Auto)]
        public static extern IntPtr GetModuleHandle(IntPtr lpModuleName);

        [DllImport("user32.dll")]
        public static extern short VkKeyScanEx(char ch, IntPtr dwhkl);

        [DllImport("user32.dll")]
        public static extern int ToUnicodeEx(uint wVirtKey, uint wScanCode, byte[] lpKeyState,
            [Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pwszBuff, int cchBuff, uint wFlags, IntPtr dwhkl);

        [DllImport("user32.dll")]
        public static extern bool GetKeyboardState(byte[] lpKeyState);

        [DllImport("user32.dll")]
        public static extern uint MapVirtualKey(uint uCode, uint uMapType);

        [DllImport("user32.dll")]
        public static extern IntPtr GetKeyboardLayout(uint idThread);
    }
}
