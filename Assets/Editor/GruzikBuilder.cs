using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Builds the GRUZIK2.0 line follower prefabs from the OBJ files and layout.json written by
// Tools/convert_gruzik_step.py. Touches only Assets/Robot/Gruzik: no scene, catalog or SO-101 asset.
// Safe to run repeatedly, prefabs are overwritten in place.
public static class GruzikBuilder
{
    const string Root = "Assets/Robot/Gruzik";
    const string LayoutPath = Root + "/Data/layout.json";
    const string TexturePath = Root + "/Textures/GruzikPalette.png";
    const string MaterialPath = Root + "/Materials/GruzikPalette.mat";
    const string PartsFolder = Root + "/Prefabs/Parts";
    const string AssemblyPath = Root + "/Prefabs/Gruzik_Assembled.prefab";

    [Serializable]
    class PartLayout
    {
        public string id;
        public string displayName;
        public string parent;
        public float x, y, z;

        public Vector3 Position { get { return new Vector3(x, y, z); } }
    }

    [Serializable]
    class Layout
    {
        public PartLayout[] parts;
    }

    [MenuItem("Tools/Gruzik/Build Prefabs")]
    public static void Build()
    {
        AssetDatabase.Refresh();
        if (!File.Exists(LayoutPath))
        {
            Debug.LogError("[Gruzik] Missing " + LayoutPath + ". Run Tools/convert_gruzik_step.py first.");
            return;
        }
        Layout layout = JsonUtility.FromJson<Layout>(File.ReadAllText(LayoutPath));
        var byId = layout.parts.ToDictionary(p => p.id);

        Directory.CreateDirectory(PartsFolder);
        Directory.CreateDirectory(Path.GetDirectoryName(MaterialPath));
        AssetDatabase.Refresh();
        Material material = BuildMaterial();

        var prefabs = new Dictionary<string, GameObject>();
        foreach (PartLayout part in layout.parts) prefabs[part.id] = BuildPart(part, layout.parts, byId, material);
        BuildAssembly(layout.parts, byId, prefabs);

        AssetDatabase.SaveAssets();
        Selection.activeObject = AssetDatabase.LoadAssetAtPath<GameObject>(AssemblyPath);
        EditorGUIUtility.PingObject(Selection.activeObject);
        Debug.Log("[Gruzik] Built " + prefabs.Count + " part prefabs and " + AssemblyPath);
    }

    static Material BuildMaterial()
    {
        var importer = (TextureImporter)AssetImporter.GetAtPath(TexturePath);
        importer.filterMode = FilterMode.Point;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.mipmapEnabled = false;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.SaveAndReimport();

        var material = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, MaterialPath);
        }
        material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(TexturePath));
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_Smoothness", 0.35f);
        EditorUtility.SetDirty(material);
        return material;
    }

    static Mesh LoadMesh(string partId)
    {
        string path = Root + "/Models/" + partId + ".obj";
        var importer = (ModelImporter)AssetImporter.GetAtPath(path);
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        importer.importNormals = ModelImporterNormals.Import;
        importer.SaveAndReimport();
        return AssetDatabase.LoadAllAssetsAtPath(path).OfType<Mesh>().First();
    }

    static GameObject BuildPart(PartLayout part, PartLayout[] all, Dictionary<string, PartLayout> byId, Material material)
    {
        Scene preview = EditorSceneManager.NewPreviewScene();
        try
        {
            var root = new GameObject("Part_" + part.id);
            SceneManager.MoveGameObjectToScene(root, preview);

            var assemblyPart = root.AddComponent<AssemblyPart>();
            assemblyPart.partId = part.id;
            assemblyPart.displayName = part.displayName;
            var prerequisites = new List<string>();
            for (string id = part.parent; !string.IsNullOrEmpty(id); id = byId[id].parent) prerequisites.Add(id);
            assemblyPart.prerequisitePartIds = prerequisites.ToArray();

            var visual = new GameObject("Visual");
            visual.transform.SetParent(root.transform, false);
            int partLayer = LayerMask.NameToLayer("Part");
            if (partLayer >= 0) visual.layer = partLayer;
            Mesh mesh = LoadMesh(part.id);
            visual.AddComponent<MeshFilter>().sharedMesh = mesh;
            visual.AddComponent<MeshRenderer>().sharedMaterial = material;
            var box = visual.AddComponent<BoxCollider>();
            box.center = mesh.bounds.center;
            box.size = mesh.bounds.size;

            var socketsRoot = new GameObject("Sockets");
            socketsRoot.transform.SetParent(root.transform, false);
            var sockets = new List<SnapSocket>();
            foreach (PartLayout child in all.Where(p => p.parent == part.id))
            {
                var go = new GameObject("Socket_To_" + child.id);
                go.transform.SetParent(socketsRoot.transform, false);
                go.transform.localPosition = child.Position - part.Position;
                var socket = go.AddComponent<SnapSocket>();
                socket.acceptedPartId = child.id;
                sockets.Add(socket);
            }
            assemblyPart.sockets = sockets.ToArray();

            return PrefabUtility.SaveAsPrefabAsset(root, PartsFolder + "/Part_" + part.id + ".prefab");
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(preview);
        }
    }

    // Parts are nested under the part they require, which is what the step generator reads. layout.json
    // lists every parent before its children.
    static void BuildAssembly(PartLayout[] parts, Dictionary<string, PartLayout> byId, Dictionary<string, GameObject> prefabs)
    {
        Scene preview = EditorSceneManager.NewPreviewScene();
        try
        {
            var root = new GameObject("Gruzik_Assembled");
            SceneManager.MoveGameObjectToScene(root, preview);
            var instances = new Dictionary<string, Transform>();
            foreach (PartLayout part in parts)
            {
                var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[part.id], preview);
                instance.name = part.id;
                bool isRoot = string.IsNullOrEmpty(part.parent);
                instance.transform.SetParent(isRoot ? root.transform : instances[part.parent], false);
                instance.transform.localPosition = isRoot ? part.Position : part.Position - byId[part.parent].Position;
                instances[part.id] = instance.transform;
            }
            PrefabUtility.SaveAsPrefabAsset(root, AssemblyPath);
        }
        finally
        {
            EditorSceneManager.ClosePreviewScene(preview);
        }
    }
}
