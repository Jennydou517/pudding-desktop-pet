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
        private ushort heldMouseButtons;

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
        public PetInput Peek() { return pending.Count == 0 ? null : pending.Peek(); }
        public Action KeySound { get; set; }
        public bool MouseButtonHeld { get { return heldMouseButtons != 0; } }

        public static Point? CursorPosition()
        {
            ScreenPoint cursor;
            return GetCursorPos(out cursor) ? (Point?)new Point(cursor.X, cursor.Y) : null;
        }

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
                {
                    if (KeySound != null) KeySound();
                    Enqueue(new PetInput(InputKind.Key, KeyLabel(key, scan, flags, leftShift || rightShift, capsLock)));
                }
            }
            else if (kind == 0)
            {
                ushort buttons = BitConverter.ToUInt16(packet, HeaderSize + 4);
                heldMouseButtons = (ushort)((heldMouseButtons | (buttons & 0x15)) & ~((buttons >> 1) & 0x15));
                if (!enabled) return;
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

        [StructLayout(LayoutKind.Sequential)]
        private struct ScreenPoint
        {
            public int X;
            public int Y;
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

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetCursorPos(out ScreenPoint point);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetKeyNameText(int position, StringBuilder text, int size);
    }

    public sealed class PetPose
    {
        private const int Quality = 2;
        private const int Width = 290 * Quality;
        private const int Height = 217 * Quality;
        private const int Stride = Width * 4;
        private readonly Pupil[] pupils;
        private readonly byte[] original = new byte[Stride * Height];
        private double lastLookX = double.NaN;
        private double lastLookY = double.NaN;

        public WriteableBitmap Image { get; private set; }
        public Point EyeCenter { get; private set; }

        public PetPose(BitmapSource texture)
        {
            var placement = new Rect(87, 5, 129, 171);
            pupils = new[]
            {
                new Pupil(120.8, 61.0, 118.8, 60.9, 5.2, 8.7, 131, 210, 252),
                new Pupil(153.2, 61.2, 155.0, 61.0, 5.3, 8.6, 131, 210, 252)
            };
            EyeCenter = new Point(137, 61);
            var drawing = new DrawingVisual();
            using (DrawingContext context = drawing.RenderOpen())
                context.DrawImage(texture, new Rect(placement.X * Quality, placement.Y * Quality,
                    placement.Width * Quality, placement.Height * Quality));
            var rendered = new RenderTargetBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32);
            rendered.Render(drawing);
            rendered.CopyPixels(original, Stride, 0);
            Image = new WriteableBitmap(rendered);
            Look(0, 0);
        }

        public void Look(double x, double y)
        {
            if (Math.Abs(lastLookX - x) < .012 && Math.Abs(lastLookY - y) < .012) return;
            lastLookX = x;
            lastLookY = y;
            foreach (Pupil pupil in pupils) pupil.Render(Image, original, x, y);
        }

        private static double Smooth(double from, double to, double value)
        {
            if (value <= from) return 0;
            if (value >= to) return 1;
            double t = (value - from) / (to - from);
            return t * t * (3 - 2 * t);
        }

        private sealed class Pupil
        {
            private readonly double oldX, oldY, centerX, centerY, radiusX, radiusY;
            private readonly byte[] iris;
            private readonly Int32Rect area;
            private readonly byte[] pixels;

            public Pupil(double oldX, double oldY, double centerX, double centerY, double radiusX, double radiusY,
                byte blue, byte green, byte red)
            {
                this.oldX = oldX * Quality;
                this.oldY = oldY * Quality;
                this.centerX = centerX * Quality;
                this.centerY = centerY * Quality;
                this.radiusX = radiusX * Quality;
                this.radiusY = radiusY * Quality;
                iris = new[] { blue, green, red };
                int x = (int)Math.Floor((Math.Min(oldX, centerX) - radiusX - 6) * Quality);
                int y = (int)Math.Floor((Math.Min(oldY, centerY) - radiusY - 5) * Quality);
                int right = (int)Math.Ceiling((Math.Max(oldX, centerX) + radiusX + 6) * Quality);
                int bottom = (int)Math.Ceiling((Math.Max(oldY, centerY) + radiusY + 5) * Quality);
                area = new Int32Rect(x, y, right - x, bottom - y);
                pixels = new byte[area.Width * area.Height * 4];
            }

            public void Render(WriteableBitmap bitmap, byte[] original, double x, double y)
            {
                double newX = centerX + x * 3.5 * Quality;
                double newY = centerY + y * 2.7 * Quality;
                int offset = 0;
                for (int row = area.Y; row < area.Y + area.Height; row++)
                {
                    for (int col = area.X; col < area.X + area.Width; col++)
                    {
                        int index = row * Stride + col * 4;
                        // The original dark pupil is inside the golden iris. Leave the painted rim intact.
                        double oldDistance = Distance(col, row, oldX, oldY);
                        double fill = oldDistance < 1.29
                            ? Smooth(8, 23, iris[1] - original[index + 1])
                            : 0;
                        double ink = Math.Min(1, Math.Max(0, (1.055 - Distance(col, row, newX, newY)) * 16));
                        for (int channel = 0; channel < 3; channel++)
                        {
                            double background = original[index + channel] + fill * (iris[channel] - original[index + channel]);
                            int color = channel == 0 ? 30 : channel == 1 ? 38 : 48;
                            pixels[offset + channel] = (byte)(background + ink * (color - background) + .5);
                        }
                        pixels[offset + 3] = original[index + 3];
                        offset += 4;
                    }
                }
                bitmap.WritePixels(area, pixels, area.Width * 4, 0);
            }

            private double Distance(double x, double y, double originX, double originY)
            {
                double dx = (x - originX) / radiusX;
                double dy = (y - originY) / radiusY;
                return Math.Sqrt(dx * dx + dy * dy);
            }
        }
    }

    public sealed class SpriteSequence
    {
        private const int Width = 290;
        private const int Height = 217;
        private const int Stride = Width * 4;
        private const int Columns = 5;
        private const int AtlasFrameCount = 10;
        private const int RestFrameStart = 13;
        private const int RestFrameCount = 12;
        private const int FrameCount = RestFrameStart + RestFrameCount;
        private static readonly Int32Rect Bounds = new Int32Rect(0, 0, Width, Height);
        private readonly byte[][] frames = new byte[FrameCount + 1][];
        private readonly byte[][][] expressions = new byte[4][][];
        private readonly byte[] output = new byte[Stride * Height];
        private readonly byte[] contactOutput = new byte[Stride * Height];
        private readonly Dictionary<int, float[]> motion = new Dictionary<int, float[]>();
        // Face, moving forepaw, supporting forepaw. Points share the stage coordinate system.
        private static readonly Point[][] Anchors =
        {
            Points(137,66,115,122,159,123), Points(137,66,116,112,158,113),
            Points(137,66,119,180,158,113), Points(137,66,115,113,159,112),
            Points(137,66,115,113,157,180), Points(137,66,116,113,159,113),
            Points(124,76,111,133,145,170), Points(101,80,74,145,134,170),
            Points(90,85,48,153,124,170), Points(77,90,26,170,109,170),
            Points(137,66,116,112,151,169), Points(137,66,119,180,151,169),
            Points(137,66,115,113,151,169),
            Points(137,72,122,169,151,169), Points(137,59,122,169,151,169),
            Points(137,73,125,101,151,169), Points(137,73,126,101,151,169),
            Points(137,65,122,169,151,169), Points(137,67,122,169,151,169),
            Points(137,75,121,116,151,169), Points(137,74,121,126,151,169),
            Points(137,74,121,169,151,169,198,142), Points(137,74,121,169,151,169,193,94),
            Points(137,74,121,169,151,169,210,154), Points(137,74,121,169,151,169,196,123),
            Points(137,62,121,169,151,169,199,142)
        };
        private int previousFrom = -2;
        private int previousTo = -2;
        private int previousMix = -1;
        private int previousExpression = -1;
        private double previousMouseX;
        private double previousMouseY;

        public SpriteSequence(BitmapSource atlas, BitmapSource restAtlas, BitmapSource idle)
        {
            if (atlas.PixelWidth != Columns * Width || atlas.PixelHeight != 2 * Height)
                throw new ArgumentException("The motion sheet has unexpected dimensions.");
            var source = new FormatConvertedBitmap(atlas, PixelFormats.Pbgra32, null, 0);
            for (int i = 0; i < AtlasFrameCount; i++)
            {
                frames[i] = new byte[output.Length];
                var tile = new Int32Rect(i % Columns * Width, i / Columns * Height, Width, Height);
                source.CopyPixels(tile, frames[i], Stride, 0);
            }
            if (restAtlas.PixelWidth != 4 * Width || restAtlas.PixelHeight != 3 * Height)
                throw new ArgumentException("The resting animation sheet has unexpected dimensions.");
            var restSource = new FormatConvertedBitmap(restAtlas, PixelFormats.Pbgra32, null, 0);
            for (int i = 0; i < RestFrameCount; i++)
            {
                frames[RestFrameStart + i] = new byte[output.Length];
                var tile = new Int32Rect(i % 4 * Width, i / 4 * Height, Width, Height);
                restSource.CopyPixels(tile, frames[RestFrameStart + i], Stride, 0);
            }
            LowerKeyPaw(frames[2], 117, new[] { 97, 101, 106, 110, 115 }, new[] { 134, 136, 135, 131, 124 });
            LowerKeyPaw(frames[4], 157, new[] { 146, 143, 142, 146, 150 }, new[] { 181, 179, 175, 170, 164 });
            frames[FrameCount] = new byte[output.Length];
            CaptureIdle(idle);
            for (int i = 0; i < 3; i++) frames[10 + i] = RestOtherPaw(frames[i + 1]);
            PrepareExpressions();
            Image = new WriteableBitmap(Width, Height, 96, 96, PixelFormats.Pbgra32, null);
        }

        public WriteableBitmap Image { get; private set; }

        public void CaptureIdle(BitmapSource idle)
        {
            BitmapSource scaled = idle.PixelWidth == Width
                ? idle
                : new TransformedBitmap(idle, new ScaleTransform(.5, .5));
            scaled.CopyPixels(frames[FrameCount], Stride, 0);
            previousMix = -1;
        }

        public void Show(int from, int to, double progress)
        {
            Show(from, to, progress, 0);
        }

        public void Show(int from, int to, double progress, double closure)
        {
            Show(from, to, progress, closure, 0, 0);
        }

        public void Show(int from, int to, double progress, double closure, double mouseX, double mouseY)
        {
            int first = from < 0 ? FrameCount : from;
            int second = to < 0 ? FrameCount : to;
            int mix = (int)Math.Round(256 * Math.Max(0, Math.Min(1, progress)));
            int expression = (int)Math.Round(6 * Math.Max(0, Math.Min(1, closure)));
            mouseX = Math.Round(mouseX * 4) / 4;
            mouseY = Math.Round(mouseY * 4) / 4;
            if (first == previousFrom && second == previousTo && mix == previousMix &&
                expression == previousExpression && mouseX == previousMouseX && mouseY == previousMouseY) return;
            previousFrom = first;
            previousTo = second;
            previousMix = mix;
            previousExpression = expression;
            previousMouseX = mouseX;
            previousMouseY = mouseY;
            byte[] a = SelectFrame(first, expression);
            byte[] b = SelectFrame(second, expression);
            if (first == second || mix == 0 || mix == 256)
            {
                WriteFrame(mix == 256 ? b : a, mouseX, mouseY, closure);
                return;
            }
            float[] flow = Motion(first, second);
            double t = mix / 256.0;
            for (int y = 0, i = 0, pixel = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++, pixel += 4, i += 2)
                {
                    int ax = (int)Math.Round(x - t * flow[i]);
                    int ay = (int)Math.Round(y - t * flow[i + 1]);
                    int bx = (int)Math.Round(x + (1 - t) * flow[i]);
                    int by = (int)Math.Round(y + (1 - t) * flow[i + 1]);
                    bool insideA = ax >= 0 && ax < Width && ay >= 0 && ay < Height;
                    bool insideB = bx >= 0 && bx < Width && by >= 0 && by < Height;
                    int left = ay * Stride + ax * 4;
                    int right = by * Stride + bx * 4;
                    for (int channel = 0; channel < 4; channel++)
                    {
                        int u = insideA ? a[left + channel] : 0;
                        int v = insideB ? b[right + channel] : 0;
                        output[pixel + channel] = (byte)((u * (256 - mix) + v * mix + 128) >> 8);
                    }
                }
            }
            WriteFrame(output, mouseX, mouseY, closure);
        }

        private void WriteFrame(byte[] source, double mouseX, double mouseY, double closure)
        {
            if (mouseX == 0 && mouseY == 0)
            {
                Image.WritePixels(Bounds, source, Stride, 0);
                return;
            }
            Buffer.BlockCopy(source, 0, contactOutput, 0, source.Length);
            // Pin the shoulder and supporting paw while the extended wrist follows the mouse.
            for (int y = 115; y < 201; y++)
            {
                double lowerArm = Ramp(116, 166, y);
                for (int x = 0; x < 76; x++)
                {
                    double weight = lowerArm * (1 - Ramp(38, 75, x));
                    Resample(source, x, y, x - mouseX * weight, y - mouseY * weight);
                }
            }

            if (closure < .6)
            {
                MoveContactEye(source, 46, 87, 11, 13, mouseX, mouseY);
                MoveContactEye(source, 81, 83, 13, 14, mouseX, mouseY);
            }
            Image.WritePixels(Bounds, contactOutput, Stride, 0);
        }

        private void MoveContactEye(byte[] source, int cx, int cy, int rx, int ry, double mouseX, double mouseY)
        {
            for (int y = cy - ry; y <= cy + ry; y++)
            {
                for (int x = cx - rx; x <= cx + rx; x++)
                {
                    double u = (x - cx) / (double)rx;
                    double v = (y - cy) / (double)ry;
                    double weight = 1 - Ramp(.48, 1, u * u + v * v);
                    if (weight == 0) continue;
                    Resample(source, x, y, x - mouseX * .46 * weight, y - mouseY * .49 * weight);
                }
            }
        }

        private void Resample(byte[] source, int x, int y, double sx, double sy)
        {
            int destination = (y * Width + x) * 4;
            if (sx < 0 || sx >= Width - 1 || sy < 0 || sy >= Height - 1)
            {
                Array.Clear(contactOutput, destination, 4);
                return;
            }
            int ix = (int)sx;
            int iy = (int)sy;
            double fx = sx - ix;
            double fy = sy - iy;
            int origin = (iy * Width + ix) * 4;
            for (int channel = 0; channel < 4; channel++)
            {
                int a = origin + channel;
                int b = a + Stride;
                double top = source[a] + fx * (source[a + 4] - source[a]);
                double bottom = source[b] + fx * (source[b + 4] - source[b]);
                contactOutput[destination + channel] = (byte)Math.Round(top + fy * (bottom - top));
            }
        }

        private byte[] RestOtherPaw(byte[] working)
        {
            byte[] rest = frames[FrameCount];
            byte[] result = (byte[])rest.Clone();
            for (int y = 0; y < 191; y++)
            {
                double face = 1 - Ramp(88, 105, y);
                double torso = Ramp(87, 103, y);
                for (int x = 0; x < Width; x++)
                {
                    int index = (y * Width + x) * 4;
                    double blend = Math.Max(face, torso * (1 - Ramp(130, 141, x)));
                    for (int c = 0; c < 4; c++)
                        result[index + c] = (byte)Math.Round(rest[index + c] + blend * (working[index + c] - rest[index + c]));
                }
            }
            return result;
        }

        private byte[] SelectFrame(int index, int expression)
        {
            return expression > 0 && index >= 6 && index <= 9 ? expressions[index - 6][expression - 1] : frames[index];
        }

        private void PrepareExpressions()
        {
            int[][] eyes =
            {
                new[] { 98,76,11,12, 131,68,12,13 },
                new[] { 71,83,10,12, 103,75,12,13 },
                new[] { 56,92,10,12, 86,83,12,14 },
                new[] { 46,87,11,13, 81,83,13,14 }
            };
            for (int i = 0; i < eyes.Length; i++)
            {
                byte[] open = frames[i + 6];
                expressions[i] = new byte[6][];
                for (int level = 1; level <= 6; level++)
                {
                    byte[] closed = (byte[])open.Clone();
                    for (int eye = 0; eye < 2; eye++)
                    {
                        int at = eye * 4;
                        DrawLid(open, closed, eyes[i][at], eyes[i][at + 1],
                            eyes[i][at + 2], eyes[i][at + 3], level / 6.0);
                    }
                    expressions[i][level - 1] = closed;
                }
            }
        }

        private static void DrawLid(byte[] open, byte[] result, int cx, int cy, int rx, int ry, double closed)
        {
            for (int y = cy - ry - 1; y <= cy + ry + 1; y++)
            {
                for (int x = cx - rx - 1; x <= cx + rx + 1; x++)
                {
                    double dx = (x - cx) / (double)rx;
                    double dy = (y - cy) / (double)ry;
                    double edge = dx * dx + dy * dy;
                    if (edge > 1.18) continue;
                    int dst = (y * Width + x) * 4;
                    if (open[dst + 3] < 235) continue;
                    int above = ((cy - ry - 4) * Width + x) * 4;
                    double lid = cy - ry + (ry * 2.25) * closed + 2.4 * dx * dx;
                    double cover = Ramp(-1, .75, lid - y) * (1 - Ramp(.98, 1.18, edge));
                    for (int c = 0; c < 3; c++)
                        result[dst + c] = (byte)Math.Round(open[dst + c] + cover * (open[above + c] - open[dst + c]));
                    double crease = closed >= .83 ? cy + 1 + 4 * dx * dx : lid;
                    double span = .46 + .42 * closed;
                    if (Math.Abs(dx) > span || closed < .3) continue;
                    double ink = (1 - Ramp(.35, 1.25, Math.Abs(y - crease))) * Ramp(.24, .65, closed);
                    result[dst] = (byte)Math.Round(result[dst] + ink * (44 - result[dst]));
                    result[dst + 1] = (byte)Math.Round(result[dst + 1] + ink * (69 - result[dst + 1]));
                    result[dst + 2] = (byte)Math.Round(result[dst + 2] + ink * (103 - result[dst + 2]));
                }
            }
        }

        private float[] Motion(int first, int second)
        {
            int key = first * (FrameCount + 1) + second;
            float[] field;
            if (motion.TryGetValue(key, out field)) return field;
            field = new float[Width * Height * 2];
            Point[] from = Anchors[first];
            Point[] to = Anchors[second];
            bool lockRestingPaw = IsOpeningPose(first) && IsOpeningPose(second);
            for (int y = 0, i = 0; y < Height; y++)
            {
                for (int x = 0; x < Width; x++)
                {
                    double dx = 0, dy = 0, total = .7;
                    for (int joint = 0; joint < Math.Min(from.Length, to.Length); joint++)
                    {
                        double ox = x - (from[joint].X + to[joint].X) * .5;
                        double oy = y - (from[joint].Y + to[joint].Y) * .5;
                        double spread = joint == 0 ? 950 : 450;
                        double falloff = 1 + (ox * ox + oy * oy) / spread;
                        double weight = 8 / (falloff * falloff * falloff);
                        if (joint == 3) weight *= Ramp(169, 194, x);
                        dx += (to[joint].X - from[joint].X) * weight;
                        dy += (to[joint].Y - from[joint].Y) * weight;
                        total += weight;
                    }
                    double mobility = lockRestingPaw ? 1 - Ramp(130, 141, x) * Ramp(88, 105, y) : 1;
                    field[i++] = (float)(dx * mobility / total);
                    field[i++] = (float)(dy * mobility / total);
                }
            }
            motion.Add(key, field);
            return field;
        }

        private static Point[] Points(int x, int y, int px, int py, int sx, int sy)
        {
            return new[] { new Point(x, y), new Point(px, py), new Point(sx, sy) };
        }

        private static Point[] Points(int x, int y, int px, int py, int sx, int sy, int tailX, int tailY)
        {
            return new[] { new Point(x, y), new Point(px, py), new Point(sx, sy), new Point(tailX, tailY) };
        }

        private static bool IsOpeningPose(int frame)
        {
            return frame == FrameCount || (frame >= AtlasFrameCount && frame < RestFrameStart);
        }

        private static void LowerKeyPaw(byte[] frame, int center, int[] leftEdge, int[] rightEdge)
        {
            // Project the illustrated wrist toward the near edge of the keyboard at contact.
            byte[] original = (byte[])frame.Clone();
            for (int y = 109; y < 174; y++)
            {
                for (int x = center - 27; x <= center + 27; x++)
                {
                    double side = 1 - Ramp(13, 27, Math.Abs(x - center));
                    double cover = 1 - Ramp(168, 174, y);
                    double sampleY = y - 36 * Ramp(109, 176, y) * side;
                    int row = (int)sampleY;
                    double fraction = sampleY - row;
                    int a = (y * Width + x) * 4;
                    int b = (row * Width + x) * 4;
                    for (int channel = 0; channel < 4; channel++)
                    {
                        double value = original[b + channel] + fraction * (original[b + Stride + channel] - original[b + channel]);
                        frame[a + channel] = (byte)Math.Round(original[a + channel] + cover * (value - original[a + channel]));
                    }
                }
            }
            // Carry the stamped paw pad to the keyboard, over the fixed seated silhouette.
            const int reach = 39;
            for (int sourceY = 125; sourceY <= 149; sourceY++)
            {
                double segment = (sourceY - 125) / 6.0;
                int left = (int)segment;
                int right = Math.Min(left + 1, leftEdge.Length - 1);
                double fraction = segment - left;
                double minX = leftEdge[left] + fraction * (leftEdge[right] - leftEdge[left]);
                double maxX = rightEdge[left] + fraction * (rightEdge[right] - rightEdge[left]);
                double join = Ramp(125, 133, sourceY) * (1 - Ramp(147.5, 149.5, sourceY));
                for (int x = (int)minX - 1; x <= maxX + 1; x++)
                {
                    double weight = join * Ramp(minX - 1, minX + 1, x) * (1 - Ramp(maxX - 1, maxX + 1, x));
                    int sample = (sourceY * Width + x) * 4;
                    int target = ((sourceY + reach) * Width + x) * 4;
                    for (int channel = 0; channel < 4; channel++)
                        frame[target + channel] = (byte)Math.Round(frame[target + channel] +
                            weight * (original[sample + channel] - frame[target + channel]));
                }
            }
        }

        private static double Ramp(double start, double end, double value)
        {
            double t = Math.Max(0, Math.Min(1, (value - start) / (end - start)));
            return t * t * (3 - 2 * t);
        }
    }
}
