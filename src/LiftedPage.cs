using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Media.Media3D;

namespace QingXu
{
    // A mesh lets the last few perforations stay fixed while the loose end
    // follows the pointer outside the small notebook window.
    internal sealed class LiftedPage : Viewport3D
    {
        double PullDistance { get { return width * .75; } }
        internal double Border { get { return PullDistance + 16; } }
        const int Columns = 96, Rows = 64;
        readonly MeshGeometry3D mesh = new MeshGeometry3D();
        readonly DirectionalLight sunlight;
        readonly DrawingGroup shadow = new DrawingGroup();
        readonly LinearGradientBrush backShade = new LinearGradientBrush();
        readonly DropShadowEffect castShadow = new DropShadowEffect {
            Color = Color.FromRgb(65,44,18), Opacity = .36
        };
        readonly double width, height;
        readonly bool fromRight;
        readonly Vector gripInset;
        readonly double cornerWeight;
        Vector settleOffset;
        internal bool Detached { get; private set; }
        internal Vector Offset { get; private set; }
        static readonly DependencyProperty ReturnProperty =
            DependencyProperty.Register("Return", typeof(double), typeof(LiftedPage),
                new PropertyMetadata(1.0, (s,e) => {
                    var leaf = (LiftedPage)s;
                    leaf.Bend(leaf.settleOffset * (double)e.NewValue);
                }));

        internal LiftedPage(Canvas leaf, Point grip)
        {
            width = leaf.ActualWidth;
            height = leaf.ActualHeight;
            fromRight = grip.X >= width / 2;
            gripInset = new Vector(fromRight ? width - grip.X : grip.X, height - grip.Y);
            cornerWeight = 1 - Smooth(((gripInset.X + gripInset.Y) / Math.Sqrt(2) - 45) / 65);
            Width = width + 2 * Border;
            Height = height + 2 * Border;
            Camera = new OrthographicCamera(new Point3D(width / 2, -height / 2, 450),
                new Vector3D(0,0,-1), new Vector3D(0,1,0), Width);
            IsHitTestVisible = false;
            Effect = castShadow;

            var texture = new PointCollection();
            var triangles = new Int32Collection();
            for (int row = 0; row <= Rows; row++)
            {
                for (int col = 0; col <= Columns; col++)
                {
                    int i = texture.Count;
                    texture.Add(new Point((double)col / Columns, (double)row / Rows));
                    if (col == Columns || row == Rows) continue;
                    int below = i + Columns + 1;
                    triangles.Add(i);
                    triangles.Add(below);
                    triangles.Add(i + 1);
                    triangles.Add(i + 1);
                    triangles.Add(below);
                    triangles.Add(below + 1);
                }
            }
            texture.Freeze();
            triangles.Freeze();
            mesh.TextureCoordinates = texture;
            mesh.TriangleIndices = triangles;
            var bounds = new Rect(0, 0, width, height);
            var face = new DrawingGroup { ClipGeometry = new RectangleGeometry(bounds) };
            face.Children.Add(new ImageDrawing(TornSheet.Snapshot(leaf), bounds));
            face.Children.Add(shadow);
            var paper = new DiffuseMaterial(new DrawingBrush(face));
            var scene = new Model3DGroup();
            scene.Children.Add(new AmbientLight(Color.FromRgb(172,172,172)));
            sunlight = new DirectionalLight(Color.FromRgb(142,142,142), new Vector3D(.55,-.65,-.72));
            scene.Children.Add(sunlight);
            var underside = new DrawingGroup();
            using (var dc = underside.Open())
            {
                // Tile the unruled top strip for the same paper grain on the back.
                dc.DrawRectangle(new ImageBrush(((ImageBrush)leaf.Background).ImageSource) {
                    Viewbox = new Rect(0, 0, 1, .34), TileMode = TileMode.FlipY,
                    Viewport = new Rect(0, 0, 1, .34)
                }, null, bounds);
                backShade.MappingMode = BrushMappingMode.Absolute;
                backShade.StartPoint = new Point(fromRight ? width : 0, height);
                backShade.GradientStops.Add(new GradientStop(Color.FromArgb(42,154,129,110), 0));
                backShade.GradientStops.Add(new GradientStop(Color.FromArgb(87,124,96,78), .38));
                backShade.GradientStops.Add(new GradientStop(Color.FromArgb(31,166,140,110), .65));
                dc.DrawRectangle(backShade, null, bounds);
            }
            var back = new DiffuseMaterial(new DrawingBrush(underside));
            scene.Children.Add(new GeometryModel3D(mesh, paper) { BackMaterial = back });
            Children.Add(new ModelVisual3D { Content = scene });
        }

        // Trace the two lifted edges in page coordinates. The shadow on the
        // printed side follows their curvature, even for a full-width roll.
        void ShadeFace(PointCollection outline, double rise)
        {
            using (var dc = shadow.Open())
            {
                if (outline.Count < 3) return;
                var flap = new StreamGeometry();
                using (var path = flap.Open())
                {
                    path.BeginFigure(outline[0], false, false);
                    path.PolyLineTo(outline, true, false);
                }
                flap.Freeze();
                var ink = new SolidColorBrush(Color.FromArgb(7, 81, 51, 20));
                for (int i = 1; i <= 10; i++)
                {
                    var pen = new Pen(ink, rise * .072 * i) {
                        LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round
                    };
                    dc.DrawGeometry(null, pen, flap);
                }
            }
        }

        // Measure from the press point. Diagonal travel must clear the same
        // threshold on at least one axis as a straight pull.
        static double Reach(Vector offset)
        {
            return Math.Max(Math.Abs(offset.X), Math.Abs(offset.Y));
        }

        internal void Pull(Vector offset)
        {
            Offset = offset;
            if (Detached) return;
            double reach = Reach(offset);
            if (reach <= PullDistance) { Bend(offset); return; }

            // Keep the full curl through the last tooth. Only the free sheet
            // unfolds, independently of further movement of the drag window.
            Detached = true;
            if (SystemParameters.ClientAreaAnimation)
            {
                settleOffset = offset * (PullDistance / reach);
                Bend(settleOffset);
                BeginAnimation(ReturnProperty, new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(230)) {
                    EasingFunction = new SineEase { EasingMode = EasingMode.EaseInOut }
                });
            }
            else Bend(new Vector());
        }

        internal void SpringBack(Window overlay)
        {
            settleOffset = Offset;
            var settle = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(155)) {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            settle.Completed += delegate { if (overlay.IsVisible) overlay.Close(); };
            BeginAnimation(ReturnProperty, settle);
        }

        static double Smooth(double value)
        {
            double t = Math.Max(0, Math.Min(1, value));
            return t * t * (3 - 2 * t);
        }

        // Local coordinates point into the paper from the held corner.
        Vector Peel(Vector offset)
        {
            return new Vector(Math.Max(0, fromRight ? -offset.X : offset.X),
                Math.Max(0, -offset.Y)) * cornerWeight;
        }

        // The free flap leaves the rounded bend along its tangent. Stopping
        // short of a half turn keeps the tip higher than the rest of the flap.
        static double Roll(double arc, double radius, double turn, out double height)
        {
            if (arc <= 0) { height = 0; return 0; }
            double angle = Math.Min(turn, arc / radius);
            double flap = Math.Max(0, arc - radius * turn);
            height = radius * (1 - Math.Cos(angle)) + flap * Math.Sin(angle);
            return arc - radius * Math.Sin(angle) - flap * Math.Cos(angle);
        }

        // A sideways pull makes a narrow curl at the binding. The outer
        // edge bows out in the middle, then turns back at the held corner.
        static double Taper(double v, double sideways)
        {
            return 1 + sideways * (.22 * Math.Sin(2 * Math.PI * v) - .72 * (1 - v));
        }

        static double EdgeScale(double side, double across, double upward)
        {
            double square = across * across;
            return 1 + 1.15 * side * side + .32 * upward * square * square * across;
        }

        void Bend(Vector offset)
        {
            double fraction = Reach(offset) / PullDistance;
            double progress = Detached ? 1 : fraction;
            double release = Detached ? 1 - fraction : 0;
            Vector pull = Peel(offset);
            double distance = pull.Length;
            double curling = Smooth(distance / 14);
            double lift = (1 - release) * Math.Min(1, progress * 4) * (1 - .9 * curling);
            sunlight.Direction = new Vector3D(.55 * (1 - curling), -.65 * (1 - curling), -.72);

            // The adhesive resists a sideways pull near the top. Pulling up
            // instead rolls the full bottom edge around a nearly level axis.
            double bias = (pull.X - pull.Y) / Math.Max(1, distance);
            double sideways = Smooth(bias);
            double upward = Smooth(-bias);
            // A mirrored zero offset can contain negative zero on both axes.
            double angle = distance > 0 ? Math.Atan2(pull.Y, pull.X) : 0;
            angle += .45 * sideways - (.016 + .30 * (1 - Smooth(distance / 84))) * upward;
            var normal = new Vector(Math.Cos(angle), Math.Sin(angle));
            double gripDepth = Math.Max(0, gripInset * normal);
            double sign = fromRight ? -1 : 1;
            double travel = distance * (1 + sideways * (1 / normal.X - 1));
            double amount = Math.Min(1, distance / PullDistance);
            castShadow.BlurRadius = 13 + 24 * amount;
            castShadow.Direction = 270 - sign * (90 - angle * 180 / Math.PI) * curling;
            castShadow.ShadowDepth = 6 + 10 * amount;
            double turn = 2.50 + .36 * amount;
            double radius = travel * .18;
            // Invert the tangent part of Roll at the actual grip so that the
            // taper changes the curl without sliding the entire sheet.
            double gripRadius = radius * Taper(1 - gripInset.Y / height, sideways);
            double arcAtGrip = (travel + gripRadius * (Math.Sin(turn) - turn * Math.Cos(turn)))
                / (1 - Math.Cos(turn));
            // Pick up the existing hover curl before drawing more paper in.
            double inset = Math.Min(gripDepth, 18 * Smooth(distance / 7) + travel * .6);
            double start = arcAtGrip + inset;
            double rise;
            double dx = sign * normal.X;
            backShade.EndPoint = backShade.StartPoint + new Vector(dx, -normal.Y) * start;
            double dy = normal.Y * (1 - .45 * sideways);
            double perspective = .32 * (1 - sideways);
            Vector slide = offset;
            double gripSide = start > 0 ? (gripInset.X * normal.X - gripInset.Y * normal.Y) / start : 0;
            double gripAcross = gripInset.X / width;
            gripRadius *= EdgeScale(gripSide, gripAcross, upward);
            double atGrip = Roll(start - gripDepth, gripRadius, turn, out rise);
            slide.X -= dx * atGrip + sign * upward * rise * gripAcross * .48;
            slide.Y += Math.Min(pull.Y, dy * atGrip);
            // Once the window follows the pointer, keep the last perforation
            // in place at the start of the unfolding animation.
            Vector translated = Detached ? offset : new Vector();
            var points = new Point3DCollection((Rows + 1) * (Columns + 1));
            var outline = new PointCollection();
            double tipHeight = 0;
            for (int row = 0; row <= Rows; row++)
            {
                double v = (double)row / Rows;
                // Ease into full pointer travel near the held bottom edge.
                double rowFollow = .38 + .62 * Smooth(v);
                int edgeStart = outline.Count;
                double rowRadius = radius * Taper(v, sideways);
                for (int col = 0; col <= Columns; col++)
                {
                    double u = (double)col / Columns;
                    double across = fromRight ? 1 - u : u;
                    // Advance one tooth at a time. Bend most at the moving
                    // junction between the fixed stub and the loose paper.
                    double free = progress - across;
                    double bend = Smooth(free * 1.8 + v * 1.65);
                    double follow = release + (1 - release) * bend * rowFollow;
                    double bow = Math.Sin(bend * Math.PI) * lift;
                    double fiber = row == 0 && free > 0 && col % 2 == 0 ? 2.2 : 0;
                    double x = width * u + slide.X * follow - translated.X + sign * bow * 7;
                    double y = height * v + slide.Y * follow - translated.Y + fiber + bow * 5 + 10 * lift * bend * (1 - v);
                    double z = 28 * bow + 9 * lift * bend;

                    double alongX = width * across * normal.X;
                    double alongY = height * (1 - v) * normal.Y;
                    double arc = start - alongX - alongY;
                    if (arc > 0)
                    {
                        // The edges are less tightly rolled than the part held
                        // between the fingers, softening both ends of the bend.
                        double side = (alongX - alongY) / start;
                        double localRadius = rowRadius * EdgeScale(side, across, upward);
                        double fold = Roll(arc, localRadius, turn, out rise);
                        double shiftX = dx * fold + sign * upward * rise * across * .48;
                        double shiftY = dy * fold + perspective * rise
                            + upward * across * across * distance * .20 * Smooth(arc / (.42 * start));
                        x += shiftX;
                        y -= shiftY;
                        z += rise;
                        if ((across == 0 || row == Rows) && arc > localRadius * Math.PI / 2)
                        {
                            var edge = new Point(width * u + shiftX, height * v - shiftY);
                            if (fromRight && row == Rows) outline.Insert(edgeStart, edge);
                            else outline.Add(edge);
                            if (across == 0 && row == Rows) tipHeight = rise;
                        }
                    }
                    points.Add(new Point3D(x, -y, z));
                }
            }
            points.Freeze();
            mesh.Positions = points;
            ShadeFace(outline, tipHeight);
        }
    }
}
