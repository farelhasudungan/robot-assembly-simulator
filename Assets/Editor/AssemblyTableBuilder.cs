using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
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
    const string GhostValidPath = "Assets/Robot/SO101/Materials/GhostValid.mat";
    const string GhostInvalidPath = "Assets/Robot/SO101/Materials/GhostInvalid.mat";
    const string GroundMaterialPath = "Assets/Robot/SO101/Materials/Ground.mat";

    const float TableTopY = 0.74f;
    const float TableTopThickness = 0.05f;
    const float TableWidth = 1.5f;
    const float TableDepth = 1.05f;
    const float TableHeight = TableTopY + TableTopThickness * 0.5f;

    static Font uiFont;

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
        RemoveRoot(PlayerName);

        Transform partsTable = FindRoot(PartsTableName);
        Transform bin = FindRoot(BinName);
        Transform referenceArm = FindRoot(ReferenceArmName);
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
        PopulateBin(bin, partsTable, partLayer);
        AddGroundCollider();

        Material ground = AssetDatabase.LoadAssetAtPath<Material>(GroundMaterialPath);
        Material ghostValid = CreateGhostMaterial(GhostValidPath, new Color(0.30f, 0.95f, 0.45f, 0.30f));
        Material ghostInvalid = CreateGhostMaterial(GhostInvalidPath, new Color(1f, 0.30f, 0.25f, 0.30f));

        BuildRoom(ground);
        float tableZ = BoundsOf(partsTable.Find("TableTop")).center.z;
        GameObject tableRoot = BuildTable(ground, tableZ);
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
        var station = tableRoot.AddComponent<AssemblyStation>();
        station.catalog = catalog;
        station.controller = controller;
        station.player = player.GetComponent<FirstPersonController>();
        station.spawnPoint = spawnPoint;
        station.interactDistance = 3f;

        BuildUI(controller, station, catalog, tableRoot.transform);
        station.ui = Object.FindFirstObjectByType<AssemblyUI>();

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

    static Material CreateGhostMaterial(string path, Color color)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            material = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetOverrideTag("RenderType", "Transparent");
        material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetInt("_ZWrite", 0);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Smoothness", 0.2f);
        EditorUtility.SetDirty(material);
        AssetDatabase.SaveAssets();
        return material;
    }

    #endregion

    #region Parts bin

    // The bin holds one prefab instance of every part, servos included, so the player picks every piece by
    // hand. Missing instances are created, then all of them are laid out on the table again.
    static void PopulateBin(Transform bin, Transform partsTable, int partLayer)
    {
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
        const int columns = 6;
        for (int i = 0; i < ids.Count; i++)
        {
            Transform item = items[ids[i]];
            float cellX = top.center.x - 1.15f + (i % columns) * 0.46f;
            float cellZ = top.center.z - 0.34f + (i / columns) * 0.34f;
            item.position = Vector3.zero;
            item.rotation = Quaternion.identity;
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

    static GameObject BuildTable(Material ground, float centerZ)
    {
        var root = new GameObject(TableName);
        // Aligned with the parts table: same Z centre, same top height, just to the right of it.
        root.transform.position = new Vector3(2.30f, 0f, centerZ);

        GameObject top = GameObject.CreatePrimitive(PrimitiveType.Cube);
        top.name = "TableTop";
        top.transform.SetParent(root.transform, false);
        top.transform.localScale = new Vector3(TableWidth, TableTopThickness, TableDepth);
        top.transform.localPosition = new Vector3(0f, TableTopY, 0f);
        top.GetComponent<MeshRenderer>().sharedMaterial = ground;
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
            leg.GetComponent<MeshRenderer>().sharedMaterial = ground;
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
        player.transform.position = new Vector3(0.9f, 0.05f, -3.4f);
        player.transform.rotation = Quaternion.identity;
        var body = player.AddComponent<CharacterController>();
        body.height = 1.75f;
        body.radius = 0.25f;
        body.center = new Vector3(0f, 0.875f, 0f);
        body.slopeLimit = 50f;
        body.stepOffset = 0.3f;

        cam.transform.SetParent(player.transform, false);
        cam.transform.localPosition = new Vector3(0f, 1.62f, 0f);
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

    static void BuildRoom(Material ground)
    {
        var room = new GameObject(RoomName);
        const float minX = -6f, maxX = 7f, minZ = -6f, maxZ = 7f;
        const float height = 3f;
        float midX = (minX + maxX) * 0.5f;
        float midZ = (minZ + maxZ) * 0.5f;
        Wall(room.transform, "WallSouth", new Vector3(midX, height * 0.5f, minZ), new Vector3(maxX - minX, height, 0.2f), ground);
        Wall(room.transform, "WallNorth", new Vector3(midX, height * 0.5f, maxZ), new Vector3(maxX - minX, height, 0.2f), ground);
        Wall(room.transform, "WallWest", new Vector3(minX, height * 0.5f, midZ), new Vector3(0.2f, height, maxZ - minZ), ground);
        Wall(room.transform, "WallEast", new Vector3(maxX, height * 0.5f, midZ), new Vector3(0.2f, height, maxZ - minZ), ground);
    }

    static void Wall(Transform parent, string name, Vector3 position, Vector3 size, Material material)
    {
        GameObject wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
        wall.name = name;
        wall.transform.SetParent(parent, false);
        wall.transform.position = position;
        wall.transform.localScale = size;
        if (material != null) wall.GetComponent<MeshRenderer>().sharedMaterial = material;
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

    static void BuildUI(AssemblyController controller, AssemblyStation station, AssemblyCatalog catalog, Transform table)
    {
        uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        if (uiFont == null) Debug.LogWarning("[SO101] Builtin UI font not found.");

        var canvasGo = new GameObject(UiName, typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.layer = 5;
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600f, 900f);
        scaler.matchWidthOrHeight = 0.5f;

#if ENABLE_INPUT_SYSTEM
        if (FindRoot(EventSystemName) == null)
        {
            var events = new GameObject(EventSystemName, typeof(EventSystem), typeof(InputSystemUIInputModule));
            var module = events.GetComponent<InputSystemUIInputModule>();
            module.AssignDefaultActions();
        }
#endif

        var ui = canvasGo.AddComponent<AssemblyUI>();
        ui.controller = controller;
        ui.station = station;
        ui.highlightMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Robot/SO101/Materials/Highlight.mat");

        // Crosshair first so every panel draws over it.
        RectTransform crosshair = NewRect("Crosshair", canvasGo.transform);
        SetCentered(crosshair, 6f, 6f);
        var crosshairImage = crosshair.gameObject.AddComponent<Image>();
        crosshairImage.color = new Color(1f, 1f, 1f, 0.75f);
        crosshairImage.raycastTarget = false;

        // Bottom prompt, shown when the player stands at the station.
        RectTransform promptPanel = NewRect("PromptPanel", canvasGo.transform);
        promptPanel.anchorMin = new Vector2(0.5f, 0f);
        promptPanel.anchorMax = new Vector2(0.5f, 0f);
        promptPanel.pivot = new Vector2(0.5f, 0f);
        promptPanel.anchoredPosition = new Vector2(0f, 120f);
        promptPanel.sizeDelta = new Vector2(460f, 42f);
        var promptBackground = promptPanel.gameObject.AddComponent<Image>();
        promptBackground.color = new Color(0.05f, 0.06f, 0.08f, 0.85f);
        ui.promptPanel = promptPanel.gameObject;
        ui.promptText = MakeText(promptPanel, "Prompt", "Press F to start an assembly", 17, Color.white, 0f, 0f, 460f, 42f);
        ui.promptText.alignment = TextAnchor.MiddleCenter;
        promptPanel.gameObject.SetActive(false);

        // Assembly panel, hidden until a session starts.
        RectTransform panel = Panel("ChecklistPanel", canvasGo.transform, 16f, -16f, 420f, 760f, new Color(0.07f, 0.08f, 0.10f, 0.90f));
        ui.assemblyPanel = panel.gameObject;
        MakeText(panel, "Title", "SO-101 ASSEMBLY", 19, Color.white, 16f, -12f, 388f, 26f);
        ui.progressText = MakeText(panel, "Progress", "0 / 17", 16, new Color(1f, 0.87f, 0.35f), 16f, -40f, 388f, 22f);

        var stepTexts = new List<Text>();
        AssemblyStepDef[] steps = controller.steps != null ? controller.steps.steps : new AssemblyStepDef[0];
        if (steps.Length == 0)
        {
            // The steps asset is known through the catalog, so use it for the row count.
            var entry = catalog != null ? catalog.Get(0) : null;
            if (entry != null && entry.steps != null) steps = entry.steps.steps;
        }
        for (int i = 0; i < steps.Length; i++)
        {
            stepTexts.Add(MakeText(panel, "Step" + i, "[ ] " + steps[i].displayName, 14,
                new Color(0.70f, 0.72f, 0.76f), 16f, -68f - i * 25f, 388f, 24f));
        }
        ui.stepTexts = stepTexts.ToArray();

        ui.messageText = MakeText(panel, "Message", string.Empty, 15, new Color(1f, 0.78f, 0.35f), 16f, -504f, 388f, 40f);

        ui.hintButton = MakeButton(panel, "HintButton", "Hint", 16f, -550f, 124f, 34f);
        ui.undoButton = MakeButton(panel, "UndoButton", "Undo", 148f, -550f, 124f, 34f);
        ui.resetButton = MakeButton(panel, "ResetButton", "Reset", 280f, -550f, 124f, 34f);

        ui.assistToggle = MakeToggle(panel, "AssistToggle", "Assist", 16f, -598f, 130f, 24f);
        ui.guidedToggle = MakeToggle(panel, "GuidedToggle", "Guided", 160f, -598f, 130f, 24f);

        MakeText(panel, "CheatSheet",
            "WASD: walk, Shift: run, mouse: look\nLeft mouse: pick up, carry and place\nQ / E: rotate held part 15 deg\nF: start or change the assembly\nTab: free the cursor for this UI\nWheel / 1 / 2: (UI) zoom and focus\nCtrl+Z: undo last part",
            12, new Color(0.62f, 0.65f, 0.70f), 16f, -632f, 388f, 110f);
        panel.gameObject.SetActive(false);

        // Test mode panel.
        RectTransform joints = Panel("JointPanel", canvasGo.transform, -16f, -16f, 380f, 430f, new Color(0.07f, 0.08f, 0.10f, 0.90f));
        joints.anchorMin = new Vector2(1f, 1f);
        joints.anchorMax = new Vector2(1f, 1f);
        joints.pivot = new Vector2(1f, 1f);
        ui.jointPanel = joints.gameObject;
        ui.completeText = MakeText(joints, "Complete", "Assembly complete", 17, new Color(0.45f, 0.92f, 0.55f), 16f, -12f, 348f, 26f);
        var sliders = new List<Slider>();
        var values = new List<Text>();
        for (int i = 0; i < AssemblyUI.JointNames.Length; i++)
        {
            float y = -48f - i * 54f;
            MakeText(joints, "JointLabel" + i, PrettyJointName(AssemblyUI.JointNames[i]), 14, Color.white, 16f, y, 124f, 24f);
            values.Add(MakeText(joints, "JointValue" + i, "0 deg", 14, new Color(0.85f, 0.88f, 0.92f), 296f, y, 68f, 24f));
            sliders.Add(MakeSlider(joints, "JointSlider" + i, 140f, y - 4f, 150f));
        }
        ui.jointSliders = sliders.ToArray();
        ui.jointValueTexts = values.ToArray();
        ui.zeroPoseButton = MakeButton(joints, "ZeroPoseButton", "Zero pose", 16f, -376f, 150f, 34f);
        joints.gameObject.SetActive(false);

        // Start panel, opened by the station. Drawn last so it is on top.
        RectTransform start = Panel("StartPanel", canvasGo.transform, 0f, 0f, 560f, 360f, new Color(0.07f, 0.08f, 0.10f, 0.96f));
        start.anchorMin = new Vector2(0.5f, 0.5f);
        start.anchorMax = new Vector2(0.5f, 0.5f);
        start.pivot = new Vector2(0.5f, 0.5f);
        start.anchoredPosition = Vector2.zero;
        ui.startPanel = start.gameObject;
        ui.startTitle = MakeText(start, "Title", "Start an assembly", 20, Color.white, 20f, -16f, 520f, 28f);
        MakeText(start, "Hint", "Choose the robot to assemble on this table.", 14, new Color(0.70f, 0.72f, 0.76f), 20f, -48f, 520f, 22f);
        RectTransform list = NewRect("RobotList", start);
        list.anchorMin = new Vector2(0f, 1f);
        list.anchorMax = new Vector2(1f, 1f);
        list.pivot = new Vector2(0.5f, 1f);
        list.anchoredPosition = new Vector2(0f, -78f);
        list.sizeDelta = new Vector2(-40f, 200f);
        ui.robotList = list;
        ui.cancelButton = MakeButton(start, "CancelButton", "Cancel", 20f, -300f, 150f, 38f);
        ui.stopButton = MakeButton(start, "StopButton", "Clear assembly", 390f, -300f, 150f, 38f);
        start.gameObject.SetActive(false);
    }

    static string PrettyJointName(string jointName)
    {
        switch (jointName)
        {
            case "shoulder_pan": return "Shoulder pan";
            case "shoulder_lift": return "Shoulder lift";
            case "elbow_flex": return "Elbow";
            case "wrist_flex": return "Wrist";
            case "wrist_roll": return "Wrist roll";
            case "gripper": return "Gripper";
            default: return jointName;
        }
    }

    static RectTransform Panel(string name, Transform parent, float x, float y, float width, float height, Color color)
    {
        RectTransform rt = NewRect(name, parent);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(width, height);
        var image = rt.gameObject.AddComponent<Image>();
        image.color = color;
        return rt;
    }

    static RectTransform NewRect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        var rt = go.GetComponent<RectTransform>();
        rt.SetParent(parent, false);
        rt.anchorMin = new Vector2(0f, 1f);
        rt.anchorMax = new Vector2(0f, 1f);
        rt.pivot = new Vector2(0f, 1f);
        return rt;
    }

    static void SetCentered(RectTransform rt, float width, float height)
    {
        rt.anchorMin = new Vector2(0.5f, 0.5f);
        rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.pivot = new Vector2(0.5f, 0.5f);
        rt.anchoredPosition = Vector2.zero;
        rt.sizeDelta = new Vector2(width, height);
    }

    static Text MakeText(Transform parent, string name, string content, int size, Color color,
        float x, float y, float width, float height)
    {
        RectTransform rt = NewRect(name, parent);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(width, height);
        var text = rt.gameObject.AddComponent<Text>();
        text.font = uiFont;
        text.fontSize = size;
        text.color = color;
        text.text = content;
        text.alignment = TextAnchor.UpperLeft;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.supportRichText = false;
        text.raycastTarget = false;
        return text;
    }

    static Button MakeButton(Transform parent, string name, string label, float x, float y, float width, float height)
    {
        RectTransform rt = NewRect(name, parent);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(width, height);
        var image = rt.gameObject.AddComponent<Image>();
        image.color = new Color(0.19f, 0.21f, 0.26f, 1f);
        var button = rt.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        ColorBlock colors = button.colors;
        colors.highlightedColor = new Color(0.32f, 0.36f, 0.44f, 1f);
        colors.pressedColor = new Color(0.50f, 0.55f, 0.65f, 1f);
        colors.disabledColor = new Color(0.15f, 0.16f, 0.19f, 0.6f);
        button.colors = colors;

        Text text = MakeText(rt, "Label", label, 15, Color.white, 0f, 0f, width, height);
        RectTransform textRect = text.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.pivot = new Vector2(0.5f, 0.5f);
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;
        text.alignment = TextAnchor.MiddleCenter;
        return button;
    }

    static Toggle MakeToggle(Transform parent, string name, string label, float x, float y, float width, float height)
    {
        RectTransform rt = NewRect(name, parent);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(width, height);
        var toggleImage = rt.gameObject.AddComponent<Image>();
        toggleImage.color = new Color(0f, 0f, 0f, 0f);
        var toggle = rt.gameObject.AddComponent<Toggle>();
        toggle.targetGraphic = toggleImage;

        RectTransform box = NewRect("Background", rt);
        box.anchorMin = new Vector2(0f, 0.5f);
        box.anchorMax = new Vector2(0f, 0.5f);
        box.pivot = new Vector2(0f, 0.5f);
        box.anchoredPosition = Vector2.zero;
        box.sizeDelta = new Vector2(20f, 20f);
        var background = box.gameObject.AddComponent<Image>();
        background.color = new Color(0.15f, 0.16f, 0.20f, 1f);

        RectTransform check = NewRect("Checkmark", box);
        check.anchorMin = new Vector2(0.5f, 0.5f);
        check.anchorMax = new Vector2(0.5f, 0.5f);
        check.pivot = new Vector2(0.5f, 0.5f);
        check.anchoredPosition = Vector2.zero;
        check.sizeDelta = new Vector2(14f, 14f);
        var checkImage = check.gameObject.AddComponent<Image>();
        checkImage.color = new Color(0.45f, 0.92f, 0.55f, 1f);

        toggle.graphic = checkImage;
        MakeText(rt, "Label", label, 15, Color.white, 26f, 0f, width - 26f, 22f).alignment = TextAnchor.MiddleLeft;
        return toggle;
    }

    static Slider MakeSlider(Transform parent, string name, float x, float y, float width)
    {
        RectTransform rt = NewRect(name, parent);
        rt.anchoredPosition = new Vector2(x, y);
        rt.sizeDelta = new Vector2(width, 18f);
        var slider = rt.gameObject.AddComponent<Slider>();

        RectTransform background = NewRect("Background", rt);
        background.anchorMin = new Vector2(0f, 0.5f);
        background.anchorMax = new Vector2(1f, 0.5f);
        background.pivot = new Vector2(0.5f, 0.5f);
        background.anchoredPosition = Vector2.zero;
        background.sizeDelta = new Vector2(0f, 6f);
        var backgroundImage = background.gameObject.AddComponent<Image>();
        backgroundImage.color = new Color(0.16f, 0.17f, 0.21f, 1f);

        RectTransform fillArea = NewRect("Fill Area", rt);
        fillArea.anchorMin = new Vector2(0f, 0.5f);
        fillArea.anchorMax = new Vector2(1f, 0.5f);
        fillArea.pivot = new Vector2(0.5f, 0.5f);
        fillArea.anchoredPosition = Vector2.zero;
        fillArea.sizeDelta = new Vector2(0f, 6f);

        RectTransform fill = NewRect("Fill", fillArea);
        fill.anchorMin = new Vector2(0f, 0f);
        fill.anchorMax = new Vector2(1f, 1f);
        fill.pivot = new Vector2(0f, 0.5f);
        fill.offsetMin = Vector2.zero;
        fill.offsetMax = Vector2.zero;
        var fillImage = fill.gameObject.AddComponent<Image>();
        fillImage.color = new Color(0.35f, 0.62f, 0.95f, 1f);

        RectTransform handleArea = NewRect("Handle Slide Area", rt);
        handleArea.anchorMin = new Vector2(0f, 0f);
        handleArea.anchorMax = new Vector2(1f, 1f);
        handleArea.pivot = new Vector2(0.5f, 0.5f);
        handleArea.offsetMin = Vector2.zero;
        handleArea.offsetMax = Vector2.zero;

        RectTransform handle = NewRect("Handle", handleArea);
        handle.anchorMin = new Vector2(0f, 0f);
        handle.anchorMax = new Vector2(0f, 1f);
        handle.pivot = new Vector2(0.5f, 0.5f);
        handle.anchoredPosition = Vector2.zero;
        handle.sizeDelta = new Vector2(12f, 0f);
        var handleImage = handle.gameObject.AddComponent<Image>();
        handleImage.color = new Color(0.88f, 0.90f, 0.94f, 1f);

        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handleImage;
        slider.direction = Slider.Direction.LeftToRight;
        slider.minValue = 0f;
        slider.maxValue = 1f;
        slider.value = 0f;
        return slider;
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
