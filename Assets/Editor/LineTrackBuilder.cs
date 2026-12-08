using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Sets up the "Line Follower Track" object of the scene: one material per tile texture written by
// Tools/extract_track_tiles.py, and a LineTrack with a rounded square. Tiles that are already there are
// kept. Safe to run repeatedly.
public static class LineTrackBuilder
{
    const string TrackName = "Line Follower Track";
    const string MatName = "Mat";
    const string TextureFolder = "Assets/Tiles/Textures";
    const string MaterialFolder = "Assets/Tiles/Materials";
    const int LastTile = 33;
    const int SideTiles = 7; // 1.4 m a side

    const int Straight = 2;
    const int Curve = 3; // joins the left and near edges when not turned
    const int Blank = 11;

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
        if (target.GetComponentInChildren<LineTrackTile>() == null) AddRoundedSquare(track);

        EditorUtility.SetDirty(track);
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        Debug.Log("[LineTrack] Track ready.");
    }

    // The PDF's rounded square example, with the sides stretched to SideTiles.
    static void AddRoundedSquare(LineTrack track)
    {
        const int edge = SideTiles / 2;
        for (int z = -edge; z <= edge; z++)
        {
            for (int x = -edge; x <= edge; x++)
            {
                bool side = Mathf.Abs(x) == edge;
                bool end = Mathf.Abs(z) == edge;
                var cell = new Vector2Int(x, z);
                if (side && end) track.SetTile(cell, Curve, z > 0 ? (x < 0 ? 3 : 0) : (x < 0 ? 2 : 1));
                else if (end) track.SetTile(cell, Straight, 1);
                else if (side) track.SetTile(cell, Straight);
                else track.SetTile(cell, Blank);
            }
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
        var materials = new Material[LastTile + 1];
        for (int tile = 1; tile <= LastTile; tile++)
        {
            string name = "Tile_" + tile.ToString("00");
            string texturePath = TextureFolder + "/" + name + ".png";
            if (!File.Exists(texturePath)) continue;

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
            // Slightly off white and matte, like paper, so the sun does not wash the line out.
            material.SetColor("_BaseColor", new Color(0.86f, 0.85f, 0.82f));
            material.SetFloat("_Smoothness", 0.05f);
            EditorUtility.SetDirty(material);
            materials[tile] = material;
        }
        AssetDatabase.SaveAssets();
        return materials;
    }
}
