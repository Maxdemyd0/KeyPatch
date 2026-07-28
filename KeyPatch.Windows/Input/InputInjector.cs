using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace KeyPatch.Windows.Input;

public static class InputInjector
{
    public static void InjectCorrection(int backspaceCount, string replacement, char delimiter)
    {
        if (backspaceCount <= 0 && string.IsNullOrEmpty(replacement) && delimiter == '\0')
            return;

        for (int i = 0; i < backspaceCount; i++)
        {
            SendKey(VK_BACK);
            Thread.Sleep(1);
        }

        if (!string.IsNullOrEmpty(replacement))
        {
            SendUnicodeString(replacement);
        }

        if (delimiter != '\0')
        {
            if (delimiter == '\r' || delimiter == '\n')
            {
                SendKey(VK_RETURN);
            }
            else if (delimiter == '\t')
            {
                SendKey(VK_TAB);
            }
            else
            {
                SendUnicodeString(delimiter.ToString());
            }
        }
    }

    private static void SendKey(ushort vk)
    {
        Native.INPUT[] inputs = new Native.INPUT[2];

        inputs[0].type = Native.INPUT_KEYBOARD;
        inputs[0].U.ki = new Native.KEYBDINPUT { wVk = vk, wScan = 0, dwFlags = 0, time = 0, dwExtraInfo = IntPtr.Zero };

        inputs[1].type = Native.INPUT_KEYBOARD;
        inputs[1].U.ki = new Native.KEYBDINPUT { wVk = vk, wScan = 0, dwFlags = Native.KEYEVENTF_KEYUP, time = 0, dwExtraInfo = IntPtr.Zero };

        if (Native.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Native.INPUT))) == 0)
        {
        }
    }

    private static void SendUnicodeString(string text)
    {
        if (string.IsNullOrEmpty(text))
            return;

        var inputs = new Native.INPUT[text.Length * 2];
        int idx = 0;
        foreach (char ch in text)
        {
            inputs[idx].type = Native.INPUT_KEYBOARD;
            inputs[idx].U.ki = new Native.KEYBDINPUT { wVk = 0, wScan = ch, dwFlags = Native.KEYEVENTF_UNICODE, time = 0, dwExtraInfo = IntPtr.Zero };
            idx++;
            inputs[idx].type = Native.INPUT_KEYBOARD;
            inputs[idx].U.ki = new Native.KEYBDINPUT { wVk = 0, wScan = ch, dwFlags = Native.KEYEVENTF_UNICODE | Native.KEYEVENTF_KEYUP, time = 0, dwExtraInfo = IntPtr.Zero };
            idx++;
        }

        if (Native.SendInput((uint)inputs.Length, inputs, Marshal.SizeOf(typeof(Native.INPUT))) == 0)
        {
        }
    }

    private const ushort VK_BACK = 0x08;
    private const ushort VK_RETURN = 0x0D;
    private const ushort VK_TAB = 0x09;

    private static class Native
    {
        public const int INPUT_MOUSE = 0;
        public const int INPUT_KEYBOARD = 1;
        public const int INPUT_HARDWARE = 2;

        public const uint KEYEVENTF_EXTENDEDKEY = 0x0001;
        public const uint KEYEVENTF_KEYUP = 0x0002;
        public const uint KEYEVENTF_UNICODE = 0x0004;
        public const uint KEYEVENTF_SCANCODE = 0x0008;

        [StructLayout(LayoutKind.Sequential)]
        public struct INPUT
        {
            public int type;
            public InputUnion U;
        }

        [StructLayout(LayoutKind.Explicit)]
        public struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        public struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }

        [DllImport("user32.dll", SetLastError = true)]
        public static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);
    }
}
