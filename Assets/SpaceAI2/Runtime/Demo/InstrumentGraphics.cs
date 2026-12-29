using System.Collections.Generic;
using UnityEngine;

namespace SpaceAI2.Demo
{
    /// <summary>One dynamic mesh for the three displays and the collimated sight. Layout units are
    /// pixels at 900p and 70 degrees vertical FOV, relative to the optical axis, with Y down.</summary>
    internal sealed class InstrumentGraphics
    {
        public const float FocalLength = 642.67f;
        private const string Glyphs = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789-./+:% ";
        private const int FontSize = 40;
        private readonly CharacterInfo[] glyph = new CharacterInfo[128];
        private readonly List<Vector3> vertices = new List<Vector3>(8192);
        private readonly List<Vector2> uv = new List<Vector2>(8192);
        private readonly List<Color32> colors = new List<Color32>(8192);
        private readonly List<int> indices = new List<int>(12288);
        private readonly Mesh mesh;
        private readonly Font font;
        private readonly MeshRenderer renderer;
        private readonly MaterialPropertyBlock block = new MaterialPropertyBlock();
        private bool dirty = true;
        private static readonly Vector2 Fill = new Vector2(-1, 0);
        private static readonly Vector2 EdgeA = new Vector2(-2, -1.5f);
        private static readonly Vector2 EdgeB = new Vector2(-2, 1.5f);
        private float depth;
        private Vector2 origin;

        public InstrumentGraphics(MeshFilter filter, MeshRenderer display)
        {
            mesh = new Mesh { name = "Avionics" };
            mesh.MarkDynamic();
            filter.sharedMesh = mesh;
            renderer = display;
            font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Font.textureRebuilt += Invalidate;
        }

        public void Dispose()
        {
            Font.textureRebuilt -= Invalidate;
            Object.Destroy(mesh);
        }

        private void Invalidate(Font changed)
        {
            if (changed == font) dirty = true;
        }

        public void Begin()
        {
            vertices.Clear();
            uv.Clear();
            colors.Clear();
            indices.Clear();
            if (!dirty) return;
            font.RequestCharactersInTexture(Glyphs, FontSize, FontStyle.Bold);
            foreach (char c in Glyphs) font.GetCharacterInfo(c, out glyph[c], FontSize, FontStyle.Bold);
            block.SetTexture("_MainTex", font.material.mainTexture);
            renderer.SetPropertyBlock(block);
            dirty = false;
        }

        public void Submit()
        {
            mesh.Clear();
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0, true);
        }

        public void Panel(float x, float y, float distance)
        {
            origin = new Vector2(x, y);
            depth = distance;
        }

        private void Point(Vector2 p, Color32 color, Vector2 texcoord)
        {
            p = (origin + p) * (depth / FocalLength);
            vertices.Add(new Vector3(p.x, -p.y, depth));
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
            Vector2 side = new Vector2(-v.y, v.x) * (.75f * width);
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

        public void Disc(float radius, Color32 color)
        {
            const int count = 48;
            int center = vertices.Count;
            Point(Vector2.zero, color, Fill);
            for (int i = 0; i <= count; i++)
            {
                Point(Polar(i * (360f / count)) * radius, color, Fill);
                if (i == 0) continue;
                indices.Add(center);
                indices.Add(center + i);
                indices.Add(center + i + 1);
            }
        }

        // A fixed advance keeps numbers in place as their values change.
        public void Label(float x, float y, string text, float size, Color32 color, float spacing = .86f)
        {
            float scale = size / Mathf.Max(1, glyph['H'].maxY);
            x -= (text.Length - 1) * size * spacing * .5f;
            foreach (char c in text)
            {
                var g = glyph[c];
                if (c != ' ')
                {
                    float left = x - g.glyphWidth * scale * .5f;
                    float right = left + g.glyphWidth * scale;
                    float top = y + size * .5f - g.maxY * scale;
                    float bottom = top + g.glyphHeight * scale;
                    Quad();
                    Point(new Vector2(left, top), color, g.uvTopLeft);
                    Point(new Vector2(right, top), color, g.uvTopRight);
                    Point(new Vector2(right, bottom), color, g.uvBottomRight);
                    Point(new Vector2(left, bottom), color, g.uvBottomLeft);
                }
                x += size * spacing;
            }
        }
    }
}
