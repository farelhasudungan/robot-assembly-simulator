using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Builds the GRUZIK2.0 line follower from the OBJ files and layout.json written by
// Tools/convert_gruzik_step.py, and adds it to the game: its prefabs, steps, skeleton, catalog entry and
// parts in the shared bin. The rest of the scene is left as it is. Safe to run repeatedly.
public static class GruzikBuilder
{
    const string Root = "Assets/Robot/Gruzik";
    const string LayoutPath = Root + "/Data/layout.json";
    const string TexturePath = Root + "/Textures/GruzikPalette.png";
    const string MaterialPath = Root + "/Materials/GruzikPalette.mat";
    const string PartsFolder = Root + "/Prefabs/Parts";
    const string AssemblyPath = Root + "/Prefabs/Gruzik_Assembled.prefab";
    const string SkeletonPath = Root + "/Prefabs/Gruzik_AssemblySkeleton.prefab";
    const string StepsPath = Root + "/Data/GruzikSteps.asset";
    const string RobotName = "Line Follower";
    // The arm's spawn point is lifted 16 mm for its base. This model's origin is already its lowest point.
    const float SpawnHeightOffset = -0.016f;
    // Thin parts such as the rails get a thicker pick box, so the crosshair can hit them.
    const float MinPickSize = 0.025f;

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

    [MenuItem("Tools/Gruzik/Add To Game")]
    public static void AddToGame()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogError("[Gruzik] Stop Play Mode first.");
            return;
        }
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != AssemblyTableBuilder.ScenePath)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            scene = EditorSceneManager.OpenScene(AssemblyTableBuilder.ScenePath, OpenSceneMode.Single);
        }
        Transform bin = FindRoot(scene, AssemblyTableBuilder.BinName);
        Transform table = FindRoot(scene, AssemblyTableBuilder.PartsTableName);
        var catalog = AssetDatabase.LoadAssetAtPath<AssemblyCatalog>(AssemblyTableBuilder.CatalogPath);
        if (bin == null || table == null || table.Find("TableTop") == null || catalog == null)
        {
            Debug.LogError("[Gruzik] The scene needs the parts bin, parts table and robot catalog.");
            return;
        }

        Dictionary<string, GameObject> prefabs = BuildPrefabs();
        if (prefabs == null) return;
        AssemblySteps steps = AssemblyStepsGenerator.Generate(AssemblyPath, StepsPath);
        GameObject skeleton = AssemblyTableBuilder.BuildSkeletonPrefab(AssemblyPath, SkeletonPath, steps,
            LayerMask.NameToLayer("Socket"));

        AssemblyTableBuilder.RegisterRobot(catalog, new RobotAssemblyEntry
        {
            displayName = RobotName,
            description = "Sensors read the line, the board decides, the motors steer",
            steps = steps,
            skeletonPrefab = skeleton,
            spawnHeightOffset = SpawnHeightOffset,
            guideBook = AssetDatabase.LoadAssetAtPath<AssemblyGuideBook>("Assets/Robot/Gruzik/Data/GruzikGuideBook.asset")
        });

        FillBin(bin, table.Find("TableTop").GetComponent<Renderer>().bounds, prefabs);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[Gruzik] " + RobotName + " added to the catalog with " + steps.steps.Length + " parts.");
    }

    // Puts any missing part on the parts table. Parts already in the bin are not moved. New ones stay inactive until the line follower is chosen, because
    // they share the table with the arm's parts.
    static void FillBin(Transform bin, Bounds top, Dictionary<string, GameObject> prefabs)
    {
        var present = new HashSet<string>(bin.Cast<Transform>()
            .Select(child => child.GetComponent<AssemblyPart>())
            .Where(part => part != null)
            .Select(part => part.partId));

        // Multiples of 15 degrees, so Q / E can always turn a part back to its socket.
        int[] yaw = { 0, 90, -45, 60, -60, 30, -30, 45, -90, 90 };
        const int columns = 5;
        int index = 0;
        foreach (KeyValuePair<string, GameObject> pair in prefabs)
        {
            if (present.Contains(pair.Key))
            {
                index++;
                continue;
            }
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(pair.Value, bin.gameObject.scene);
            instance.name = "Bin_" + pair.Key;
            Transform item = instance.transform;
            item.SetParent(bin, true);
            item.position = Vector3.zero;
            item.rotation = Quaternion.AngleAxis(yaw[index % yaw.Length], Vector3.up);
            Bounds bounds = instance.GetComponentInChildren<Renderer>().bounds;
            float x = top.center.x + (index % columns - (columns - 1) * 0.5f) * 0.5f;
            float z = top.center.z + (index / columns == 0 ? -0.24f : 0.24f);
            item.position = new Vector3(x - bounds.center.x, top.max.y - bounds.min.y, z - bounds.center.z);
            instance.SetActive(false);
            index++;
        }
    }

    static Transform FindRoot(Scene scene, string name)
    {
        GameObject found = scene.GetRootGameObjects().FirstOrDefault(go => go.name == name);
        return found != null ? found.transform : null;
    }

    static Dictionary<string, GameObject> BuildPrefabs()
    {
        AssetDatabase.Refresh();
        if (!File.Exists(LayoutPath))
        {
            Debug.LogError("[Gruzik] Missing " + LayoutPath + ". Run Tools/convert_gruzik_step.py first.");
            return null;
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
        return prefabs;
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
        // Saved at once: the model reimports that follow would otherwise drop the texture reference.
        AssetDatabase.SaveAssetIfDirty(material);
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
            box.size = Vector3.Max(mesh.bounds.size, Vector3.one * MinPickSize);

            var socketsRoot = new GameObject("Sockets");
            socketsRoot.transform.SetParent(root.transform, false);
            var sockets = new List<SnapSocket>();
            foreach (PartLayout child in all.Where(p => p.parent == part.id))
            {
                var go = new GameObject("Socket_To_" + child.id);
                go.transform.SetParent(socketsRoot.transform, false);
                go.transform.localPosition = child.Position - part.Position;
                int socketLayer = LayerMask.NameToLayer("Socket");
                if (socketLayer >= 0) go.layer = socketLayer;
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
