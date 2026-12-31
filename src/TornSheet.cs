using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace QingXu
{
    // Only the moving sheet is rasterized. The page underneath is ready for input.
    internal sealed class TornSheet : FrameworkElement
    {
        internal static readonly DependencyProperty ProgressProperty =
            DependencyProperty.Register("Progress", typeof(double), typeof(TornSheet),
                new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsRender));

        readonly BitmapSource face;
        readonly bool completed, browsing;
        readonly Rect bounds;
        readonly Geometry outline;
        readonly double checkOffset;
        static readonly Geometry tick = Geometry.Parse("M22 185 Q25 189 28 191 Q34 179 43 174");
        static readonly Pen ink = new Pen(Board.Paint("#197060"), 2.9) {
            StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round
        };

        internal TornSheet(FrameworkElement page, bool completed, bool browsing = false)
        {
            this.completed = completed;
            this.browsing = browsing;
            IsHitTestVisible = false;
            Margin = page.Margin;
            checkOffset = Margin.Top == 52 ? -12 : 0;
            bounds = new Rect(0, 0, page.ActualWidth, page.ActualHeight);
            face = Snapshot(page);
            outline = browsing ? new RectangleGeometry(bounds) : MakeEdge();
        }

        internal static BitmapSource Snapshot(FrameworkElement page)
        {
            var rect = new Rect(0, 0, page.ActualWidth, page.ActualHeight);
            var image = new RenderTargetBitmap((int)Math.Ceiling(rect.Width * 2),
                (int)Math.Ceiling(rect.Height * 2), 192, 192, PixelFormats.Pbgra32);
            var snapshot = new DrawingVisual();
            using (var dc = snapshot.RenderOpen()) dc.DrawRectangle(new VisualBrush(page), null, rect);
            image.Render(snapshot);
            image.Freeze();
            return image;
        }

        Geometry MakeEdge()
        {
            var outline = new StreamGeometry();
            var rng = new Random(37);
            using (var path = outline.Open())
            {
                path.BeginFigure(bounds.BottomLeft, true, true);
                for (int x = 0; x < bounds.Width; x++)
                {
                    double fiber = x % 6 < 3 ? rng.NextDouble() * .7 : rng.NextDouble() * 3.2;
                    path.LineTo(new Point(x, fiber), true, false);
                }
                path.LineTo(bounds.TopRight, true, false);
                path.LineTo(bounds.BottomRight, true, false);
            }
            outline.Freeze();
            return outline;
        }

        void DrawFace(DrawingContext dc, double progress)
        {
            dc.DrawImage(face, bounds);
            if (!completed) return;
            dc.PushTransform(new TranslateTransform(0, checkOffset));
            dc.PushClip(new RectangleGeometry(new Rect(19, 170, 28 * progress, 30)));
            dc.DrawGeometry(null, ink, tick);
            dc.Pop();
            dc.Pop();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double progress = (double)GetValue(ProgressProperty);
            double checkedAt = completed ? .19 : 0;
            if (progress <= checkedAt)
            {
                DrawFace(dc, Math.Min(1, progress / .15));
                return;
            }
            if (progress >= 1) return;
            double t = (progress - checkedAt) / (1 - checkedAt);

            // The fold normal points towards the lifted corner. A turn rolls over
            // the binding, a check lifts the lower left, the dog-ear lifts the right.
            double angle = -90 + (browsing ? 5 : completed ? -39 : 39) * (1 - t * t);
            var rotate = new RotateTransform(angle);
            Rect projected = rotate.TransformBounds(bounds);
            double edge = projected.Right - projected.Width * t;
            double curl = browsing ? Math.Min(1, (1 - t) * 1.8) : Math.Exp(-4 * Math.Max(0, t - .30));
            var flip = new MatrixTransform(-curl, 0, 0, 1, edge * (1 + curl), 0);
            var reflected = rotate.Value;
            reflected.Append(flip.Matrix);
            double radius = 12 + 63 * Math.Sin(t * Math.PI);

            dc.PushClip(new RectangleGeometry(new Rect(-22, -2, bounds.Width + 44, bounds.Height + 18)));
            // Once the fold reaches the perforations, foreshorten the free
            // sheet as it swings away from the remaining point of contact.
            double lift = browsing ? 0 : Math.Max(0, (t - .42) / .58);
            double scale = 1 - lift * .53;
            dc.PushTransform(new ScaleTransform(scale, scale, completed ? 57 : bounds.Width - 57, 15));
            dc.PushTransform(new RotateTransform(-angle));
            var flat = new Rect(projected.Left, projected.Top, edge - projected.Left, projected.Height);
            dc.PushClip(new RectangleGeometry(flat));
            dc.PushTransform(rotate);
            DrawFace(dc, 1);
            dc.Pop();
            dc.Pop();

            // Shadow falls on the newly exposed page and follows the rolling edge.
            dc.PushClip(new GeometryGroup { Children = { new RectangleGeometry(bounds) }, Transform = rotate });
            var shadow = new LinearGradientBrush(Color.FromArgb(58,70,51,20), Colors.Transparent, 0);
            dc.DrawRectangle(shadow, null, new Rect(edge, projected.Top, 16, projected.Height));
            dc.Pop();

            dc.PushClip(new RectangleGeometry(new Rect(projected.Left - 4, projected.Top,
                flat.Width + 4, projected.Height)));
            dc.PushOpacity(Math.Min(1, (1 - t) * 7));
            var back = new GeometryGroup { Children = { outline }, Transform = new MatrixTransform(reflected) };
            for (int i = 4; i > 0; i--)
            {
                dc.PushTransform(new TranslateTransform(-i * 1.6, 0));
                dc.DrawGeometry(Board.Paint("#1358451D"), null, back);
                dc.Pop();
            }
            dc.PushClip(back);
            dc.PushTransform(back.Transform);
            dc.DrawRectangle(Board.Paint("#F7F0CC"), null, bounds);
            dc.PushOpacity(.115);
            DrawFace(dc, 1);
            dc.Pop();
            dc.Pop();

            var light = new LinearGradientBrush();
            light.StartPoint = new Point(0,0);
            light.EndPoint = new Point(1,0);
            light.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
            light.GradientStops.Add(new GradientStop(Color.FromArgb(61,101,77,34), .42));
            light.GradientStops.Add(new GradientStop(Color.FromArgb(165,255,255,245), .91));
            light.GradientStops.Add(new GradientStop(Color.FromArgb(110,152,132,89), 1));
            dc.DrawRectangle(light, null, new Rect(edge - radius, projected.Top, radius, projected.Height));
            dc.Pop();
            dc.Pop();
            dc.Pop();
            dc.Pop();
            dc.Pop();
            dc.Pop();
        }
    }
}
