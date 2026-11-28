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
        private readonly Int32Rect pawPatch;
        private readonly Pupil[] pupils;
        private readonly byte[] original = new byte[Stride * Height];
        private readonly byte[] pose;
        private double lastX = double.NaN;
        private double lastY = double.NaN;
        private double lastLookX = double.NaN;
        private double lastLookY = double.NaN;

        public WriteableBitmap Image { get; private set; }
        public Point EyeCenter { get; private set; }

        public PetPose(BitmapSource texture, bool seated)
        {
            Rect placement;
            if (seated)
            {
                placement = new Rect(87, 5, 129, 171);
                pupils = new[]
                {
                    new Pupil(121.6, 60.7, 119.5, 60.3, 5.5, 8.8, 131, 210, 252),
                    new Pupil(154.2, 60.7, 156.7, 60.3, 5.4, 8.8, 131, 210, 252)
                };
                EyeCenter = new Point(138, 60);
            }
            else
            {
                placement = new Rect(35, 21, 238, 157);
                pawPatch = new Int32Rect(0, 105 * Quality, 120 * Quality, 106 * Quality);
                pupils = new[]
                {
                    new Pupil(72.7, 79.4, 73.0, 79.3, 6.6, 8.9, 127, 213, 254),
                    new Pupil(105.0, 79.3, 108.4, 79.0, 7.1, 8.9, 127, 213, 254)
                };
                EyeCenter = new Point(91, 79);
            }
            pose = new byte[pawPatch.Width * pawPatch.Height * 4];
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

        public void Reach(double x, double y)
        {
            if (Math.Abs(lastX - x) < 0.15 && Math.Abs(lastY - y) < 0.15) return;
            lastX = x;
            lastY = y;
            double dx = x * Quality;
            double dy = y * Quality;
            int output = 0;
            for (int row = pawPatch.Y; row < pawPatch.Y + pawPatch.Height; row++)
            {
                for (int column = pawPatch.X; column < pawPatch.X + pawPatch.Width; column++)
                {
                    double sx = column;
                    double sy = row;
                    // Work backwards from the destination pixel to preserve the original paw outline.
                    for (int iteration = 0; iteration < 7; iteration++)
                    {
                        double blend = (1 - Smooth(57 * Quality, 108 * Quality, sx))
                            * Smooth(105 * Quality, 163 * Quality, sy);
                        double nextX = column - dx * blend;
                        double nextY = row - dy * blend;
                        if (Math.Abs(nextX - sx) + Math.Abs(nextY - sy) < 0.06) break;
                        sx = nextX;
                        sy = nextY;
                    }
                    Sample(sx, sy, output);
                    output += 4;
                }
            }
            Image.WritePixels(pawPatch, pose, pawPatch.Width * 4, 0);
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

    public sealed class TypingArms
    {
        private static readonly Geometry Belly = Geometry.Parse(
            "M 106,141 L 171,141 L 171,171 Q 164,174 155,174.2 L 121,174.2 Q 112,174 106,171 Z");
        private static readonly Brush Chest = Gradient("#F8EEE3", "#F4E4D3");
        private static readonly Brush Foreleg = Gradient("#F9EADC", "#FFF2E1");
        private static readonly Brush ChestSides = Feather(new Point(106, 0), new Point(171, 0), .13, .88);
        private static readonly Brush ChestTop = Feather(new Point(0, 141), new Point(0, 155), 1, 1);
        private static readonly Pen Outline = Stroke("#A06B49", 1.35);
        private static readonly Pen Toes = Stroke("#D59B70", 1.2);
        private readonly DrawingGroup drawing = new DrawingGroup();
        private double previousLeft = double.NaN;
        private double previousRight = double.NaN;
        private double previousReady = double.NaN;

        public TypingArms()
        {
            Image = new DrawingImage(drawing);
            Draw(0, 0, 0);
        }

        public DrawingImage Image { get; private set; }

        public void Draw(double ready, double leftStroke, double rightStroke)
        {
            if (Math.Abs(previousReady - ready) < .01 &&
                Math.Abs(previousLeft - leftStroke) < .01 && Math.Abs(previousRight - rightStroke) < .01) return;
            previousReady = ready;
            previousLeft = leftStroke;
            previousRight = rightStroke;
            using (DrawingContext context = drawing.Open())
            {
                context.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 290, 217));
                context.PushOpacityMask(ChestSides);
                context.PushOpacityMask(ChestTop);
                context.DrawGeometry(Chest, null, Belly);
                context.Pop();
                context.Pop();
                double hover = 166 - 12 * ready;
                DrawArm(context, 123, -1, hover, leftStroke);
                DrawArm(context, 152, 1, hover, rightStroke);
            }
        }

        private static void DrawArm(DrawingContext context, double shoulder, int direction, double hover, double stroke)
        {
            double wrist = shoulder + direction * (-1.5 + 5.5 * stroke);
            double palm = hover + (179 - hover) * stroke;
            const double top = 144;
            double leftSide = palm - 5 - top;
            double rightSide = palm - 8 - top;
            var shape = new StreamGeometry();
            using (StreamGeometryContext p = shape.Open())
            {
                p.BeginFigure(new Point(shoulder - 8, top), true, true);
                p.BezierTo(new Point(shoulder - 10 + 3 * stroke, top + .4 * leftSide),
                    new Point(wrist - 7, top + .75 * leftSide), new Point(wrist - 8, palm - 5), true, false);
                p.BezierTo(new Point(wrist - 15, palm + 1), new Point(wrist - 12, palm + 9), new Point(wrist - 5, palm + 9), true, false);
                p.BezierTo(new Point(wrist + 2, palm + 10), new Point(wrist + 11, palm + 9), new Point(wrist + 11, palm + 2), true, false);
                p.BezierTo(new Point(wrist + 11, palm - 4), new Point(wrist + 6, palm - 2), new Point(wrist + 7, palm - 8), true, false);
                p.BezierTo(new Point(wrist + 7, top + .65 * rightSide),
                    new Point(shoulder + 9 - 3 * stroke, top + .25 * rightSide), new Point(shoulder + 8, top), true, false);
                p.LineTo(new Point(shoulder - 8, top), false, false);
            }
            context.DrawGeometry(Foreleg, Outline, shape);
            var toes = new StreamGeometry();
            using (StreamGeometryContext p = toes.Open())
            {
                foreach (int at in new[] { -5, 0, 5 })
                {
                    p.BeginFigure(new Point(wrist + at, palm + 2), false, false);
                    p.QuadraticBezierTo(new Point(wrist + at - .7, palm + 5), new Point(wrist + at, palm + 7.4), true, false);
                }
            }
            context.DrawGeometry(null, Toes, toes);
        }

        private static Brush Gradient(string light, string shade)
        {
            var converter = new BrushConverter();
            var brush = new LinearGradientBrush(((SolidColorBrush)converter.ConvertFromString(light)).Color,
                ((SolidColorBrush)converter.ConvertFromString(shade)).Color, 90);
            brush.Freeze();
            return brush;
        }

        private static Brush Feather(Point start, Point end, double fadeIn, double fadeOut)
        {
            var brush = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = start,
                EndPoint = end
            };
            brush.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
            brush.GradientStops.Add(new GradientStop(Colors.White, fadeIn));
            if (fadeOut < 1)
            {
                brush.GradientStops.Add(new GradientStop(Colors.White, fadeOut));
                brush.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
            }
            brush.Freeze();
            return brush;
        }

        private static Pen Stroke(string color, double width)
        {
            var pen = new Pen((Brush)new BrushConverter().ConvertFromString(color), width)
            {
                StartLineCap = PenLineCap.Round,
                EndLineCap = PenLineCap.Round
            };
            pen.Freeze();
            return pen;
        }
    }
}
