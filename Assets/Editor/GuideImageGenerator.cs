using System.IO;
using UnityEditor;
using UnityEngine;

// Renders a picture of every part (and of the finished robot) from its prefab and assigns the pictures to
// the robot's guide book. Run it again after a model changes. Safe to run repeatedly.
//
//   Part pictures:  Assets/Robot/<Robot>/GuideImages/<partId>.png   -> GuidePage.image
//   Cover picture:  Assets/Robot/<Robot>/GuideImages/_Cover.png     -> AssemblyGuideBook.coverImage
public static class GuideImageGenerator
{
    const int Size = 512;
    // Same warm paper tone as the guide book page frame (--paper-alt in WorkshopTheme.uss).
    static readonly Color Background = new Color32(0xEF, 0xE5, 0xD2, 0xFF);

    struct RobotSource
    {
        public string folder;
        public string assembledPrefab;
        public string guideBook;
        // Camera yaw / pitch for the part pictures and for the finished robot.
        public float partYaw, partPitch, coverYaw, coverPitch;
    }

    static readonly RobotSource[] Robots =
    {
        new RobotSource
        {
            folder = "Assets/Robot/SO101",
            assembledPrefab = "Assets/Robot/SO101/Prefabs/Assembly/SO101_Assembled.prefab",
            guideBook = "Assets/Robot/SO101/Data/SO101GuideBook.asset",
            partYaw = 35f, partPitch = 25f, coverYaw = 40f, coverPitch = 20f
        },
        new RobotSource
        {
            folder = "Assets/Robot/Gruzik",
            assembledPrefab = "Assets/Robot/Gruzik/Prefabs/Gruzik_Assembled.prefab",
            guideBook = "Assets/Robot/Gruzik/Data/GruzikGuideBook.asset",
            partYaw = 35f, partPitch = 30f, coverYaw = 35f, coverPitch = 30f
        }
    };

    [MenuItem("Tools/Guide Book/Generate Part Images")]
    public static void GenerateAll()
    {
        if (EditorApplication.isPlaying)
        {
            Debug.LogError("[GuideImages] Stop Play Mode first.");
            return;
        }
        for (int i = 0; i < Robots.Length; i++) Generate(Robots[i]);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
    }

    static void Generate(RobotSource robot)
    {
        var book = AssetDatabase.LoadAssetAtPath<AssemblyGuideBook>(robot.guideBook);
        if (book == null)
        {
            Debug.LogError("[GuideImages] Missing guide book " + robot.guideBook);
            return;
        }

        string imageFolder = robot.folder + "/GuideImages";
        Directory.CreateDirectory(imageFolder);

        var so = new SerializedObject(book);
        SerializedProperty pages = so.FindProperty("pages");
        int rendered = 0;

        for (int i = 0; i < pages.arraySize; i++)
        {
            SerializedProperty page = pages.GetArrayElementAtIndex(i);
            string partId = page.FindPropertyRelative("partId").stringValue;
            string prefabPath = robot.folder + "/Prefabs/Parts/Part_" + partId + ".prefab";
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
            if (prefab == null)
            {
                Debug.LogWarning("[GuideImages] No prefab for part '" + partId + "' at " + prefabPath);
                continue;
            }
            Texture2D image = RenderAndImport(prefab, imageFolder + "/" + partId + ".png", robot.partYaw, robot.partPitch);
            page.FindPropertyRelative("image").objectReferenceValue = image;
            rendered++;
        }

        var assembled = AssetDatabase.LoadAssetAtPath<GameObject>(robot.assembledPrefab);
        if (assembled != null)
        {
            so.FindProperty("coverImage").objectReferenceValue =
                RenderAndImport(assembled, imageFolder + "/_Cover.png", robot.coverYaw, robot.coverPitch);
        }
        else
        {
            Debug.LogWarning("[GuideImages] Missing " + robot.assembledPrefab);
        }

        so.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(book);
        Debug.Log("[GuideImages] " + book.bookTitle + ": " + rendered + " part pictures and a cover rendered into " + imageFolder);
    }

    static Texture2D RenderAndImport(GameObject prefab, string assetPath, float yaw, float pitch)
    {
        byte[] png = Render(prefab, yaw, pitch);
        File.WriteAllBytes(assetPath, png);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

        var importer = (TextureImporter)AssetImporter.GetAtPath(assetPath);
        if (importer != null)
        {
            importer.textureType = TextureImporterType.Default;
            importer.mipmapEnabled = false;
            importer.wrapMode = TextureWrapMode.Clamp;
            importer.filterMode = FilterMode.Bilinear;
            importer.maxTextureSize = Size;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    static byte[] Render(GameObject prefab, float yaw, float pitch)
    {
        var preview = new PreviewRenderUtility();
        try
        {
            GameObject instance = Object.Instantiate(prefab);
            instance.hideFlags = HideFlags.HideAndDontSave;
            instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            instance.SetActive(true);
            foreach (Transform t in instance.GetComponentsInChildren<Transform>(true)) t.gameObject.SetActive(true);
            // Sockets and pick boxes are helpers, not part of the model.
            foreach (Collider c in instance.GetComponentsInChildren<Collider>(true)) c.enabled = false;
            preview.AddSingleGO(instance);

            Renderer[] renderers = instance.GetComponentsInChildren<Renderer>();
            bool any = false;
            Bounds bounds = new Bounds();
            for (int i = 0; i < renderers.Length; i++)
            {
                if (!renderers[i].enabled || renderers[i] is ParticleSystemRenderer) continue;
                if (!any) { bounds = renderers[i].bounds; any = true; }
                else bounds.Encapsulate(renderers[i].bounds);
            }
            if (!any) bounds = new Bounds(Vector3.zero, Vector3.one * 0.1f);

            Camera camera = preview.camera;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = Background;
            camera.fieldOfView = 28f;
            float radius = Mathf.Max(bounds.extents.magnitude, 0.001f);
            Quaternion look = Quaternion.Euler(pitch, yaw + 180f, 0f);

            // Back the camera off just far enough that every corner of the bounds fits the frame, so long
            // thin parts fill the picture instead of being framed by their bounding sphere.
            float halfTan = Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad);
            Quaternion inverse = Quaternion.Inverse(look);
            float distance = 0f;
            for (int c = 0; c < 8; c++)
            {
                Vector3 corner = new Vector3(
                    (c & 1) == 0 ? -bounds.extents.x : bounds.extents.x,
                    (c & 2) == 0 ? -bounds.extents.y : bounds.extents.y,
                    (c & 4) == 0 ? -bounds.extents.z : bounds.extents.z);
                Vector3 local = inverse * corner;
                float needed = Mathf.Max(Mathf.Abs(local.x), Mathf.Abs(local.y)) / halfTan - local.z;
                distance = Mathf.Max(distance, needed);
            }
            distance = Mathf.Max(distance * 1.10f, radius);
            camera.transform.rotation = look;
            camera.transform.position = bounds.center - look * Vector3.forward * distance;
            camera.nearClipPlane = Mathf.Max(distance - radius * 2f, distance * 0.02f);
            camera.farClipPlane = distance + radius * 3f;

            preview.ambientColor = new Color(0.62f, 0.60f, 0.58f, 1f);
            preview.lights[0].intensity = 1.25f;
            preview.lights[0].transform.rotation = Quaternion.Euler(40f, yaw + 150f, 0f);
            preview.lights[1].intensity = 0.55f;
            preview.lights[1].transform.rotation = Quaternion.Euler(-20f, yaw + 20f, 0f);

            // The very first render after Unity opens comes out empty while shaders prepare, so the
            // first pass is a throwaway warm-up.
            preview.BeginStaticPreview(new Rect(0, 0, Size, Size));
            camera.Render();
            Object.DestroyImmediate(preview.EndStaticPreview());

            preview.BeginStaticPreview(new Rect(0, 0, Size, Size));
            camera.Render();
            Texture2D result = preview.EndStaticPreview();
            byte[] png = result.EncodeToPNG();
            Object.DestroyImmediate(result);
            return png;
        }
        finally
        {
            preview.Cleanup();
        }
    }
}
