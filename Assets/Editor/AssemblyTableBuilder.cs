using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

// Builds the assembly scene: the aligned assembly table, the bin with one prefab of every part (servos
// included), the station that starts an assembly, the first person player, the room and the UI.
// Idempotent: every generated root is removed and rebuilt. The reference arm and the parts bin prefabs
// are only added to, never replaced.
public static class AssemblyTableBuilder
{
    public const string ScenePath = "Assets/Scenes/RobotTest.unity";
    public const string PartsTableName = "PartsBinTable";
    public const string BinName = "PartsBin";
    public const string ReferenceArmName = "SO101_Assembled";
    public const string TableName = "AssemblyTable";
    public const string SystemName = "AssemblySystem";
    public const string GhostName = "AssemblyGhost";
    public const string UiName = "AssemblyUI";
    public const string EventSystemName = "EventSystem";
    public const string PlayerName = "Player";
    public const string RoomName = "Room";
    public const string SkeletonPrefabPath = "Assets/Robot/SO101/Prefabs/Assembly/SO101_AssemblySkeleton.prefab";
    public const string CatalogPath = "Assets/Robot/SO101/Data/RobotAssemblyCatalog.asset";
    public const string PartsFolder = "Assets/Robot/SO101/Prefabs/Parts";

    const string PartLayerName = "Part";
    const string SocketLayerName = "Socket";

    const float TableTopY = 0.74f;
    const float TableTopThickness = 0.05f;
    const float TableWidth = 1.5f;
    const float TableDepth = 1.05f;
    const float TableHeight = TableTopY + TableTopThickness * 0.5f;

    [MenuItem("Tools/SO101/Build Assembly Table")]
    public static void BuildFromMenu()
    {
        Build();
        Debug.Log("[SO101] Assembly scene rebuilt: aligned table, bin with 17 parts, station, player, UI");
    }

    public static void Build()
    {
        AssemblySteps steps = AssemblyStepsGenerator.Generate();
        int partLayer = EnsureLayer(PartLayerName);
        int socketLayer = EnsureLayer(SocketLayerName);
        PreparePartPrefabs(partLayer, socketLayer);

        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != ScenePath)
        {
            scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        }

        RemoveRoot(TableName);
        RemoveStaleSkeletons();
        RemoveRoot(SystemName);
        RemoveRoot(GhostName);
        RemoveRoot(UiName);
        RemoveRoot(RoomName);
        RemoveRoot(WorkshopEnvironmentBuilder.VolumeName);
        RemoveRoot(PlayerName);

        Transform partsTable = FindRoot(PartsTableName);
        Transform bin = FindRoot(BinName);
        Transform referenceArm = FindRoot(ReferenceArmName);
        Transform groundPlane = FindRoot("Ground");
        if (partsTable == null || bin == null)
        {
            Debug.LogError("[SO101] RobotTest is missing the parts table or the parts bin.");
            return;
        }
        // The camera lives under the player, which was just removed, so rebuild it when it is gone.
        Camera cam = Camera.main;
        if (cam == null)
        {
            var cameraGo = new GameObject("Main Camera", typeof(Camera), typeof(AudioListener));
            cameraGo.tag = "MainCamera";
            cam = cameraGo.GetComponent<Camera>();
        }
        DisableColliders(referenceArm);
        AddTableCollider(partsTable);
        PopulateBin(bin, partsTable, referenceArm, partLayer);
        AddGroundCollider();

        WorkshopMaterialsBuilder.MaterialSet mats = WorkshopMaterialsBuilder.EnsureAll();
        Material ghostValid = mats.GhostValid;
        Material ghostInvalid = mats.GhostInvalid;

        float tableZ = BoundsOf(partsTable.Find("TableTop")).center.z;
        GameObject tableRoot = BuildTable(mats.WorkbenchOak, mats.MetalCharcoal, tableZ);
        WorkshopEnvironmentBuilder.BuildRoomAndProps(mats, partsTable, tableRoot.transform, referenceArm, groundPlane);
        WorkshopEnvironmentBuilder.ConfigureLightingAndPostProcessing(mats, cam);

        GameObject skeletonPrefab = BuildSkeletonPrefab(steps, socketLayer);
        AssemblyCatalog catalog = BuildCatalog(steps, skeletonPrefab);
        GameObject ghostRoot = BuildGhost(ghostValid);

        var system = new GameObject(SystemName);
        var controller = system.AddComponent<AssemblyController>();
        controller.steps = null;
        controller.liveRoot = null;
        controller.binRoot = bin;
        controller.ghost = ghostRoot.transform;
        controller.ghostMesh = ghostRoot.transform.Find("Mesh");
        controller.ghostRenderer = ghostRoot.GetComponentInChildren<MeshRenderer>();
        controller.ghostValid = ghostValid;
        controller.ghostInvalid = ghostInvalid;
        controller.snapDistance = 0.03f;
        controller.snapAngle = 25f;
        controller.assist = false;
        controller.guided = true;

        GameObject player = BuildPlayer(cam, partLayer, controller);

        Transform spawnPoint = tableRoot.transform.Find("SpawnPoint");
        var firstPerson = player.GetComponent<FirstPersonController>();
        var interactor = player.GetComponent<PartInteractor>();
        var station = tableRoot.AddComponent<AssemblyStation>();
        station.catalog = catalog;
        station.controller = controller;
        station.player = firstPerson;
        station.spawnPoint = spawnPoint;
        station.interactDistance = 3f;

        EnsureEventSystem();
        station.ui = WorkshopUIBuilder.BuildUI(controller, station, firstPerson, interactor, cam);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
    }

    #region Layers and prefabs

    static int EnsureLayer(string name)
    {
        Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
        if (assets == null || assets.Length == 0) throw new System.Exception("TagManager.asset not found");
        var tagManager = new SerializedObject(assets[0]);
        SerializedProperty layers = tagManager.FindProperty("layers");
        for (int i = 0; i < layers.arraySize; i++)
        {
            if (layers.GetArrayElementAtIndex(i).stringValue == name) return i;
        }
        for (int i = 8; i < layers.arraySize; i++)
        {
            SerializedProperty slot = layers.GetArrayElementAtIndex(i);
            if (!string.IsNullOrEmpty(slot.stringValue)) continue;
            slot.stringValue = name;
            tagManager.ApplyModifiedProperties();
            AssetDatabase.SaveAssets();
            return i;
        }
        throw new System.Exception("No free layer slot for " + name);
    }

    // Adds the pick collider to every part visual, servos included, and puts visuals and sockets on their
    // layers. Runs on the prefabs so every bin copy and every spawned skeleton stays consistent.
    static void PreparePartPrefabs(int partLayer, int socketLayer)
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { PartsFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            GameObject contents = PrefabUtility.LoadPrefabContents(path);
            try
            {
                Transform visual = contents.transform.Find("Visual");
                if (visual != null)
                {
                    visual.gameObject.layer = partLayer;
                    MeshFilter filter = visual.GetComponent<MeshFilter>();
                    if (filter != null && filter.sharedMesh != null)
                    {
                        Bounds bounds = filter.sharedMesh.bounds;
                        BoxCollider box = visual.GetComponent<BoxCollider>();
                        if (box == null) box = visual.gameObject.AddComponent<BoxCollider>();
                        box.center = bounds.center;
                        box.size = bounds.size;
                        box.isTrigger = false;
                    }
                    foreach (Collider collider in visual.GetComponents<Collider>())
                    {
                        if (!(collider is BoxCollider)) Object.DestroyImmediate(collider);
                    }
                }
                Transform sockets = contents.transform.Find("Sockets");
                if (sockets != null)
                {
                    foreach (Transform socket in sockets) socket.gameObject.layer = socketLayer;
                }
                PrefabUtility.SaveAsPrefabAsset(contents, path);
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(contents);
            }
        }
    }

    #endregion

    #region Parts bin

    // The bin holds one prefab instance of every part, servos included, so the player picks every piece by
    // hand. Missing instances are created, then all of them are laid out on the table cleanly at their
    // assembled tilt plus a varied 15-degree-multiple horizontal yaw so picking keeps the exact table
    // rotation and Q / E cleanly aligns every piece to its socket.
    static void PopulateBin(Transform bin, Transform partsTable, Transform referenceArm, int partLayer)
    {
        var assembledRotById = new Dictionary<string, Quaternion>();
        if (referenceArm != null)
        {
            Quaternion savedRefRot = referenceArm.rotation;
            referenceArm.rotation = Quaternion.identity;
            foreach (AssemblyPart refPart in referenceArm.GetComponentsInChildren<AssemblyPart>(true))
            {
                if (!string.IsNullOrEmpty(refPart.partId))
                    assembledRotById[refPart.partId] = refPart.transform.rotation;
            }
            referenceArm.rotation = savedRefRot;
        }

        var items = new Dictionary<string, Transform>();
        foreach (Transform child in bin)
        {
            AssemblyPart part = child.GetComponent<AssemblyPart>();
            if (part != null && !string.IsNullOrEmpty(part.partId)) items[part.partId] = child;
        }

        var prefabPaths = new List<string>();
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { PartsFolder }))
            prefabPaths.Add(AssetDatabase.GUIDToAssetPath(guid));
        prefabPaths.Sort();

        foreach (string path in prefabPaths)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null) continue;
            AssemblyPart prefabPart = prefab.GetComponent<AssemblyPart>();
            if (prefabPart == null || items.ContainsKey(prefabPart.partId)) continue;
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
            instance.name = "Bin_" + prefabPart.partId;
            instance.transform.SetParent(bin, true);
            items[prefabPart.partId] = instance.transform;
        }

        Bounds top = BoundsOf(partsTable.Find("TableTop"));
        var ids = new List<string>(items.Keys);
        ids.Sort();
        // Deterministic varied table yaw offsets (all clean multiples of 15 deg so Q/E reaches exact 0 deg).
        int[] tableYawOffsets = { 0, 45, -60, 90, -30, 120, -90, 60, 150, -45, 75, -120, 30, -75, 105, -150, 180 };
        const int columns = 6;
        for (int i = 0; i < ids.Count; i++)
        {
            string id = ids[i];
            Transform item = items[id];
            float cellX = top.center.x - 1.15f + (i % columns) * 0.46f;
            float cellZ = top.center.z - 0.34f + (i / columns) * 0.34f;
            item.position = Vector3.zero;
            Quaternion assembledRot = assembledRotById.TryGetValue(id, out Quaternion r) ? r : Quaternion.identity;
            float yawOffset = tableYawOffsets[i % tableYawOffsets.Length];
            item.rotation = Quaternion.AngleAxis(yawOffset, Vector3.up) * assembledRot;
            Bounds bounds = BoundsOf(item);
            item.position = new Vector3(cellX - bounds.center.x, top.max.y - bounds.min.y, cellZ - bounds.center.z);
            foreach (Collider collider in item.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = true;
                collider.gameObject.layer = partLayer;
            }
        }
    }

    #endregion

    #region Scene objects

    static GameObject BuildTable(Material topMaterial, Material legMaterial, float centerZ)
    {
        var root = new GameObject(TableName);
        // Aligned with the parts table: same Z centre, same top height, just to the right of it.
        root.transform.position = new Vector3(2.30f, 0f, centerZ);

        GameObject top = GameObject.CreatePrimitive(PrimitiveType.Cube);
        top.name = "TableTop";
        top.transform.SetParent(root.transform, false);
        top.transform.localScale = new Vector3(TableWidth, TableTopThickness, TableDepth);
        top.transform.localPosition = new Vector3(0f, TableTopY, 0f);
        top.GetComponent<MeshRenderer>().sharedMaterial = topMaterial;
        Object.DestroyImmediate(top.GetComponent<Collider>());

        for (int i = 0; i < 4; i++)
        {
            GameObject leg = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leg.name = "Leg";
            leg.transform.SetParent(root.transform, false);
            leg.transform.localScale = new Vector3(0.06f, TableTopY, 0.06f);
            float x = i < 2 ? -TableWidth * 0.45f : TableWidth * 0.45f;
            float z = i % 2 == 0 ? -TableDepth * 0.42f : TableDepth * 0.42f;
            leg.transform.localPosition = new Vector3(x, TableTopY * 0.5f, z);
            leg.GetComponent<MeshRenderer>().sharedMaterial = legMaterial;
            Object.DestroyImmediate(leg.GetComponent<Collider>());
        }

        // Spawn point sits on the table top; the skeleton root is the arm base frame, which reaches 16 mm
        // below itself, so lift it by that much.
        var spawn = new GameObject("SpawnPoint");
        spawn.transform.SetParent(root.transform, false);
        spawn.transform.localPosition = new Vector3(0f, TableHeight + 0.016f, 0f);
        AddTableCollider(root.transform);
        return root;
    }

    // The skeleton prefab: the full node hierarchy of SO101_Assembled with every part visual removed, so a
    // placed part only has to copy its visual in. Generated as a prefab so several robots (and several
    // sessions) can exist later without editing the scene.
    static GameObject BuildSkeletonPrefab(AssemblySteps steps, int socketLayer)
    {
        var source = AssetDatabase.LoadAssetAtPath<GameObject>(AssemblyStepsGenerator.AssemblyPrefabPath);
        if (source == null)
        {
            Debug.LogError("[SO101] Missing " + AssemblyStepsGenerator.AssemblyPrefabPath);
            return null;
        }
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(source);
        PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        instance.name = "SO101_AssemblySkeleton";
        instance.transform.position = Vector3.zero;
        instance.transform.rotation = Quaternion.identity;

        var toDestroy = new List<GameObject>();
        foreach (Transform transform in instance.GetComponentsInChildren<Transform>(true))
        {
            if (transform.name == "Visual") toDestroy.Add(transform.gameObject);
        }
        foreach (GameObject go in toDestroy) Object.DestroyImmediate(go);
        DisableColliders(instance.transform);
        EnsureSockets(instance, steps, socketLayer);
        foreach (SnapSocket socket in instance.GetComponentsInChildren<SnapSocket>(true))
            socket.gameObject.layer = socketLayer;

        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(instance, SkeletonPrefabPath);
        Object.DestroyImmediate(instance);
        return prefab;
    }

    // Every part snaps through a socket, so make sure each step has one. Most come from the prefab, but the
    // root part and the moving jaw do not: their parent frames (the live root and the fixed jaw frame) have
    // no Sockets child. The socket pose is the part target pose inside its parent node.
    static void EnsureSockets(GameObject liveRoot, AssemblySteps steps, int socketLayer)
    {
        foreach (AssemblyStepDef step in steps.steps)
        {
            Transform parentNode = string.IsNullOrEmpty(step.parentNodePath)
                ? liveRoot.transform
                : liveRoot.transform.Find(step.parentNodePath);
            if (parentNode == null)
            {
                Debug.LogError("[SO101] No parent node at " + step.parentNodePath + " for " + step.partId);
                continue;
            }
            Transform socketsRoot = parentNode.Find("Sockets");
            if (socketsRoot == null)
            {
                var socketsGo = new GameObject("Sockets");
                socketsGo.layer = socketLayer;
                socketsGo.transform.SetParent(parentNode, false);
                socketsRoot = socketsGo.transform;
            }
            string socketName = "Socket_To_" + step.partId;
            if (socketsRoot.Find(socketName) != null) continue;
            var socketGo = new GameObject(socketName);
            socketGo.layer = socketLayer;
            socketGo.transform.SetParent(socketsRoot, false);
            socketGo.transform.localPosition = step.targetLocalPosition;
            socketGo.transform.localRotation = step.targetLocalRotation;
            SnapSocket socket = socketGo.AddComponent<SnapSocket>();
            socket.acceptedPartId = step.partId;
            socket.snapDistance = 0.03f;
            socket.snapAngle = 25f;
        }
    }

    static AssemblyCatalog BuildCatalog(AssemblySteps steps, GameObject skeletonPrefab)
    {
        var catalog = AssetDatabase.LoadAssetAtPath<AssemblyCatalog>(CatalogPath);
        if (catalog == null)
        {
            catalog = ScriptableObject.CreateInstance<AssemblyCatalog>();
            AssetDatabase.CreateAsset(catalog, CatalogPath);
        }
        catalog.robots = new[]
        {
            new RobotAssemblyEntry
            {
                displayName = "SO-101 Follower",
                description = "11 printed parts and 6 servos",
                steps = steps,
                skeletonPrefab = skeletonPrefab
            }
        };
        EditorUtility.SetDirty(catalog);
        AssetDatabase.SaveAssets();
        return catalog;
    }

    static GameObject BuildGhost(Material ghostValid)
    {
        var root = new GameObject(GhostName);
        var mesh = new GameObject("Mesh");
        mesh.transform.SetParent(root.transform, false);
        mesh.AddComponent<MeshFilter>();
        var renderer = mesh.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = ghostValid;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        root.SetActive(false);
        return root;
    }

    static GameObject BuildPlayer(Camera cam, int partLayer, AssemblyController controller)
    {
        var player = new GameObject(PlayerName);
        player.transform.position = new Vector3(0.75f, 0.05f, -1.65f);
        player.transform.rotation = Quaternion.identity;
        var body = player.AddComponent<CharacterController>();
        body.height = 1.48f;
        body.radius = 0.24f;
        body.center = new Vector3(0f, 0.74f, 0f);
        body.slopeLimit = 50f;
        body.stepOffset = 0.3f;

        cam.transform.SetParent(player.transform, false);
        cam.transform.localPosition = new Vector3(0f, 1.34f, 0f);
        cam.transform.localRotation = Quaternion.identity;
        cam.fieldOfView = 62f;
        cam.nearClipPlane = 0.02f;
        cam.farClipPlane = 80f;

        var firstPerson = player.AddComponent<FirstPersonController>();
        firstPerson.cam = cam;
        var interactor = player.AddComponent<PartInteractor>();
        interactor.controller = controller;
        interactor.cam = cam;
        interactor.player = firstPerson;
        interactor.partMask = 1 << partLayer;
        return player;
    }

    static void AddGroundCollider()
    {
        Transform ground = FindRoot("Ground");
        if (ground == null) return;
        if (ground.GetComponent<Collider>() != null) return;
        ground.gameObject.AddComponent<MeshCollider>();
    }

    // One collider for the whole table volume, so the player cannot walk through it or get stuck under it.
    static void AddTableCollider(Transform table)
    {
        if (table.GetComponent<BoxCollider>() != null) return;
        Transform top = table.Find("TableTop");
        if (top == null) return;
        Bounds bounds = BoundsOf(top);
        float maxY = Mathf.Max(bounds.max.y, 0.1f);
        var box = table.gameObject.AddComponent<BoxCollider>();
        Vector3 worldCenter = new Vector3(bounds.center.x, maxY * 0.5f, bounds.center.z);
        box.center = table.InverseTransformPoint(worldCenter);
        box.size = new Vector3(bounds.size.x, maxY, bounds.size.z);
    }

    #endregion

    #region UI

    static void EnsureEventSystem()
    {
#if ENABLE_INPUT_SYSTEM
        if (FindRoot(EventSystemName) == null)
        {
            var events = new GameObject(EventSystemName, typeof(EventSystem), typeof(InputSystemUIInputModule));
            var module = events.GetComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
        }
#endif
    }

    #endregion

    #region Helpers

    static Bounds BoundsOf(Transform root)
    {
        if (root == null) return new Bounds(Vector3.zero, Vector3.one);
        Bounds bounds = new Bounds(root.position, Vector3.zero);
        bool first = true;
        foreach (Renderer renderer in root.GetComponentsInChildren<Renderer>(false))
        {
            if (first) { bounds = renderer.bounds; first = false; }
            else bounds.Encapsulate(renderer.bounds);
        }
        return bounds;
    }

    static Transform FindRoot(string name)
    {
        Scene scene = SceneManager.GetActiveScene();
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == name) return root.transform;
        }
        return null;
    }

    // A session left over from an earlier test run spawns a root named "<robot>_Assembly". Remove any that
    // are not inside the table, so rebuilding always starts clean.
    static void RemoveStaleSkeletons()
    {
        Scene scene = SceneManager.GetActiveScene();
        var remove = new List<GameObject>();
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name.EndsWith("_Assembly")) remove.Add(root);
        }
        foreach (GameObject go in remove) Object.DestroyImmediate(go);
    }

    static void RemoveRoot(string name)
    {
        Scene scene = SceneManager.GetActiveScene();
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.name == name) Object.DestroyImmediate(root);
        }
    }

    static void DisableColliders(Transform root)
    {
        if (root == null) return;
        foreach (Collider collider in root.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
    }

    #endregion
}
