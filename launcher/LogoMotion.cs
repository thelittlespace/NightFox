// Animate the existing NightFox artwork, not its containing rectangle.
// Small, localized inverse warps of the original raster give the tail and eye
// motion without moving the moon's top arc, the icon frame or the fox's head.
// All frames are computed from the same source; no accumulated resampling.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace NightFox
{
    internal sealed class LogoMotion : IDisposable
    {
        internal const int Size = 192;
        internal const double Period = 5.6;
        readonly Bitmap frame;
        readonly int[] source, pixels;
        readonly MotionPixel[] active;
        bool still = true;

        struct MotionPixel
        {
            public int index;
            public float x, y, tip, tail, chest, eye, starA, starB, starC;
        }

        static float Mask(float x, float y, float cx, float cy, float rx, float ry)
        {
            float dx = (x - cx) / rx, dy = (y - cy) / ry;
            float w = Math.Max(0f, 1f - dx * dx - dy * dy);
            return w * w;
        }

        internal LogoMotion(Image logo)
        {
            if (logo == null) throw new ArgumentNullException("logo");
            source = new int[Size * Size];
            pixels = new int[source.Length];
            frame = new Bitmap(Size, Size, PixelFormat.Format32bppArgb);
            try
            {
                using (Graphics g = Graphics.FromImage(frame))
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    float scale = Math.Min((float)Size / logo.Width, (float)Size / logo.Height);
                    float w = logo.Width * scale, h = logo.Height * scale;
                    g.DrawImage(logo, new RectangleF((Size - w) / 2, (Size - h) / 2, w, h));
                }
                BitmapData data = frame.LockBits(new Rectangle(0, 0, Size, Size), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    for (int y = 0; y < Size; y++)
                        Marshal.Copy(IntPtr.Add(data.Scan0, y * data.Stride), source, y * Size, Size);
                }
                finally { frame.UnlockBits(data); }
                var regions = new List<MotionPixel>();
                for (int y = 0; y < Size; y++)
                    for (int x = 0; x < Size; x++)
                    {
                        float u = (float)x / (Size - 1), v = (float)y / (Size - 1);
                        // The fixed outer eight percent is never modified.
                        if (u < .08f || u > .92f || v < .08f || v > .92f) continue;
                        var p = new MotionPixel {
                            index = y * Size + x, x = u, y = v,
                            tip = Mask(u, v, .815f, .55f, .105f, .145f),
                            tail = Mask(u, v, .66f, .755f, .24f, .14f),
                            chest = Mask(u, v, .435f, .60f, .115f, .15f),
                            eye = Mask(u, v, .455f, .396f, .075f, .033f),
                            starA = Mask(u, v, .490f, .230f, .034f, .036f),
                            starB = Mask(u, v, .590f, .276f, .052f, .054f),
                            starC = Mask(u, v, .687f, .357f, .035f, .039f)
                        };
                        if (p.tip + p.tail + p.chest + p.eye + p.starA + p.starB + p.starC > 0) regions.Add(p);
                    }
                active = regions.ToArray();
            }
            catch { frame.Dispose(); throw; }
        }

        static int Channel(int a, int b, int weight)
        {
            return (a * (256 - weight) + b * weight + 128) >> 8;
        }

        static int Blend(int a, int b, int weight)
        {
            int alpha = Channel((a >> 24) & 255, (b >> 24) & 255, weight);
            int red = Channel((a >> 16) & 255, (b >> 16) & 255, weight);
            int green = Channel((a >> 8) & 255, (b >> 8) & 255, weight);
            int blue = Channel(a & 255, b & 255, weight);
            return (alpha << 24) | (red << 16) | (green << 8) | blue;
        }

        int Sample(float x, float y)
        {
            float sx = Math.Max(0, Math.Min(Size - 1, x * (Size - 1)));
            float sy = Math.Max(0, Math.Min(Size - 1, y * (Size - 1)));
            int ix = (int)sx, iy = (int)sy, nx = Math.Min(ix + 1, Size - 1), ny = Math.Min(iy + 1, Size - 1);
            int fx = (int)((sx - ix) * 256), fy = (int)((sy - iy) * 256);
            return Blend(Blend(source[iy * Size + ix], source[iy * Size + nx], fx),
                Blend(source[ny * Size + ix], source[ny * Size + nx], fx), fy);
        }

        static int Gain(int value, float amount)
        {
            int a = (value >> 24) & 255;
            int r = Math.Min(255, Math.Max(0, (int)(((value >> 16) & 255) * amount + .5f)));
            int g = Math.Min(255, Math.Max(0, (int)(((value >> 8) & 255) * amount + .5f)));
            int b = Math.Min(255, Math.Max(0, (int)((value & 255) * amount + .5f)));
            return (a << 24) | (r << 16) | (g << 8) | b;
        }

        void WriteFrame(int[] values)
        {
            BitmapData data = frame.LockBits(new Rectangle(0, 0, Size, Size), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                for (int y = 0; y < Size; y++)
                    Marshal.Copy(values, y * Size, IntPtr.Add(data.Scan0, y * data.Stride), Size);
            }
            finally { frame.UnlockBits(data); }
        }

        // Returned bitmap is owned by LogoMotion. Render only on the UI thread.
        internal Bitmap Frame(double seconds, bool animate)
        {
            if (!animate)
            {
                if (!still) WriteFrame(source);
                still = true;
                return frame;
            }
            double t = (seconds % Period + Period) % Period;
            double phase = t / Period * Math.PI * 2;
            float sway = (float)Math.Sin(phase), roll = (float)Math.Sin(phase - .62);
            float breath = (float)Math.Sin(phase * 2);
            float blink = Math.Max(0f, 1f - (float)Math.Abs(t - 3.65) / .20f);
            blink = blink * blink * (3 - 2 * blink);
            float starA = (float)Math.Sin(phase * 2 + .35);
            float starB = (float)Math.Sin(phase * 2 + 2.45);
            float starC = (float)Math.Sin(phase * 3 + 1.15);
            Array.Copy(source, pixels, source.Length);
            foreach (MotionPixel p in active)
            {
                // Inverse local motion: tail tip swings, the lower sweep
                // follows with a slight delay, and the chest gently breathes.
                float x = p.x - .028f * sway * p.tip - .009f * roll * p.tail;
                float y = p.y + .018f * sway * p.tip - .013f * roll * p.tail - .004f * breath * p.chest;
                // Compress the eye vertically at the blink and blend the
                // nearby eyelid into the luminous eye, never redraw the fox.
                y += (p.y - .396f) * 2.4f * blink * p.eye;
                int color = Sample(x, y);
                if (blink > 0 && p.eye > 0)
                    color = Blend(color, Sample(p.x, p.y - .022f * p.eye), (int)(210 * blink * p.eye));
                float glow = 1f + .18f * p.starA * starA + .19f * p.starB * starB + .12f * p.starC * starC
                    + .08f * p.eye * breath * (1 - blink) - .30f * p.eye * blink;
                pixels[p.index] = Gain(color, glow);
            }
            WriteFrame(pixels);
            still = false;
            return frame;
        }

        public void Dispose() { frame.Dispose(); }
    }
}
