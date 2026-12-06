using System.Collections.Generic;
using UnityEngine;

namespace CampusNav.Minimap
{
    /// <summary>
    /// Flat, vertex-coloured meshes for the 2D map, lying in the XZ plane
    /// (x = east, z = north) at a given height. Drawn with the always-included
    /// Sprites/Default shader, which shows vertex colours and culls nothing.
    /// </summary>
    public static class MapMeshes
    {
        public static Mesh Polygon(IList<Vector2> outline, float y, Color color)
        {
            var pts = new List<Vector2>(outline);
            if (pts.Count > 1 && pts[0] == pts[pts.Count - 1]) pts.RemoveAt(pts.Count - 1);
            var mesh = new Mesh { name = "MapPolygon" };
            if (pts.Count < 3) return mesh;

            var verts = new List<Vector3>(pts.Count);
            foreach (var p in pts) verts.Add(new Vector3(p.x, y, p.y));
            mesh.SetVertices(verts);
            mesh.SetColors(Fill(color, verts.Count));
            mesh.SetTriangles(PolygonTriangulator.Triangulate(pts), 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A ribbon of the given width along a polyline (joints are simply overlapped).</summary>
        public static Mesh Strip(IList<Vector2> line, float width, float y, Color color)
        {
            var verts = new List<Vector3>();
            var tris = new List<int>();
            float h = width * 0.5f;
            for (int i = 0; i + 1 < line.Count; i++)
            {
                Vector2 a = line[i], b = line[i + 1], d = b - a;
                if (d.sqrMagnitude < 1e-6f) continue;
                Vector2 n = new Vector2(-d.y, d.x).normalized * h;
                Vector2 e = d.normalized * h; // extend ends so joints overlap
                int s = verts.Count;
                verts.Add(V(a - e + n, y));
                verts.Add(V(b + e + n, y));
                verts.Add(V(b + e - n, y));
                verts.Add(V(a - e - n, y));
                tris.AddRange(new[] { s, s + 1, s + 2, s, s + 2, s + 3 });
            }
            var mesh = new Mesh { name = "MapStrip" };
            mesh.SetVertices(verts);
            mesh.SetColors(Fill(color, verts.Count));
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A disc of radius 1 centred on the origin (scale the transform to size it).</summary>
        public static Mesh Disc(int segments, float y, Color color)
        {
            var verts = new List<Vector3> { new Vector3(0f, y, 0f) };
            var tris = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float a = i * Mathf.PI * 2f / segments;
                verts.Add(new Vector3(Mathf.Sin(a), y, Mathf.Cos(a)));
                if (i > 0) tris.AddRange(new[] { 0, i, i + 1 });
            }
            var mesh = new Mesh { name = "MapDisc" };
            mesh.SetVertices(verts);
            mesh.SetColors(Fill(color, verts.Count));
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A wedge (heading cone) pointing along +Z, radius 1, fading to clear at the rim.</summary>
        public static Mesh Wedge(float halfAngleDegrees, int segments, float y, Color color)
        {
            var verts = new List<Vector3> { new Vector3(0f, y, 0f) };
            var cols = new List<Color> { color };
            var tris = new List<int>();
            Color rim = color;
            rim.a = 0f;
            for (int i = 0; i <= segments; i++)
            {
                float a = Mathf.Deg2Rad * Mathf.Lerp(-halfAngleDegrees, halfAngleDegrees, i / (float)segments);
                verts.Add(new Vector3(Mathf.Sin(a), y, Mathf.Cos(a)));
                cols.Add(rim);
                if (i > 0) tris.AddRange(new[] { 0, i, i + 1 });
            }
            var mesh = new Mesh { name = "MapWedge" };
            mesh.SetVertices(verts);
            mesh.SetColors(cols);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        public static void Recolor(Mesh mesh, Color color) => mesh.SetColors(Fill(color, mesh.vertexCount));

        /// <summary>Even-odd point-in-polygon test (x/z plane).</summary>
        public static bool Contains(IList<Vector2> polygon, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = polygon.Count - 1; i < polygon.Count; j = i++)
            {
                Vector2 a = polygon[i], b = polygon[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        public static Vector2 Centroid(IList<Vector2> polygon)
        {
            Vector2 sum = Vector2.zero;
            foreach (var p in polygon) sum += p;
            return polygon.Count > 0 ? sum / polygon.Count : Vector2.zero;
        }

        private static Vector3 V(Vector2 p, float y) => new Vector3(p.x, y, p.y);

        private static List<Color> Fill(Color c, int n)
        {
            var list = new List<Color>(n);
            for (int i = 0; i < n; i++) list.Add(c);
            return list;
        }
    }
}
