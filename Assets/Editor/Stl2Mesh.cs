using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;

// Converts STL files into Unity mesh assets for the SO-101 build.
//
// Axis convention (used by every script in this task):
//   URDF is Z up, right handed, meters. Unity is Y up, left handed, meters.
//   Points and directions are rotated by -90 degrees about X: (x, y, z) -> (x, z, -y).
//   That is a proper rotation (determinant +1), so geometry is never mirrored, triangle winding
//   stays valid and a positive URDF joint angle stays positive about the rotated axis.
//
// Units: the exported STLs are in millimeters. 1 Unity unit is 1 meter, so the scale is baked into
// the vertices and the meshes are used directly, with no importer scale factor involved.
//
// The mesh is saved as a .asset, not as an imported model, which is what makes the references
// survive a domain reload and an AssetDatabase.Refresh.
public static class Stl2Mesh
{
    public const string DefaultSourceFolder = "Assets/Robot/SO101/SourceSTL";
    public const string DefaultOutputFolder = "Assets/Robot/SO101/Models";
    public const int SmoothingAngleDegrees = 30;

    // cos(30 degrees): facet normals closer than this share one smooth normal.
    static readonly float SmoothCos = Mathf.Cos(SmoothingAngleDegrees * Mathf.Deg2Rad);

    // Weld positions closer than one micrometer. STL repeats exact vertex values per triangle, so
    // this merges duplicates without touching real geometry detail.
    const float WeldQuantum = 1e6f;

    public struct MeshStats
    {
        public int rawVertices;
        public int vertices;
        public int triangles;
        public float unitScale;
        public string assetPath;
    }

    [MenuItem("Tools/SO101/Convert STL")]
    public static void ConvertFromMenu()
    {
        int count = 0;
        EnsureFolder(DefaultOutputFolder);
        foreach (string path in Directory.GetFiles(DefaultSourceFolder, "*.stl"))
        {
            string name = Path.GetFileNameWithoutExtension(path) + "_SO101";
            MeshStats stats;
            ConvertFile(path, name, DefaultOutputFolder, out stats);
            count++;
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[SO101] {0}: {1} triangles, {2} verts (from {3} raw), unit scale {4}",
                name, stats.triangles, stats.vertices, stats.rawVertices, stats.unitScale));
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[SO101] Converted " + count + " STL files into " + DefaultOutputFolder + ".");
    }

    // URDF to Unity point/vector conversion, see the convention at the top of this file.
    public static Vector3 ToUnity(Vector3 p)
    {
        return new Vector3(p.x, p.z, -p.y);
    }

    public static Mesh ConvertFile(string stlPath, string meshName, string outputFolder)
    {
        MeshStats ignored;
        return ConvertFile(stlPath, meshName, outputFolder, out ignored);
    }

    public static Mesh ConvertFile(string stlPath, string meshName, string outputFolder, out MeshStats stats)
    {
        return ConvertFile(stlPath, meshName, outputFolder, out stats, null);
    }

    // preTransform is applied in meters, in URDF axes, right after unit scaling and before the axis
    // conversion. It exists to move a mesh from one part frame into another, see the servo remap in
    // SO101Builder. Pass null for the identity.
    public static Mesh ConvertFile(string stlPath, string meshName, string outputFolder, out MeshStats stats,
        System.Func<Vector3, Vector3> preTransform)
    {
        int triangleCount;
        List<Vector3> raw = ReadStlVertices(stlPath, out triangleCount);
        if (triangleCount == 0) throw new IOException("No triangles found in " + stlPath);

        // Unit detection from the bounding box: a printed SO-101 part is 20 to 200 mm long, so a part
        // that is more than a few units across in the file is in millimeters.
        Bounds rawBounds = BoundsOf(raw);
        float unitScale = Mathf.Max(rawBounds.size.x, Mathf.Max(rawBounds.size.y, rawBounds.size.z)) > 5f ? 0.001f : 1f;

        // Weld duplicate vertices. STL stores three unshared vertices per triangle.
        var weldLookup = new Dictionary<Vector3Int, int>(triangleCount);
        var weldPositions = new List<Vector3>(triangleCount);
        var cornerWeld = new int[triangleCount * 3];
        for (int i = 0; i < triangleCount * 3; i++)
        {
            Vector3 p = raw[i] * unitScale;
            if (preTransform != null) p = preTransform(p);
            p = ToUnity(p);
            var key = new Vector3Int(
                Mathf.RoundToInt(p.x * WeldQuantum),
                Mathf.RoundToInt(p.y * WeldQuantum),
                Mathf.RoundToInt(p.z * WeldQuantum));
            if (!weldLookup.TryGetValue(key, out int existing))
            {
                existing = weldPositions.Count;
                weldLookup.Add(key, existing);
                weldPositions.Add(p);
            }
            cornerWeld[i] = existing;
        }

        // Facet normals straight from the winding. The winding is outward because the STL is, and the
        // axis conversion is a proper rotation, so it stays outward in Unity.
        var facetNormals = new Vector3[triangleCount];
        for (int t = 0; t < triangleCount; t++)
        {
            Vector3 a = weldPositions[cornerWeld[t * 3]];
            Vector3 b = weldPositions[cornerWeld[t * 3 + 1]];
            Vector3 c = weldPositions[cornerWeld[t * 3 + 2]];
            Vector3 n = Vector3.Cross(b - a, c - a);
            float length = n.magnitude;
            facetNormals[t] = length > 1e-12f ? n / length : Vector3.up;
        }

        // Which triangles touch each welded vertex.
        int weldCount = weldPositions.Count;
        var incident = new List<int>[weldCount];
        for (int corner = 0; corner < triangleCount * 3; corner++)
        {
            int w = cornerWeld[corner];
            List<int> list = incident[w];
            if (list == null)
            {
                list = new List<int>(6);
                incident[w] = list;
            }
            list.Add(corner);
        }

        // Angle thresholded smooth normals: triangles meeting at one vertex share a normal only while
        // their facet normals stay within 30 degrees of each other, so sharp printed edges stay sharp.
        var vertices = new List<Vector3>(weldCount * 2);
        var normals = new List<Vector3>(weldCount * 2);
        var uvs = new List<Vector2>(weldCount * 2);
        var groupBase = new int[weldCount];
        var cornerGroup = new int[triangleCount * 3];
        var cornerVertex = new int[triangleCount * 3];
        var groupSum = new List<Vector3>(32);

        for (int w = 0; w < weldCount; w++)
        {
            groupBase[w] = vertices.Count;
            List<int> corners = incident[w];
            if (corners == null) continue; // Unused welded vertex, nothing to emit.

            groupSum.Clear();
            for (int k = 0; k < corners.Count; k++)
            {
                int corner = corners[k];
                Vector3 facet = facetNormals[corner / 3];
                int group = -1;
                for (int g = 0; g < groupSum.Count; g++)
                {
                    if (Vector3.Dot(facet, groupSum[g].normalized) >= SmoothCos)
                    {
                        group = g;
                        break;
                    }
                }
                if (group < 0)
                {
                    group = groupSum.Count;
                    groupSum.Add(Vector3.zero);
                }
                groupSum[group] += facet;
                cornerGroup[corner] = group;
            }

            Vector3 position = weldPositions[w];
            for (int g = 0; g < groupSum.Count; g++)
            {
                Vector3 normal = groupSum[g].normalized;
                vertices.Add(position);
                normals.Add(normal);
                uvs.Add(BoxProjectedUV(position, normal));
            }
        }

        for (int corner = 0; corner < triangleCount * 3; corner++)
        {
            cornerVertex[corner] = groupBase[cornerWeld[corner]] + cornerGroup[corner];
        }

        var mesh = new Mesh { name = meshName };
        string assetPath = outputFolder + "/" + meshName + ".asset";

        // Reuse the existing asset when there is one. Recreating it would change its GUID and break the
        // prefab references, which is exactly the kind of missing mesh this pipeline has to avoid.
        var reused = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
        if (reused != null) mesh = reused;
        mesh.Clear();
        // UInt32 indices when a part needs more than 65535 vertices. Decided before the vertices are
        // handed to the mesh, which is the order Unity requires.
        mesh.indexFormat = vertices.Count > 65535
            ? UnityEngine.Rendering.IndexFormat.UInt32
            : UnityEngine.Rendering.IndexFormat.UInt16;
        mesh.SetVertices(vertices);
        mesh.SetNormals(normals);
        mesh.SetUVs(0, uvs);
        mesh.SetTriangles(cornerVertex, 0, true);
        if (reused != null) EditorUtility.SetDirty(reused);
        else AssetDatabase.CreateAsset(mesh, assetPath);

        stats = new MeshStats
        {
            rawVertices = triangleCount * 3,
            vertices = vertices.Count,
            triangles = triangleCount,
            unitScale = unitScale,
            assetPath = assetPath
        };
        return mesh;
    }

    // Box projection by dominant normal axis. Coordinates are in meters, so UVs are small: this is
    // enough for untextured plastic, and it has seams at the axis switches when a texture is added
    // later. shortcut: box UVs only, unwrap properly if the parts ever get a texture atlas.
    static Vector2 BoxProjectedUV(Vector3 position, Vector3 normal)
    {
        Vector3 a = new Vector3(Mathf.Abs(normal.x), Mathf.Abs(normal.y), Mathf.Abs(normal.z));
        if (a.x >= a.y && a.x >= a.z) return new Vector2(position.z, position.y);
        if (a.y >= a.z) return new Vector2(position.x, position.z);
        return new Vector2(position.x, position.y);
    }

    static Bounds BoundsOf(List<Vector3> points)
    {
        if (points.Count == 0) return new Bounds();
        Vector3 min = points[0];
        Vector3 max = points[0];
        for (int i = 1; i < points.Count; i++)
        {
            min = Vector3.Min(min, points[i]);
            max = Vector3.Max(max, points[i]);
        }
        var bounds = new Bounds();
        bounds.SetMinMax(min, max);
        return bounds;
    }

    // Binary detection by size: a binary STL is exactly 84 + 50 * triangleCount bytes. Anything else
    // is parsed as ASCII.
    static List<Vector3> ReadStlVertices(string path, out int triangleCount)
    {
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length >= 84)
        {
            uint facets = System.BitConverter.ToUInt32(bytes, 80);
            if (bytes.LongLength == 84L + 50L * facets)
            {
                triangleCount = (int)facets;
                var binary = new List<Vector3>(triangleCount * 3);
                int offset = 84;
                for (int t = 0; t < triangleCount; t++)
                {
                    offset += 12; // Skip the stored facet normal, it is recomputed from the winding.
                    for (int v = 0; v < 3; v++)
                    {
                        binary.Add(new Vector3(
                            System.BitConverter.ToSingle(bytes, offset),
                            System.BitConverter.ToSingle(bytes, offset + 4),
                            System.BitConverter.ToSingle(bytes, offset + 8)));
                        offset += 12;
                    }
                    offset += 2; // Attribute byte count.
                }
                return binary;
            }
        }

        var ascii = new List<Vector3>(1024);
        foreach (string line in File.ReadLines(path))
        {
            string trimmed = line.TrimStart();
            if (!trimmed.StartsWith("vertex", System.StringComparison.OrdinalIgnoreCase)) continue;
            string[] parts = trimmed.Split(new[] { ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 4) continue;
            ascii.Add(new Vector3(
                float.Parse(parts[1], CultureInfo.InvariantCulture),
                float.Parse(parts[2], CultureInfo.InvariantCulture),
                float.Parse(parts[3], CultureInfo.InvariantCulture)));
        }
        triangleCount = ascii.Count / 3;
        if (ascii.Count % 3 != 0) throw new IOException("ASCII STL is not a triangle list: " + path);
        return ascii;
    }

    public static void EnsureFolder(string assetFolder)
    {
        if (AssetDatabase.IsValidFolder(assetFolder)) return;
        string parent = Path.GetDirectoryName(assetFolder).Replace('\\', '/');
        string leaf = Path.GetFileName(assetFolder);
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, leaf);
    }
}
