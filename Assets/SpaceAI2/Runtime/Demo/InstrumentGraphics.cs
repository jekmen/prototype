using System.Collections.Generic;
using UnityEngine;

namespace SpaceAI2.Demo
{
    /// <summary>One dynamic mesh for the displays and the collimated sight. Layout units are
    /// pixels at 900p and 70 degrees vertical FOV, relative to the optical axis, with Y down.</summary>
    internal sealed class InstrumentGraphics
    {
        public const float FocalLength = 642.67f;
        private const string Glyphs = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-./+:% ";
        private const float Cell = 1f / 8f;
        private readonly List<Vector3> vertices = new List<Vector3>(8192);
        private readonly List<Vector2> uv = new List<Vector2>(8192);
        private readonly List<Color32> colors = new List<Color32>(8192);
        private readonly List<int> indices = new List<int>(12288);
        private readonly Mesh mesh;
        private static readonly Vector2 Fill = new Vector2(-1, 0);
        private static readonly Vector2 EdgeA = new Vector2(-2, -2.5f);
        private static readonly Vector2 EdgeB = new Vector2(-2, 2.5f);
        private Vector3 origin, right, down;
        public Vector3 SightOrigin { get; set; }

        public InstrumentGraphics(MeshFilter filter)
        {
            mesh = new Mesh { name = "Avionics" };
            mesh.MarkDynamic();
            filter.sharedMesh = mesh;
        }

        public void Dispose() => Object.Destroy(mesh);

        public void Begin()
        {
            SightOrigin = Vector3.zero;
            vertices.Clear();
            uv.Clear();
            colors.Clear();
            indices.Clear();
        }

        public void Submit()
        {
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0, true);
        }

        public void Panel(float x, float y, float distance, float radians = 0)
        {
            float unit = distance / FocalLength;
            origin = SightOrigin + new Vector3(x * unit, -y * unit, distance);
            right = new Vector3(Mathf.Cos(radians), -Mathf.Sin(radians), 0) * unit;
            down = new Vector3(right.y, -right.x, 0);
        }

        // Match the glass mounts in both airframes. Rotate each panel once, including its type and gauges.
        public void Console(float x, float y, float distance)
        {
            Panel(x, y, distance);
            Mount(new Vector3(0, -.317f, .64f), Quaternion.AngleAxis(.345f * Mathf.Rad2Deg, Vector3.right));
        }

        public void SwitchBank(float x, float y, float distance, float radians)
        {
            Panel(x, y, distance, radians);
            float side = Mathf.Sign(x);
            Mount(new Vector3(side * .421f, -.21f, .39f),
                Quaternion.AngleAxis(.25f * Mathf.Rad2Deg, Vector3.right) *
                Quaternion.AngleAxis(side * .562f * Mathf.Rad2Deg, Vector3.up));
            origin += new Vector3(side * .003f, 0, .017f);
        }

        public void Brow()
        {
            // Centre of the identification plate, just above the pilot's line of sight.
            origin = new Vector3(0, .2838f, .4012f);
            right = Vector3.right * .00068f;
            down = new Vector3(0, -.866f, .5f) * .00068f;
        }

        // The two angled panels are mirrored about the seat. Dimensions are local metres.
        public void SidePanel(int side)
        {
            var normal = new Vector3(.37f, -.226f, .425f).normalized;
            Vector3 across = Vector3.Cross(Vector3.up, normal).normalized;
            Vector3 up = Vector3.Cross(normal, across);
            Quaternion roll = Quaternion.AngleAxis(.128f * Mathf.Rad2Deg, normal);
            across = roll * across;
            up = roll * up;
            origin = new Vector3(.377f, -.230f, .372f) + across * .024f + up * .019f - normal * .0075f;
            right = across * (side * .000657f);
            down = up * -.000657f;
            origin.x *= side;
            right.x *= side;
            down.x *= side;
        }

        // The small inboard screen lies on the right arm console, facing up and in.
        public void EnginePanel()
        {
            origin = new Vector3(.3772f, -.329f, .022f);
            right = Vector3.back * .001f;
            down = new Vector3(-.000761f, -.000648f, 0);
        }

        private void Mount(Vector3 pivot, Quaternion rotation)
        {
            origin = pivot + rotation * (origin - pivot);
            right = rotation * right;
            down = rotation * down;
        }

        private void Point(Vector2 p, Color32 color, Vector2 texcoord)
        {
            vertices.Add(origin + right * p.x + down * p.y);
            colors.Add(color);
            uv.Add(texcoord);
        }

        private void Quad()
        {
            int n = vertices.Count;
            indices.Add(n);
            indices.Add(n + 1);
            indices.Add(n + 2);
            indices.Add(n);
            indices.Add(n + 2);
            indices.Add(n + 3);
        }

        public void Box(float x, float y, float w, float h, Color32 color)
        {
            Quad();
            Point(new Vector2(x, y), color, Fill);
            Point(new Vector2(x + w, y), color, Fill);
            Point(new Vector2(x + w, y + h), color, Fill);
            Point(new Vector2(x, y + h), color, Fill);
        }

        // Soft lens reflections share the instrument draw call. UVs -4..-3 select the radial falloff.
        public void Glow(float x, float y, float w, float h, float slope, Color32 color)
        {
            Quad();
            Point(new Vector2(x - w, y - h - slope), color, new Vector2(-4, -1));
            Point(new Vector2(x + w, y - h + slope), color, new Vector2(-3, -1));
            Point(new Vector2(x + w, y + h + slope), color, new Vector2(-3, 1));
            Point(new Vector2(x - w, y + h - slope), color, new Vector2(-4, 1));
        }

        public void Line(float x, float y, float x2, float y2, float width, Color32 color)
            => Line(new Vector2(x, y), new Vector2(x2, y2), width, color);

        public void Line(Vector2 a, Vector2 b, float width, Color32 color)
        {
            Vector2 v = (b - a).normalized;
            Vector2 side = new Vector2(-v.y, v.x) * (1.25f * width);
            Quad();
            Point(a - side, color, EdgeA);
            Point(b - side, color, EdgeA);
            Point(b + side, color, EdgeB);
            Point(a + side, color, EdgeB);
        }

        public static Vector2 Polar(float angle)
        {
            float a = angle * Mathf.Deg2Rad;
            return new Vector2(Mathf.Sin(a), -Mathf.Cos(a));
        }

        public void Arc(float x, float y, float radius, float start, float sweep, float width, Color32 color)
        {
            int segments = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(sweep) / 8f));
            Vector2 center = new Vector2(x, y);
            Vector2 last = center + Polar(start) * radius;
            for (int i = 1; i <= segments; i++)
            {
                Vector2 next = center + Polar(start + sweep * i / segments) * radius;
                Line(last, next, width, color);
                last = next;
            }
        }

        // Negative UV ranges select procedural graphics in the shared instrument material.
        public void Scope(float radius, Color32 color)
        {
            Quad();
            Point(new Vector2(-radius, -radius), color, new Vector2(-6, -1));
            Point(new Vector2(radius, -radius), color, new Vector2(-5, -1));
            Point(new Vector2(radius, radius), color, new Vector2(-5, 1));
            Point(new Vector2(-radius, radius), color, new Vector2(-6, 1));
        }

        public void Canopy(Color32 color)
        {
            Quad();
            Point(new Vector2(-1260, -520), color, new Vector2(-8, -1));
            Point(new Vector2(1260, -520), color, new Vector2(-7, -1));
            Point(new Vector2(1260, 520), color, new Vector2(-7, 1));
            Point(new Vector2(-1260, 520), color, new Vector2(-8, 1));
        }

        public void Triangle(Vector2 a, Vector2 b, Vector2 c, Color32 color)
        {
            int start = vertices.Count;
            Point(a, color, Fill);
            Point(b, color, Fill);
            Point(c, color, Fill);
            indices.Add(start);
            indices.Add(start + 1);
            indices.Add(start + 2);
        }

        // Each cell is 64 texels square with a 40 texel cap height and a signed distance field.
        public void Label(float x, float y, string text, float size, Color32 color, float spacing = .94f)
        {
            float advance = size * spacing;
            float half = size * .8f;
            x -= (text.Length - 1) * advance * .5f;
            foreach (char c in text)
            {
                int index = Glyphs.IndexOf(c);
                if (index >= 0 && c != ' ')
                {
                    float u = (index % 8) * Cell;
                    float v = 1 - (index / 8) * Cell;
                    Quad();
                    Point(new Vector2(x - half, y - half), color, new Vector2(u, v));
                    Point(new Vector2(x + half, y - half), color, new Vector2(u + Cell, v));
                    Point(new Vector2(x + half, y + half), color, new Vector2(u + Cell, v - Cell));
                    Point(new Vector2(x - half, y + half), color, new Vector2(u, v - Cell));
                }
                x += advance;
            }
        }
    }
}
