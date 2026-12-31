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
        internal const double PullDistance = 136;
        internal const double Border = PullDistance + 16;
        const int Columns = 96, Rows = 16;
        readonly MeshGeometry3D mesh = new MeshGeometry3D();
        readonly double width, height;
        readonly bool fromRight;
        internal bool Detached { get; private set; }
        internal Vector Offset { get; private set; }
        static readonly DependencyProperty ReturnProperty =
            DependencyProperty.Register("Return", typeof(double), typeof(LiftedPage),
                new PropertyMetadata(1.0, (s,e) => {
                    var leaf = (LiftedPage)s;
                    leaf.Bend(leaf.Offset * (double)e.NewValue);
                }));

        internal LiftedPage(Canvas leaf, bool fromRight)
        {
            this.fromRight = fromRight;
            width = leaf.ActualWidth;
            height = leaf.ActualHeight;
            Width = width + 2 * Border;
            Height = height + 2 * Border;
            Camera = new OrthographicCamera(new Point3D(width / 2, -height / 2, 450),
                new Vector3D(0,0,-1), new Vector3D(0,1,0), Width);
            IsHitTestVisible = false;
            Effect = new DropShadowEffect {
                BlurRadius = 13, ShadowDepth = 6, Direction = 265, Opacity = .32,
                Color = Color.FromRgb(65,44,18)
            };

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
            var paper = new DiffuseMaterial(new ImageBrush(TornSheet.Snapshot(leaf)));
            var scene = new Model3DGroup();
            scene.Children.Add(new AmbientLight(Color.FromRgb(172,172,172)));
            scene.Children.Add(new DirectionalLight(Color.FromRgb(142,142,142), new Vector3D(.55,-.65,-.72)));
            scene.Children.Add(new GeometryModel3D(mesh, paper) { BackMaterial = paper });
            Children.Add(new ModelVisual3D { Content = scene });
        }

        internal void Pull(Vector offset)
        {
            Offset = offset;
            if (Detached) return;
            Detached = offset.Length >= PullDistance;
            // Once free the window itself follows the mouse. Keep the same
            // texture until the user actually sticks the note to the desk.
            Bend(Detached ? new Vector() : offset);
        }

        internal void SpringBack(Window overlay)
        {
            var settle = new DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(155)) {
                EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut }
            };
            settle.Completed += delegate { if (overlay.IsVisible) overlay.Close(); };
            BeginAnimation(ReturnProperty, settle);
        }

        void Bend(Vector offset)
        {
            double progress = Detached ? 1 : offset.Length / PullDistance;
            double release = Math.Max(0, (progress - .80) / .20);
            release *= release * (3 - 2 * release);
            var points = new Point3DCollection((Rows + 1) * (Columns + 1));
            for (int row = 0; row <= Rows; row++)
            {
                double v = (double)row / Rows;
                for (int col = 0; col <= Columns; col++)
                {
                    double u = (double)col / Columns;
                    double across = fromRight ? 1 - u : u;
                    // Advance one tooth at a time. Bend most at the moving
                    // junction between the fixed stub and the loose paper.
                    double free = progress - across;
                    double bend = Math.Min(1, Math.Max(0, free * 1.8 + v * 1.65));
                    bend *= bend * (3 - 2 * bend);
                    double follow = release + (1 - release) * bend * (.38 + .6 * v);
                    double lift = (1 - release) * Math.Min(1, progress * 4);
                    double bow = Math.Sin(bend * Math.PI) * lift;
                    double fiber = row == 0 && free > 0 && col % 2 == 0 ? 2.2 : 0;
                    double x = width * u + offset.X * follow + (fromRight ? -1 : 1) * bow * 7;
                    double y = height * v + offset.Y * follow + fiber + bow * 5 + 10 * lift * bend * (1 - v);
                    points.Add(new Point3D(x, -y, 28 * bow + 9 * lift * bend));
                }
            }
            points.Freeze();
            mesh.Positions = points;
        }
    }
}
