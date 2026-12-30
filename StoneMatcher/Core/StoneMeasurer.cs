using System;
using System.Collections.Generic;
using System.Linq;
using Rhino;
using Rhino.DocObjects;
using Rhino.Geometry;

namespace StoneMatcher
{
    public class StoneMeasurement
    {
        public double Length, Width, Depth;   // model units
        public Plane Frame;                   // origin = oriented-box centre, X = length, Y = width, Z = table up
        public bool TableFound;               // false = up direction came from the girdle fallback
        public double Fill;                   // outline area / (L x W): ~0.785 round/oval, ~0.95-1.0 square/step cuts
    }

    /// <summary>
    /// 1. Depth axis  = smallest principal axis (area-weighted PCA), snapped to the table facet normal.
    /// 2. Up          = side with the large flat table; fallback = girdle is closer to the table than the culet.
    /// 3. Length/Width = minimum-area rectangle of the outline projected onto the girdle plane (exact, hull-edge search).
    /// </summary>
    public static class StoneMeasurer
    {
        /// <summary>Measures any stone object, including block instances (e.g. library gems).</summary>
        public static StoneMeasurement Measure(RhinoObject obj)
        {
            var geoms = new List<GeometryBase>();
            Collect(obj, geoms, 0);
            return Measure(geoms);
        }

        static void Collect(RhinoObject obj, List<GeometryBase> list, int depth)
        {
            if (obj == null || depth > 8) return;
            if (obj is InstanceObject io) { foreach (var s in io.GetSubObjects()) Collect(s, list, depth + 1); }
            else if (obj.Geometry != null) list.Add(obj.Geometry);
        }

        public static StoneMeasurement Measure(GeometryBase g) => Measure(new List<GeometryBase> { g });

        public static StoneMeasurement Measure(IList<GeometryBase> geoms)
        {
            var mesh = new Mesh();
            foreach (var g in geoms) { var m = ToMesh(g); if (m != null) mesh.Append(m); }
            if (mesh.Faces.Count < 4 || mesh.Vertices.Count < 4) return null;
            mesh.Faces.ConvertQuadsToTriangles();

            // ---- per-face area, centroid, normal
            int fc = mesh.Faces.Count;
            var area = new double[fc]; var cen = new Point3d[fc]; var nrm = new Vector3d[fc];
            double total = 0, mx = 0, my = 0, mz = 0;
            for (int i = 0; i < fc; i++)
            {
                var f = mesh.Faces[i];
                Point3d a = mesh.Vertices[f.A], b = mesh.Vertices[f.B], c = mesh.Vertices[f.C];
                var cr = Vector3d.CrossProduct(b - a, c - a);
                double len = cr.Length;
                area[i] = 0.5 * len;
                cen[i] = new Point3d((a.X + b.X + c.X) / 3, (a.Y + b.Y + c.Y) / 3, (a.Z + b.Z + c.Z) / 3);
                nrm[i] = len > 1e-15 ? cr / len : Vector3d.Zero;
                total += area[i]; mx += area[i] * cen[i].X; my += area[i] * cen[i].Y; mz += area[i] * cen[i].Z;
            }
            if (total <= 0) return null;
            var mean = new Point3d(mx / total, my / total, mz / total);

            // ---- area-weighted covariance -> principal axes
            var cov = new double[3, 3];
            for (int i = 0; i < fc; i++)
            {
                double[] d = { cen[i].X - mean.X, cen[i].Y - mean.Y, cen[i].Z - mean.Z };
                for (int r = 0; r < 3; r++) for (int c = 0; c < 3; c++) cov[r, c] += area[i] * d[r] * d[c];
            }
            for (int r = 0; r < 3; r++) for (int c = 0; c < 3; c++) cov[r, c] /= total;
            Jacobi3(cov, out var ev, out var V);
            int iMin = 0, iMax = 0;
            for (int k = 1; k < 3; k++) { if (ev[k] < ev[iMin]) iMin = k; if (ev[k] > ev[iMax]) iMax = k; }
            var up = new Vector3d(V[0, iMin], V[1, iMin], V[2, iMin]); up.Unitize();
            var longHint = new Vector3d(V[0, iMax], V[1, iMax], V[2, iMax]);

            // ---- snap depth axis to the table facet (wide cone first, then tight)
            bool tableFound = false; Point3d tableCentre = Point3d.Unset;
            foreach (double deg in new[] { 15.0, 5.0 })
            {
                double cosT = Math.Cos(RhinoMath.ToRadians(deg));
                Vector3d sP = Vector3d.Zero, sN = Vector3d.Zero; double aP = 0, aN = 0;
                Vector3d cP = Vector3d.Zero, cN = Vector3d.Zero;
                for (int i = 0; i < fc; i++)
                {
                    double d = nrm[i] * up;
                    if (d >= cosT)       { sP += nrm[i] * area[i]; aP += area[i]; cP += new Vector3d(cen[i]) * area[i]; }
                    else if (d <= -cosT) { sN -= nrm[i] * area[i]; aN += area[i]; cN += new Vector3d(cen[i]) * area[i]; }
                }
                bool pos = aP >= aN;
                double aT = pos ? aP : aN, aO = pos ? aN : aP;
                if (aT < 0.02 * total) { tableFound = false; break; }
                var n = pos ? sP : sN; n.Unitize(); up = n;
                tableCentre = new Point3d((pos ? cP : cN) / aT);
                tableFound = aT > 3 * aO;
            }

            var pts = mesh.Vertices.ToPoint3dArray();
            MinMax(pts, mean, up, out double tmin, out double tmax);

            // ---- choose which way is "up" (table side)
            if (tableFound)
            {
                double tt = (tableCentre - mean) * up;
                if (tt - tmin < tmax - tt) up = -up;
            }
            else
            {
                // girdle (widest ring) sits closer to the table than to the culet
                var x = Perp(longHint, up); var y = Vector3d.CrossProduct(up, x);
                double rMax = 0; var r2 = new double[pts.Length];
                for (int i = 0; i < pts.Length; i++)
                {
                    var v = pts[i] - mean; double u = v * x, w = v * y;
                    r2[i] = u * u + w * w; if (r2[i] > rMax) rMax = r2[i];
                }
                double sum = 0; int cnt = 0;
                for (int i = 0; i < pts.Length; i++) if (r2[i] >= 0.94 * rMax) { sum += (pts[i] - mean) * up; cnt++; }
                double tg = cnt > 0 ? sum / cnt : 0;
                if (tg - tmin < tmax - tg) up = -up;
            }
            MinMax(pts, mean, up, out tmin, out tmax);

            // ---- min-area rectangle in the girdle plane
            var x0 = Perp(longHint, up); var y0 = Vector3d.CrossProduct(up, x0);
            var p2 = pts.Select(p => { var v = p - mean; return new Point2d(v * x0, v * y0); }).ToList();
            var hull = Hull(p2);
            double bestArea = double.MaxValue, bestAng = 0;
            var angles = new List<double> { 0 };
            for (int i = 0; i < hull.Count; i++)
            {
                var a = hull[i]; var b = hull[(i + 1) % hull.Count];
                angles.Add(Math.Atan2(b.Y - a.Y, b.X - a.X));
            }
            foreach (double ang in angles)
            {
                Extents(hull, ang, out double a0, out double a1, out double b0, out double b1);
                double ar = (a1 - a0) * (b1 - b0);
                if (ar < bestArea) { bestArea = ar; bestAng = ang; }
            }
            Extents(hull, bestAng, out double amin, out double amax, out double bmin, out double bmax);
            double ca = Math.Cos(bestAng), sa = Math.Sin(bestAng);
            var xL = x0 * ca + y0 * sa;
            var yL = -x0 * sa + y0 * ca;
            var centre = mean + xL * (0.5 * (amin + amax)) + yL * (0.5 * (bmin + bmax)) + up * (0.5 * (tmin + tmax));

            double ext1 = amax - amin, ext2 = bmax - bmin;
            Vector3d X = xL, Y = yL;
            if (ext2 > ext1) { X = yL; Y = -xL; var t = ext1; ext1 = ext2; ext2 = t; }
            var frame = new Plane(centre, X, Y);
            double depth = tmax - tmin;
            double fill = ext1 * ext2 > 0 ? HullArea(hull) / (ext1 * ext2) : 0;

            // CAD gems (NURBS): replace the mesh estimate with the exact box in the stone's own frame.
            if (geoms.All(g => !(g is Mesh)))
            {
                double x0b = double.MaxValue, x1b = double.MinValue, y0b = double.MaxValue, y1b = double.MinValue, z0b = double.MaxValue, z1b = double.MinValue;
                bool ok = true;
                foreach (var g in geoms)
                {
                    g.GetBoundingBox(frame, out Box box);
                    if (!box.IsValid) { ok = false; break; }
                    foreach (var c in box.GetCorners())
                    {
                        var v = c - frame.Origin; double px = v * frame.XAxis, py = v * frame.YAxis, pz = v * frame.ZAxis;
                        x0b = Math.Min(x0b, px); x1b = Math.Max(x1b, px); y0b = Math.Min(y0b, py); y1b = Math.Max(y1b, py); z0b = Math.Min(z0b, pz); z1b = Math.Max(z1b, pz);
                    }
                }
                double eL = x1b - x0b, eW = y1b - y0b, eD = z1b - z0b;
                if (ok && Math.Abs(eL - ext1) < 0.05 * ext1 && Math.Abs(eW - ext2) < 0.05 * ext2 && Math.Abs(eD - depth) < 0.05 * depth)
                { ext1 = Math.Max(eL, eW); ext2 = Math.Min(eL, eW); depth = eD; }
            }

            return new StoneMeasurement { Length = ext1, Width = ext2, Depth = depth, Frame = frame, TableFound = tableFound, Fill = fill };
        }

        // ------------------------------------------------------------------ helpers
        public static Mesh ToMesh(GeometryBase g)
        {
            switch (g)
            {
                case Mesh m: return m.DuplicateMesh();
                case Brep b: return Join(Mesh.CreateFromBrep(b, Fine()));
                case Extrusion e: var eb = e.ToBrep(); return eb == null ? null : Join(Mesh.CreateFromBrep(eb, Fine()));
                case SubD s: return Mesh.CreateFromSubD(s, 4);
                default: return null;
            }
        }

        static MeshingParameters Fine() => new MeshingParameters
        {
            Tolerance = 0.002, RelativeTolerance = 0, RefineGrid = true, JaggedSeams = false, SimplePlanes = false
        };

        static Mesh Join(Mesh[] parts)
        {
            if (parts == null || parts.Length == 0) return null;
            var m = new Mesh(); foreach (var p in parts) m.Append(p); return m;
        }

        static Vector3d Perp(Vector3d hint, Vector3d up)
        {
            var x = hint - (hint * up) * up;
            if (x.Length < 1e-9) x.PerpendicularTo(up);
            x.Unitize(); return x;
        }

        static void MinMax(Point3d[] pts, Point3d o, Vector3d dir, out double min, out double max)
        {
            min = double.MaxValue; max = double.MinValue;
            foreach (var p in pts) { double t = (p - o) * dir; if (t < min) min = t; if (t > max) max = t; }
        }

        static void Extents(List<Point2d> h, double ang, out double a0, out double a1, out double b0, out double b1)
        {
            double c = Math.Cos(ang), s = Math.Sin(ang);
            a0 = b0 = double.MaxValue; a1 = b1 = double.MinValue;
            foreach (var p in h)
            {
                double a = p.X * c + p.Y * s, b = -p.X * s + p.Y * c;
                if (a < a0) a0 = a; if (a > a1) a1 = a; if (b < b0) b0 = b; if (b > b1) b1 = b;
            }
        }

        /// <summary>Andrew's monotone chain convex hull.</summary>
        static List<Point2d> Hull(List<Point2d> pts)
        {
            var p = pts.OrderBy(q => q.X).ThenBy(q => q.Y).ToList();
            if (p.Count < 3) return p;
            var h = new Point2d[2 * p.Count]; int k = 0;
            for (int i = 0; i < p.Count; i++)
            {
                while (k >= 2 && Cross(h[k - 2], h[k - 1], p[i]) <= 0) k--;
                h[k++] = p[i];
            }
            for (int i = p.Count - 2, t = k + 1; i >= 0; i--)
            {
                while (k >= t && Cross(h[k - 2], h[k - 1], p[i]) <= 0) k--;
                h[k++] = p[i];
            }
            return h.Take(k - 1).ToList();
        }

        static double HullArea(List<Point2d> h)
        {
            double a = 0;
            for (int i = 0; i < h.Count; i++) { var p = h[i]; var q = h[(i + 1) % h.Count]; a += p.X * q.Y - q.X * p.Y; }
            return Math.Abs(a) * 0.5;
        }

        static double Cross(Point2d o, Point2d a, Point2d b) => (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X);

        /// <summary>Cyclic Jacobi eigen-solver for a symmetric 3x3. Eigenvectors are the columns of V.</summary>
        static void Jacobi3(double[,] A, out double[] w, out double[,] V)
        {
            var a = (double[,])A.Clone();
            V = new double[,] { { 1, 0, 0 }, { 0, 1, 0 }, { 0, 0, 1 } };
            for (int sweep = 0; sweep < 50; sweep++)
            {
                double off = a[0, 1] * a[0, 1] + a[0, 2] * a[0, 2] + a[1, 2] * a[1, 2];
                if (off < 1e-30) break;
                for (int p = 0; p < 2; p++)
                    for (int q = p + 1; q < 3; q++)
                    {
                        if (Math.Abs(a[p, q]) < 1e-300) continue;
                        double th = (a[q, q] - a[p, p]) / (2 * a[p, q]);
                        double t = th == 0 ? 1 : Math.Sign(th) / (Math.Abs(th) + Math.Sqrt(th * th + 1));
                        double c = 1 / Math.Sqrt(t * t + 1), s = t * c;
                        for (int k = 0; k < 3; k++) { double x = a[k, p], y = a[k, q]; a[k, p] = c * x - s * y; a[k, q] = s * x + c * y; }
                        for (int k = 0; k < 3; k++) { double x = a[p, k], y = a[q, k]; a[p, k] = c * x - s * y; a[q, k] = s * x + c * y; }
                        for (int k = 0; k < 3; k++) { double x = V[k, p], y = V[k, q]; V[k, p] = c * x - s * y; V[k, q] = s * x + c * y; }
                    }
            }
            w = new[] { a[0, 0], a[1, 1], a[2, 2] };
        }
    }
}
