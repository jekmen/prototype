using System.Collections.Generic;
using Unity.Collections;
using UnityEditor;
using UnityEngine;

namespace SpaceAI2.Editor
{
    /// <summary>Cut each exterior LOD into rigid sections offline, keeping the fighter's paint UVs.</summary>
    internal static class FighterWreckBaker
    {
        private const string Folder = EffectPrefabBuilder.Folder + "/";

        [MenuItem("Tools/SpaceAI2/Bake Fighter Wrecks")]
        public static void Bake()
        {
            // Centre line, then mirrored engines, wings and weapon hardpoints.
            Bake("Vigil", new[] { new Vector3(0, 0, 4.9f), new Vector3(0, 0.6f, 0.9f), new Vector3(0, 0, -3.4f) },
                new Vector3(2.4f, 0, -5.7f), new Vector3(2.3f, 0.4f, -1.6f), new Vector3(6.7f, 0, -4.1f),
                new Vector3(4.4f, 0, 1.1f), new Vector3(2.5f, 1.5f, -4.2f));
            Bake("Umbra", new[] { new Vector3(0, 0, 2.6f), new Vector3(0, 0.4f, -0.5f), new Vector3(0, 0, -4.5f) },
                new Vector3(1.9f, 0, -5.5f), new Vector3(2.1f, 0.45f, -2.6f), new Vector3(4.5f, 0, -1.1f),
                new Vector3(3.9f, 0, 2.4f), new Vector3(2.8f, 0, 5.7f));
        }

        private struct Corner
        {
            public Vector3 Position, Normal;
            public Vector2 UV;
            public Vector2 Drive;
            public float Distance;

            public Corner Cut(Corner other)
            {
                float t = Distance / (Distance - other.Distance);
                return new Corner
                {
                    Position = Vector3.Lerp(Position, other.Position, t),
                    Normal = Vector3.Lerp(Normal, other.Normal, t).normalized,
                    UV = Vector2.Lerp(UV, other.UV, t),
                    Drive = Vector2.Lerp(Drive, other.Drive, t)
                };
            }
        }

        // Clip each face to the cell on this side of the bisector. No cracks at rest,
        // and each output triangle belongs entirely to one moving piece.
        private static void Clip(List<Corner> input, List<Corner> output, Plane plane)
        {
            output.Clear();
            Corner a = input[input.Count - 1];
            a.Distance = plane.GetDistanceToPoint(a.Position);
            for (int i = 0; i < input.Count; i++)
            {
                Corner b = input[i];
                b.Distance = plane.GetDistanceToPoint(b.Position);
                if ((a.Distance < 0f) != (b.Distance < 0f)) output.Add(a.Cut(b));
                if (b.Distance >= 0f) output.Add(b);
                a = b;
            }
        }

        private static void Bake(string fighter, Vector3[] spine, params Vector3[] side)
        {
            var sites = new List<Vector3>(spine);
            foreach (Vector3 v in side)
            {
                sites.Add(v);
                sites.Add(new Vector3(-v.x, v.y, v.z));
            }
            string path = $"{EditorAssets.Root}/Content/Fighters/{fighter}/{fighter}.fbx";
            Mesh source = null;
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
                if (asset is Mesh m && m.name.EndsWith("_Exterior_LOD2")) source = m;
            if (source == null) throw new System.InvalidOperationException($"Missing exterior LOD2 in {path}");

            BakeSections(fighter, sites, source);
        }

        [MenuItem("Tools/SpaceAI2/Bake Corvette Wrecks")]
        public static void BakeCorvettes()
        {
            BakeCapital("Bastion", new List<Vector3>
            {
                new(0, 0, -13), new(0, 2.4f, -9), new(0, -2.3f, -7.5f),
                new(0, 0, -3), new(0, 0, 3)
            }, new(5.4f, 0, -14), new(7, 0, -9), new(4.2f, 0, -6.5f),
                new(4, 0, -1), new(4.2f, 0, 5), new(4, 0, 10.1f), new(3.6f, 0, 16));
            BakeCapital("Reaver", new List<Vector3>
            {
                new(0, 0, -10.5f), new(0, 2.3f, -5.7f), new(0, -2.2f, -4.4f), new(0, 0, 1),
                new(0, 0, 5.6f), new(0, 1, 10.2f), new(0, -1, 14.8f)
            }, new(3.3f, -1, -15.5f), new(3.1f, 3.8f, -14.5f), new(3.2f, -0.5f, -10.2f),
                new(6.6f, 0, -7), new(4.4f, -1.2f, -3), new(5.1f, 0, 1));
        }

        [MenuItem("Tools/SpaceAI2/Bake Merchant Wreck")]
        public static void BakeMerchant()
        {
            // Separate the bridge, the tug, the freight racks and the three drives.
            BakeCapital("Meridian", new List<Vector3>
            {
                new(0, -6, 60), new(0, 7, 45), new(0, -6, 38),
                new(0, 2, 22), new(0, 1, 4), new(0, 0, -15),
                new(0, 4, -35), new(0, -6, -46), new(0, 4, -61)
            }, new(16, 4, 53), new(12, 0, 23), new(12, 0, 4), new(12, 0, -15),
                new(19, 0, -41), new(20, 2, -59));
        }

        private static void BakeCapital(string name, List<Vector3> sites, params Vector3[] side)
        {
            foreach (Vector3 v in side)
            {
                sites.Add(v);
                sites.Add(new Vector3(-v.x, v.y, v.z));
            }
            string path = $"{EditorAssets.Root}/Content/Models/{name}.fbx";
            foreach (var asset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (!(asset is Mesh m) || m.name != name + "_LOD1") continue;
                BakeSections(name, sites, m, true);
                return;
            }
            throw new System.InvalidOperationException($"Missing hull LOD1 in {path}");
        }

        private static void BakeSections(string fighter, List<Vector3> sites, Mesh source, bool capital = false)
        {
            // Read compressed imports in the editor without keeping a second CPU copy in the player.
            using var data = MeshUtility.AcquireReadOnlyMeshData(source);
            using var positions = new NativeArray<Vector3>(source.vertexCount, Allocator.Temp);
            using var normals = new NativeArray<Vector3>(source.vertexCount, Allocator.Temp);
            using var uv = new NativeArray<Vector2>(source.vertexCount, Allocator.Temp);
            using var drive = new NativeArray<Vector2>(source.vertexCount, Allocator.Temp);
            using var indices = new NativeArray<int>((int)source.GetIndexCount(0), Allocator.Temp);
            data[0].GetVertices(positions);
            data[0].GetNormals(normals);
            data[0].GetUVs(0, uv);
            if (capital && source.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord1))
                data[0].GetUVs(1, drive);
            data[0].GetIndices(indices, 0);
            var vertices = new List<Vector3>();
            var directions = new List<Vector3>();
            var paint = new List<Vector2>();
            var drives = new List<Vector2>();
            var pivots = new List<Vector4>();
            var impulses = new List<Vector4>();
            var triangles = new List<int>();
            var face = new List<Corner>(12);
            var clipped = new List<Corner>(12);
            var cuts = new List<Plane>();
            // Share only identical corners within one rigid section, preserving hard edges and UV seams.
            var remap = new Dictionary<(Vector3, Vector3, Vector2, Vector2), int>();
            for (int piece = 0; piece < sites.Count; piece++)
            {
                remap.Clear();
                Vector3 centre = sites[piece];
                cuts.Clear();
                foreach (Vector3 site in sites)
                    if (centre != site) cuts.Add(new Plane((centre - site).normalized, (centre + site) * 0.5f));

                float seed = Mathf.Repeat((piece + 1) * 0.618034f, 1f);
                Vector3 eject = (centre.normalized + Vector3.up * (seed - 0.5f)).normalized * (0.44f + 0.43f * seed);
                for (int i = 0; i < indices.Length; i += 3)
                {
                    face.Clear();
                    for (int j = 0; j < 3; j++)
                    {
                        int k = indices[i + j];
                        face.Add(new Corner { Position = positions[k], Normal = normals[k], UV = uv[k], Drive = drive[k] });
                    }
                    foreach (Plane cut in cuts)
                    {
                        Clip(face, clipped, cut);
                        (face, clipped) = (clipped, face);
                        if (face.Count < 3) break;
                    }
                    if (face.Count < 3) continue;

                    int first = -1, prev = -1;
                    for (int j = 0; j < face.Count; j++)
                    {
                        Corner v = face[j];
                        var key = (v.Position, v.Normal, v.UV, v.Drive);
                        if (!remap.TryGetValue(key, out int index))
                        {
                            index = vertices.Count;
                            remap.Add(key, index);
                            float distance = 1f;
                            foreach (Plane cut in cuts) distance = Mathf.Min(distance, cut.GetDistanceToPoint(v.Position));
                            vertices.Add(v.Position);
                            directions.Add(v.Normal);
                            paint.Add(v.UV);
                            if (capital) drives.Add(v.Drive);
                            pivots.Add(new Vector4(centre.x, centre.y, centre.z, seed));
                            impulses.Add(new Vector4(eject.x, eject.y, eject.z, distance));
                        }
                        if (j == 0) first = index;
                        if (j >= 2 && first != prev && index != prev && index != first)
                        {
                            triangles.Add(first);
                            triangles.Add(prev);
                            triangles.Add(index);
                        }
                        prev = index;
                    }
                }
            }

            string output = $"{Folder}{fighter} Wreck.asset";
            Mesh mesh = AssetDatabase.LoadAssetAtPath<Mesh>(output);
            bool create = mesh == null;
            if (create) mesh = new Mesh { name = fighter + " Wreck" };
            mesh.Clear();
            mesh.indexFormat = vertices.Count <= ushort.MaxValue ? UnityEngine.Rendering.IndexFormat.UInt16 :
                UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(vertices);
            mesh.SetNormals(directions);
            mesh.SetUVs(0, paint);
            mesh.SetUVs(1, pivots);
            mesh.SetUVs(2, impulses);
            if (capital) mesh.SetUVs(3, drives);
            mesh.SetTriangles(triangles, 0);
            // Include the full extent of the vertex shader's ballistic trajectories.
            float extent = Mathf.Max(75f, source.bounds.extents.magnitude + 55f);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * (2f * extent));
            if (create) AssetDatabase.CreateAsset(mesh, output);
            else EditorUtility.SetDirty(mesh);
            AssetDatabase.SaveAssetIfDirty(mesh);
        }
    }
}
