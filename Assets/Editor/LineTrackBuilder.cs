using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Sets up the "Line Follower Track" object of the scene: one material per kept tile texture written by
// Tools/extract_track_tiles.py, 400 mm tiles on a 9 x 6 edit area, a white board under the area, a
// floating checkered flag above it, the in-game editor (F inside the area) and the line follower run,
// and a rounded loop when there are no tiles yet. Tiles that are already there are kept, except those of
// a type that is no longer offered; a track still on the old tile size is reset to the loop.
// Safe to run repeatedly.
public static class LineTrackBuilder
{
    const string TrackName = "Line Follower Track";
    const string MatName = "Mat";
    const string BoardName = "Track Board";
    const string TextureFolder = "Assets/Tiles/Textures";
    const string MaterialFolder = "Assets/Tiles/Materials";
    const string BoardMaterialPath = MaterialFolder + "/Track_Board.mat";
    const string FlagName = "Play Flag";
    const string FlagTexturePath = "Assets/Tiles/Icons/CheckeredFlag.png";
    const string FlagMaterialPath = MaterialFolder + "/Play_Flag.mat";
    const float FlagSize = 0.6f;
    const string RobotPrefabPath = "Assets/Robot/Gruzik/Prefabs/Gruzik_Assembled.prefab";

    // Twice the printed size, so the 35 cm wide line follower fits on a tile. The area keeps the 3.6 x
    // 2.4 m footprint of the earlier 18 x 12 grid of 200 mm tiles.
    const float TileSize = 0.4f;
    static readonly RectInt EditArea = new RectInt(-1, -4, 9, 6);

    const int Straight = 2;
    const int Curve = 3; // joins the left and near edges when not turned
    const int Blank = 11;
    const int Corner = 14; // a sharp 90 degree turn, joining the same edges as Curve

    // The only tile types the track offers.
    static readonly int[] TileTypes = { Straight, Curve, Blank, Corner };

    // Slightly off white and matte, like paper, so the sun does not wash the line out.
    static readonly Color PaperColor = new Color(0.86f, 0.85f, 0.82f);

    [MenuItem("Tools/Line Track/Build")]
    public static void Build()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogError("[LineTrack] Stop Play Mode first.");
            return;
        }
        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != AssemblyTableBuilder.ScenePath)
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            scene = EditorSceneManager.OpenScene(AssemblyTableBuilder.ScenePath, OpenSceneMode.Single);
        }
        GameObject target = GameObject.Find(TrackName);
        if (target == null)
        {
            Debug.LogError("[LineTrack] The scene has no \"" + TrackName + "\" object.");
            return;
        }

        Material[] materials = BuildMaterials();
        MoveSurfaceToChild(target);

        var track = target.GetComponent<LineTrack>();
        if (track == null) track = target.AddComponent<LineTrack>();
        track.SetTileAssets(Resources.GetBuiltinResource<Mesh>("Quad.fbx"), materials);

        int removed = 0;
        if (!Mathf.Approximately(track.TileSize, TileSize))
        {
            // The old layout doesn't map onto bigger cells, so start again from the loop.
            removed = RemoveTiles(track, true);
            track.SetGrid(TileSize, EditArea);
        }
        else
        {
            GrowEditAreaToTiles(track);
            removed = RemoveTiles(track, false);
        }
        if (target.GetComponentInChildren<LineTrackTile>() == null) AddLoop(track, track.EditArea);
        BuildBoard(track);
        BuildFlag(track);
        SetUpEditStation(track);

        EditorUtility.SetDirty(track);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[LineTrack] Track ready." + (removed > 0 ? " Removed " + removed + " tiles." : ""));
    }

    // The PDF's rounded square example, stretched around the edge of a rectangle of cells.
    static void AddLoop(LineTrack track, RectInt rect)
    {
        for (int z = rect.yMin; z < rect.yMax; z++)
        {
            for (int x = rect.xMin; x < rect.xMax; x++)
            {
                bool left = x == rect.xMin;
                bool side = left || x == rect.xMax - 1;
                bool top = z == rect.yMax - 1;
                bool end = top || z == rect.yMin;
                var cell = new Vector2Int(x, z);
                if (side && end) track.SetTile(cell, Curve, top ? (left ? 3 : 0) : (left ? 2 : 1));
                else if (end) track.SetTile(cell, Straight, 1);
                else if (side) track.SetTile(cell, Straight);
            }
        }
    }

    // The edit area always covers every placed tile, so that the player can reach all of them.
    static void GrowEditAreaToTiles(LineTrack track)
    {
        RectInt area = track.EditArea;
        foreach (LineTrackTile tile in track.GetComponentsInChildren<LineTrackTile>(true))
        {
            Vector2Int cell = track.CellAt(tile.transform.localPosition);
            area = Union(area, new RectInt(cell.x, cell.y, 1, 1));
        }
        track.EditArea = area;
    }

    static RectInt Union(RectInt a, RectInt b)
    {
        if (a.width <= 0 || a.height <= 0) return b;
        int xMin = Mathf.Min(a.xMin, b.xMin);
        int yMin = Mathf.Min(a.yMin, b.yMin);
        return new RectInt(xMin, yMin, Mathf.Max(a.xMax, b.xMax) - xMin, Mathf.Max(a.yMax, b.yMax) - yMin);
    }

    // Removes the tiles of types the track no longer offers, or every tile.
    static int RemoveTiles(LineTrack track, bool all)
    {
        int removed = 0;
        foreach (LineTrackTile tile in track.GetComponentsInChildren<LineTrackTile>(true))
        {
            if (!all && track.HasType(tile.Type)) continue;
            Object.DestroyImmediate(tile.gameObject);
            removed++;
        }
        return removed;
    }

    // A plain paper quad under the whole edit area, so that empty cells look like blank tiles.
    static void BuildBoard(LineTrack track)
    {
        Transform board = track.transform.Find(BoardName);
        if (board == null)
        {
            var go = new GameObject(BoardName);
            go.layer = track.gameObject.layer;
            go.transform.SetParent(track.transform, false);
            go.AddComponent<MeshFilter>();
            go.AddComponent<MeshRenderer>();
            board = go.transform;
        }
        board.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        var boardRenderer = board.GetComponent<MeshRenderer>();
        boardRenderer.sharedMaterial = BoardMaterial();
        boardRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        RectInt area = track.EditArea;
        float size = track.TileSize;
        // Just under the tiles, so the two never fight over the same depth.
        board.localPosition = new Vector3((area.xMin - 0.5f + area.width * 0.5f) * size,
            track.SurfaceHeight - 0.0015f, (area.yMin - 0.5f + area.height * 0.5f) * size);
        board.localRotation = Quaternion.Euler(90f, 0f, 0f);
        board.localScale = new Vector3(area.width * size, area.height * size, 1f);
    }

    // The checkered flag that floats over the middle of the edit area and marks the line follower.
    static void BuildFlag(LineTrack track)
    {
        Transform flag = track.transform.Find(FlagName);
        if (flag == null)
        {
            var go = new GameObject(FlagName);
            go.layer = track.gameObject.layer;
            go.transform.SetParent(track.transform, false);
            go.AddComponent<MeshFilter>();
            go.AddComponent<MeshRenderer>();
            go.AddComponent<FloatingIcon>();
            flag = go.transform;
        }
        flag.GetComponent<MeshFilter>().sharedMesh = Resources.GetBuiltinResource<Mesh>("Quad.fbx");
        var flagRenderer = flag.GetComponent<MeshRenderer>();
        flagRenderer.sharedMaterial = FlagMaterial();
        flagRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        flagRenderer.receiveShadows = false;

        RectInt area = track.EditArea;
        float size = track.TileSize;
        var icon = flag.GetComponent<FloatingIcon>();
        flag.localPosition = new Vector3((area.xMin - 0.5f + area.width * 0.5f) * size, icon.height,
            (area.yMin - 0.5f + area.height * 0.5f) * size);
        flag.localScale = new Vector3(FlagSize, FlagSize, 1f);
    }

    // Unlit and alpha blended, so the icon reads the same in sun and shade.
    static Material FlagMaterial()
    {
        AssetDatabase.ImportAsset(FlagTexturePath);
        var importer = (TextureImporter)AssetImporter.GetAtPath(FlagTexturePath);
        importer.alphaIsTransparency = true;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.mipmapEnabled = true;
        importer.SaveAndReimport();

        var material = AssetDatabase.LoadAssetAtPath<Material>(FlagMaterialPath);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            AssetDatabase.CreateAsset(material, FlagMaterialPath);
        }
        material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(FlagTexturePath));
        material.SetColor("_BaseColor", Color.white);
        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 0f);
        material.SetFloat("_Cull", 0f);
        material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
        material.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
        material.SetFloat("_ZWrite", 0f);
        material.SetOverrideTag("RenderType", "Transparent");
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        EditorUtility.SetDirty(material);
        return material;
    }

    static Material BoardMaterial()
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(BoardMaterialPath);
        if (material == null)
        {
            material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            AssetDatabase.CreateAsset(material, BoardMaterialPath);
        }
        material.SetColor("_BaseColor", PaperColor);
        material.SetFloat("_Smoothness", 0.05f);
        EditorUtility.SetDirty(material);
        return material;
    }

    static void SetUpEditStation(LineTrack track)
    {
        var station = track.GetComponent<LineTrackEditStation>();
        if (station == null) station = track.gameObject.AddComponent<LineTrackEditStation>();
        station.track = track;
        station.ui = Object.FindFirstObjectByType<AssemblyUI>();
        station.controller = Object.FindFirstObjectByType<AssemblyController>();
        station.player = Object.FindFirstObjectByType<FirstPersonController>();
        station.gameState = Object.FindFirstObjectByType<GameStateManager>();

        var run = track.GetComponent<LineFollowerRun>();
        if (run == null) run = track.gameObject.AddComponent<LineFollowerRun>();
        run.track = track;
        run.ui = station.ui;
        run.gameState = station.gameState;
        run.robotPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(RobotPrefabPath);
        if (run.robotPrefab == null) Debug.LogWarning("[LineTrack] Missing " + RobotPrefabPath + ". Run Tools > Gruzik > Add To Game.");
        EditorUtility.SetDirty(run);

        station.run = run;
        var assemblyStation = Object.FindFirstObjectByType<AssemblyStation>();
        station.assemblyStation = assemblyStation;
        EditorUtility.SetDirty(station);
        if (assemblyStation != null)
        {
            assemblyStation.trackEditor = station;
            EditorUtility.SetDirty(assemblyStation);
        }
    }

    // The track object starts out as a flat, stretched cube. Tiles under a stretched parent would be
    // distorted, so the cube moves to a child and the track object itself is left unscaled.
    static void MoveSurfaceToChild(GameObject target)
    {
        var filter = target.GetComponent<MeshFilter>();
        var meshRenderer = target.GetComponent<MeshRenderer>();
        if (filter == null || meshRenderer == null) return;

        var mat = new GameObject(MatName);
        mat.layer = target.layer;
        mat.transform.SetParent(target.transform, false);
        mat.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
        EditorUtility.CopySerialized(meshRenderer, mat.AddComponent<MeshRenderer>());

        Object.DestroyImmediate(meshRenderer);
        Object.DestroyImmediate(filter);
        mat.transform.localScale = target.transform.localScale;
        target.transform.localScale = Vector3.one;
    }

    static Material[] BuildMaterials()
    {
        Stl2Mesh.EnsureFolder(MaterialFolder);
        int last = 0;
        foreach (int type in TileTypes) last = Mathf.Max(last, type);
        var materials = new Material[last + 1];
        foreach (int tile in TileTypes)
        {
            string name = "Tile_" + tile.ToString("00");
            string texturePath = TextureFolder + "/" + name + ".png";
            if (!File.Exists(texturePath))
            {
                Debug.LogWarning("[LineTrack] Missing " + texturePath + ". Run Tools/extract_track_tiles.py.");
                continue;
            }

            AssetDatabase.ImportAsset(texturePath);
            var importer = (TextureImporter)AssetImporter.GetAtPath(texturePath);
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.anisoLevel = 8;
            importer.textureCompression = TextureImporterCompression.CompressedHQ;
            importer.SaveAndReimport();

            string materialPath = MaterialFolder + "/" + name + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(materialPath);
            if (material == null)
            {
                material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                AssetDatabase.CreateAsset(material, materialPath);
            }
            material.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(texturePath));
            material.SetColor("_BaseColor", PaperColor);
            material.SetFloat("_Smoothness", 0.05f);
            EditorUtility.SetDirty(material);
            materials[tile] = material;
        }
        AssetDatabase.SaveAssets();
        return materials;
    }
}
