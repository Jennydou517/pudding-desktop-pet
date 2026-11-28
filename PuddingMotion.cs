using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Pudding
{
    public enum InputKind { Key, LeftClick, RightClick, MiddleClick }

    public sealed class PetInput
    {
        public readonly InputKind Kind;
        public readonly string Label;

        public PetInput(InputKind kind, string label)
        {
            Kind = kind;
            Label = label;
        }
    }

    public sealed class InputFeed : IDisposable
    {
        private const int WindowMessage = 0x00FF;
        private const uint ReadInput = 0x10000003;
        private const uint InputSink = 0x100;
        private const uint RemoveDevice = 1;
        private static readonly int HeaderSize = 8 + IntPtr.Size * 2;
        private readonly byte[] packet = new byte[64];
        private readonly Queue<PetInput> pending = new Queue<PetInput>();
        private readonly HwndSource source;
        private readonly HwndSourceHook hook;
        private bool enabled = true;
        private bool disposed;
        private bool leftShift;
        private bool rightShift;
        private bool capsLock;
        private bool capsHeld;

        public InputFeed(IntPtr hwnd)
        {
            source = HwndSource.FromHwnd(hwnd);
            hook = Receive;
            capsLock = (GetKeyState(0x14) & 1) != 0;
            Register(hwnd, InputSink);
            source.AddHook(hook);
        }

        public bool Enabled
        {
            get { return enabled; }
            set
            {
                enabled = value;
                if (!enabled) pending.Clear();
            }
        }

        public PetInput Read()
        {
            return pending.Count == 0 ? null : pending.Dequeue();
        }

        public int PendingCount { get { return pending.Count; } }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            if (!source.IsDisposed) source.RemoveHook(hook);
            RegisterRawInputDevices(Devices(IntPtr.Zero, RemoveDevice), 2, DeviceSize);
            pending.Clear();
        }

        private IntPtr Receive(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message != WindowMessage) return IntPtr.Zero;
            uint size = (uint)packet.Length;
            uint read = GetRawInputData(lParam, ReadInput, packet, ref size, (uint)HeaderSize);
            if (read != uint.MaxValue) ProcessPacket(read);
            return IntPtr.Zero;
        }

        private void ProcessPacket(uint read)
        {
            if (read < HeaderSize + 8) return;
            uint kind = BitConverter.ToUInt32(packet, 0);
            if (kind == 1 && read >= HeaderSize + 16)
            {
                ushort scan = BitConverter.ToUInt16(packet, HeaderSize);
                ushort flags = BitConverter.ToUInt16(packet, HeaderSize + 2);
                ushort key = BitConverter.ToUInt16(packet, HeaderSize + 6);
                bool down = (flags & 1) == 0;
                if (key == 0xFF) return;
                if (key == 0x10 || key == 0xA0 || key == 0xA1)
                {
                    if ((flags & 6) != 0) return;
                    if (key == 0xA1 || scan == 0x36) rightShift = down;
                    else leftShift = down;
                }
                if (key == 0x14)
                {
                    if (down && !capsHeld) capsLock = !capsLock;
                    capsHeld = down;
                }
                if (down && enabled)
                    Enqueue(new PetInput(InputKind.Key, KeyLabel(key, scan, flags, leftShift || rightShift, capsLock)));
            }
            else if (kind == 0 && enabled)
            {
                ushort buttons = BitConverter.ToUInt16(packet, HeaderSize + 4);
                if ((buttons & 0x01) != 0) Enqueue(new PetInput(InputKind.LeftClick, "左键"));
                if ((buttons & 0x04) != 0) Enqueue(new PetInput(InputKind.RightClick, "右键"));
                if ((buttons & 0x10) != 0) Enqueue(new PetInput(InputKind.MiddleClick, "中键"));
            }
        }

        private void Enqueue(PetInput input)
        {
            // Limit stale animations if the UI thread falls behind during key repeat.
            if (pending.Count < 64) pending.Enqueue(input);
        }

        public static string KeyLabel(int key, int scan, int flags, bool shift, bool capsLock)
        {
            if (key >= 0x41 && key <= 0x5A)
                return ((char)((shift ^ capsLock) ? key : key + 32)).ToString();
            if (key >= 0x30 && key <= 0x39)
                return (shift ? ")!@#$%^&*("[key - 0x30] : (char)key).ToString();
            if (key >= 0x60 && key <= 0x69) return (key - 0x60).ToString();
            if (key >= 0x70 && key <= 0x87) return "F" + (key - 0x6F);
            switch (key)
            {
                case 0x08: return "退格";
                case 0x09: return "Tab";
                case 0x0D: return "回车";
                case 0x10: case 0xA0: case 0xA1: return "Shift";
                case 0x11: case 0xA2: case 0xA3: return "Ctrl";
                case 0x12: case 0xA4: case 0xA5: return "Alt";
                case 0x14: return "Caps";
                case 0x1B: return "Esc";
                case 0x20: return "空格";
                case 0x25: return "←";
                case 0x26: return "↑";
                case 0x27: return "→";
                case 0x28: return "↓";
                case 0x2E: return "Delete";
                case 0x5B: case 0x5C: return "Win";
                case 0x6A: return "*";
                case 0x6B: return "+";
                case 0x6D: return "-";
                case 0x6E: return ".";
                case 0x6F: return "/";
                case 0xBA: return shift ? ":" : ";";
                case 0xBB: return shift ? "+" : "=";
                case 0xBC: return shift ? "<" : ",";
                case 0xBD: return shift ? "_" : "-";
                case 0xBE: return shift ? ">" : ".";
                case 0xBF: return shift ? "?" : "/";
                case 0xC0: return shift ? "~" : "`";
                case 0xDB: return shift ? "{" : "[";
                case 0xDC: return shift ? "|" : "\\";
                case 0xDD: return shift ? "}" : "]";
                case 0xDE: return shift ? "\"" : "'";
            }
            var name = new StringBuilder(32);
            int position = (scan << 16) | ((flags & 2) != 0 ? 1 << 24 : 0);
            return GetKeyNameText(position, name, name.Capacity) > 0 ? name.ToString() : "键";
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RawDevice
        {
            public ushort UsagePage;
            public ushort Usage;
            public uint Flags;
            public IntPtr Target;
        }

        private static readonly uint DeviceSize = (uint)Marshal.SizeOf(typeof(RawDevice));

        private static RawDevice[] Devices(IntPtr target, uint flags)
        {
            return new[]
            {
                new RawDevice { UsagePage = 1, Usage = 6, Target = target, Flags = flags },
                new RawDevice { UsagePage = 1, Usage = 2, Target = target, Flags = flags }
            };
        }

        private static void Register(IntPtr target, uint flags)
        {
            if (!RegisterRawInputDevices(Devices(target, flags), 2, DeviceSize))
                throw new Win32Exception(Marshal.GetLastWin32Error());
        }

        [DllImport("user32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool RegisterRawInputDevices(RawDevice[] devices, uint count, uint deviceSize);

        [DllImport("user32.dll")]
        private static extern uint GetRawInputData(IntPtr input, uint command, [Out] byte[] data, ref uint size, uint headerSize);

        [DllImport("user32.dll")]
        private static extern short GetKeyState(int key);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetKeyNameText(int position, StringBuilder text, int size);
    }

    public sealed class Forepaws
    {
        private const int Quality = 2;
        private const int Width = 290 * Quality;
        private const int Height = 217 * Quality;
        private const int Stride = Width * 4;
        private static readonly Int32Rect Patch = new Int32Rect(0, 105 * Quality, 174 * Quality, 106 * Quality);
        private readonly byte[] original = new byte[Stride * Height];
        private readonly byte[] pose = new byte[Patch.Width * Patch.Height * 4];
        private double lastX = double.NaN;
        private double lastY = double.NaN;
        private double lastSecondX = double.NaN;
        private double lastSecondY = double.NaN;

        public WriteableBitmap Image { get; private set; }

        public Forepaws(BitmapSource texture)
        {
            var drawing = new DrawingVisual();
            using (DrawingContext context = drawing.RenderOpen())
                context.DrawImage(texture, new Rect(35 * Quality, 21 * Quality, 238 * Quality, 157 * Quality));
            var rendered = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
            rendered.Render(drawing);
            rendered.CopyPixels(original, Stride, 0);
            Image = new WriteableBitmap(rendered);
        }

        public void Move(double x, double y, double secondX, double secondY)
        {
            if (Math.Abs(lastX - x) < 0.15 && Math.Abs(lastY - y) < 0.15 &&
                Math.Abs(lastSecondX - secondX) < 0.15 && Math.Abs(lastSecondY - secondY) < 0.15) return;
            lastX = x;
            lastY = y;
            lastSecondX = secondX;
            lastSecondY = secondY;
            double dx = x * Quality;
            double dy = y * Quality;
            double secondDx = secondX * Quality;
            double secondDy = secondY * Quality;
            int output = 0;
            for (int row = Patch.Y; row < Patch.Y + Patch.Height; row++)
            {
                for (int column = 0; column < Patch.Width; column++)
                {
                    double sx = column;
                    double sy = row;
                    // Work backwards from the destination pixel to preserve the original paw outline.
                    for (int iteration = 0; iteration < 7; iteration++)
                    {
                        double blend = (1 - Smooth(57 * Quality, 108 * Quality, sx))
                            * Smooth(105 * Quality, 163 * Quality, sy);
                        double secondBlend = Smooth(97 * Quality, 117 * Quality, sx)
                            * (1 - Smooth(141 * Quality, 163 * Quality, sx))
                            * Smooth(131 * Quality, 167 * Quality, sy);
                        double nextX = column - dx * blend - secondDx * secondBlend;
                        double nextY = row - dy * blend - secondDy * secondBlend;
                        if (Math.Abs(nextX - sx) + Math.Abs(nextY - sy) < 0.06) break;
                        sx = nextX;
                        sy = nextY;
                    }
                    Sample(sx, sy, output);
                    output += 4;
                }
            }
            Image.WritePixels(Patch, pose, Patch.Width * 4, 0);
        }

        private void Sample(double x, double y, int destination)
        {
            if (x < 0 || x >= Width - 1 || y < 0 || y >= Height - 1)
            {
                Array.Clear(pose, destination, 4);
                return;
            }
            int ix = (int)x;
            int iy = (int)y;
            int index = iy * Stride + ix * 4;
            double fx = x - ix;
            double fy = y - iy;
            for (int channel = 0; channel < 4; channel++)
            {
                int start = index + channel;
                double top = original[start] + fx * (original[start + 4] - original[start]);
                double bottom = original[start + Stride] + fx * (original[start + Stride + 4] - original[start + Stride]);
                pose[destination + channel] = (byte)(top + fy * (bottom - top) + .5);
            }
        }

        private static double Smooth(double from, double to, double value)
        {
            if (value <= from) return 0;
            if (value >= to) return 1;
            double t = (value - from) / (to - from);
            return t * t * (3 - 2 * t);
        }
    }
}
