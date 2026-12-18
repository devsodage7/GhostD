using System;
using System.Windows;
using System.Windows.Media;

namespace GhostD
{
    internal static class Ridgeline
    {
        private static SolidColorBrush Ink(string hex)
        {
            return new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        }

        // A single folding ridge, a reservoir and the flat tops of the Western Ghats.
        // Draw once at studio startup. The preview never reads the user's wallpaper.
        internal static Brush Draw()
        {
            var picture = new DrawingGroup();
            var random = new Random(73);
            using (var g = picture.Open())
            {
                var sky = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(.12, .75) };
                sky.GradientStops.Add(new GradientStop(Ink("#182338").Color, 0));
                sky.GradientStops.Add(new GradientStop(Ink("#59465A").Color, .37));
                sky.GradientStops.Add(new GradientStop(Ink("#C3735E").Color, .68));
                sky.GradientStops.Add(new GradientStop(Ink("#F5A96F").Color, .88));
                sky.GradientStops.Add(new GradientStop(Ink("#F6C28A").Color, 1));
                g.DrawRectangle(sky, null, new Rect(0, 0, 1600, 860));
                var sun = new Point(1080, 354);
                var glow = new RadialGradientBrush(Ink("#CBFFB669").Color, Ink("#00FF9D63").Color);
                g.PushClip(new RectangleGeometry(new Rect(0, 0, 1600, 860)));
                g.DrawEllipse(glow, null, sun, 560, 400);
                var star = Ink("#8AFFF1DE");
                for (int i = 0; i < 78; i++)
                {
                    double r = .45 + random.NextDouble() * 1.2;
                    g.DrawEllipse(star, null, new Point(random.Next(1600), random.Next(250)), r, r);
                }
                g.DrawEllipse(Ink("#FFE1AA"), null, sun, 93, 93);
                g.DrawEllipse(null, new Pen(Ink("#48FFDEAB"), 2), sun, 107, 107);
                g.DrawGeometry(Ink("#45FFD5AA"), null, Geometry.Parse(
                    "M522,307 Q690,292 730,301 L830,301 780,306 Z M1148,328 Q1270,310 1386,322 L1480,327 Z M891,375 L1017,368 1067,374 Z"));
                var birds = new Pen(Ink("#B6403743"), 3);
                g.DrawGeometry(null, birds, Geometry.Parse("M812,301 Q823,296 830,306 Q837,295 850,296 M874,274 Q881,269 888,277 Q895,268 902,269 M777,267 Q784,265 789,271 Q794,265 802,264"));

                Ridge(g, random, "#A96256", 3, 0,340, 225,320, 445,417, 540,403, 710,466, 855,412, 942,398, 1050,436, 1160,411, 1280,355, 1430,415, 1600,330);
                Ridge(g, random, "#814F50", 4, 0,280, 255,402, 410,429, 589,494, 738,475, 865,500, 1098,464, 1288,406, 1319,367, 1434,366, 1481,319, 1550,315, 1600,294);
                Ridge(g, random, "#573F4A", 5, 0,217, 141,260, 189,248, 280,315, 340,324, 434,411, 515,414, 642,486, 737,486, 878,545, 983,558, 1074,621, 1600,658);
                Ridge(g, random, "#413746", 4, 0,654, 691,629, 838,545, 978,518, 1119,510, 1193,460, 1262,435, 1280,411, 1359,392, 1456,401, 1600,366);

                var water = new LinearGradientBrush(Ink("#EB956B").Color, Ink("#675367").Color, 90);
                g.DrawGeometry(water, null, Geometry.Parse("M630,548 H1290 V688 L999,808 100,836 Z"));
                var reflection = new Pen(Ink("#85FFD094"), 2);
                for (int i = 0; i < 72; i++)
                {
                    int y = random.Next(549, 690);
                    double x = 1078 + (random.NextDouble() - .5) * (y - 440);
                    g.DrawLine(reflection, new Point(x, y), new Point(x + random.Next(5, 54), y));
                }
                Ridge(g, random, "#322F40", 4, 0,315, 150,333, 279,431, 408,461, 549,524, 633,532, 772,605, 919,628, 707,662, 0,750);
                Ridge(g, random, "#272937", 4, 0,820, 830,775, 1144,652, 1281,619, 1228,593, 1170,581, 1245,555, 1360,528, 1442,477, 1512,466, 1600,411);
                Ridge(g, random, "#191E2A", 7, 0,524, 176,509, 300,545, 442,630, 542,645, 718,745, 880,779, 1056,723, 1190,703, 1440,618, 1600,589);
                g.Pop();
            }
            var brush = new DrawingBrush(picture) { Stretch = Stretch.Fill };
            brush.Freeze();
            return brush;
        }

        private static void Ridge(DrawingContext g, Random random, string color, int roughness, params int[] points)
        {
            var shape = new StreamGeometry();
            using (var path = shape.Open())
            {
                path.BeginFigure(new Point(0, 860), true, true);
                for (int i = 0; i < points.Length; i += 2)
                {
                    if (i > 0)
                    {
                        double x = points[i - 2], y = points[i - 1];
                        int count = Math.Abs(points[i] - points[i - 2]) / 4;
                        for (int j = 1; j < count; j++)
                        {
                            double t = j / (double)count;
                            path.LineTo(new Point(x + t * (points[i] - x),
                                y + t * (points[i + 1] - y) + random.Next(-roughness, roughness)), true, false);
                        }
                    }
                    path.LineTo(new Point(points[i], points[i + 1]), true, false);
                }
                path.LineTo(new Point(points[points.Length - 2], 860), true, false);
            }
            g.DrawGeometry(Ink(color), null, shape);
        }
    }
}
