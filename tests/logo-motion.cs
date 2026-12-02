// Verify the actual Windows raster animator with the shipped artwork.
using System;
using System.Drawing;

namespace NightFox
{
    static class LogoMotionTests
    {
        static void Assert(bool condition, string message) { if (!condition) throw new Exception(message); }
        static int[] Snapshot(Bitmap image)
        {
            int[] values = new int[image.Width * image.Height];
            for (int y = 0; y < image.Height; y++)
                for (int x = 0; x < image.Width; x++)
                    values[y * image.Width + x] = image.GetPixel(x, y).ToArgb();
            return values;
        }
        static int Differences(int[] a, int[] b, float left, float top, float right, float bottom)
        {
            int n = 0, s = LogoMotion.Size;
            for (int y = 0; y < s; y++)
                for (int x = 0; x < s; x++)
                {
                    float u = (float)x / (s - 1), v = (float)y / (s - 1);
                    if (u >= left && u <= right && v >= top && v <= bottom && a[y*s+x] != b[y*s+x]) n++;
                }
            return n;
        }
        static int Main(string[] args)
        {
            using (Image original = Image.FromFile(args[0]))
            using (var logo = new LogoMotion(original))
            {
                int[] still = Snapshot(logo.Frame(0, false));
                int[] a = Snapshot(logo.Frame(1.4, true)), b = Snapshot(logo.Frame(4.2, true));
                Assert(Differences(a,b,.72f,.41f,.91f,.69f)>20, "Tail does not move");
                Assert(Differences(a,b,.08f,.08f,.92f,.92f)>100, "Artwork does not animate");
                Assert(Differences(a,b,0,0,.079f,1)==0 && Differences(a,b,.921f,0,1,1)==0 &&
                    Differences(a,b,0,0,1,.079f)==0 && Differences(a,b,0,.921f,1,1)==0, "Frame moved");
                Assert(Differences(a,b,.23f,.25f,.40f,.35f)==0, "Fox ears moved");
                int[] closed = Snapshot(logo.Frame(3.65,true)), open = Snapshot(logo.Frame(3.95,true));
                Assert(Differences(closed,open,.38f,.363f,.53f,.429f)>10, "Eye does not blink");
                int[] starEarly = Snapshot(logo.Frame(.25,true)), starLate = Snapshot(logo.Frame(1.65,true));
                Assert(Differences(starEarly,starLate,.538f,.222f,.642f,.33f)>10, "Stars do not shimmer");
                int[] first = Snapshot(logo.Frame(.75,true)), loop = Snapshot(logo.Frame(.75+LogoMotion.Period,true));
                Assert(Differences(first,loop,0,0,1,1)==0, "Loop is discontinuous");
                int[] reduced = Snapshot(logo.Frame(3.65,false));
                Assert(Differences(still,reduced,0,0,1,1)==0, "Reduced motion is not static");
                Console.WriteLine("NightFox logo motion pixel tests passed.");
            }
            return 0;
        }
    }
}
