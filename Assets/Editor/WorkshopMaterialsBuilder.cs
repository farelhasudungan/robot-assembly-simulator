using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

// Creates and updates all palette-derived albedo & normal textures and URP materials for the cozy
// basement workshop, and remaps all Blender-authored FBX models in Assets/Workshop/Models onto
// these single-source URP materials so zero default gray FBX materials enter the scene.
public static class WorkshopMaterialsBuilder
{
    public const string MaterialsFolder = "Assets/Workshop/Materials";
    public const string TexturesFolder = "Assets/Workshop/Textures";
    public const string ModelsFolder = "Assets/Workshop/Models";
    public const string RobotMaterialsFolder = "Assets/Robot/SO101/Materials";

    public const string SkyboxPath = MaterialsFolder + "/WorkshopSkybox.mat";

    public struct MaterialSet
    {
        public Material FloorPlank;
        public Material FloorRug;
        public Material WallPlaster;
        public Material WallWainscot;
        public Material WallTrim;
        public Material CeilingPlaster;
        public Material CeilingBeam;
        public Material WorkbenchOak;
        public Material WoodOakDark;
        public Material MetalCharcoal;
        public Material MetalBrushed;
        public Material BrassAccent;
        public Material AssemblyMat;
        public Material PartsTrayMat;
        public Material Pegboard;
        public Material Blueprint;
        public Material Terracotta;
        public Material SageFridge;
        public Material CreamPaper;
        public Material BirthdayBox;
        public Material BirthdayRibbon;
        public Material BirthdayNote;
        public Material BoxCardboard;
        public Material MugCeramic;
        public Material CoffeeDark;
        public Material SoilDark;
        public Material LeafDark;
        public Material BackyardGrass;
        public Material SunShaft;
        public Material MonitorScreen;
        public Material LampBulbEmissive;
        public Material WindowGlassEmissive;
        public Material PrinterBedEmissive;
        public Material FilamentAmber;
        public Material FilamentCoral;
        public Material FilamentMint;
        public Material FilamentSky;
        public Material FilamentCream;
        public Material Skybox;
        public Material GhostValid;
        public Material GhostInvalid;
    }

    public static MaterialSet EnsureAll()
    {
        Stl2Mesh.EnsureFolder(TexturesFolder);
        Stl2Mesh.EnsureFolder(MaterialsFolder);
        Stl2Mesh.EnsureFolder(ModelsFolder);

        // Generate crisp, natural palette-tinted albedo textures AND matching height-derived normal maps.
        Texture2D floorPlankTex = EnsureTexture("Tex_FloorPlanks.png", GenerateFloorPlanksTexture(512, 512, out float[,] floorH), true, FilterMode.Bilinear, false);
        Texture2D floorPlankN = EnsureTexture("Tex_FloorPlanks_N.png", HeightToNormalMap(floorH, 512, 512, 2.2f), true, FilterMode.Bilinear, true);

        Texture2D oakTex = EnsureTexture("Tex_WorkbenchOak.png", GenerateWoodGrainTexture(256, 256, WorkshopPalette.WoodOak, WorkshopPalette.WoodOakLight, WorkshopPalette.WoodOakDark, out float[,] oakH), true, FilterMode.Bilinear, false);
        Texture2D oakN = EnsureTexture("Tex_WorkbenchOak_N.png", HeightToNormalMap(oakH, 256, 256, 1.4f), true, FilterMode.Bilinear, true);

        Texture2D plasterTex = EnsureTexture("Tex_PlasterWall.png", GeneratePlasterTexture(256, 256, WorkshopPalette.WallPlaster, WorkshopPalette.WallPlasterShade, out float[,] plasterH), true, FilterMode.Bilinear, false);
        Texture2D plasterN = EnsureTexture("Tex_PlasterWall_N.png", HeightToNormalMap(plasterH, 256, 256, 1.1f), true, FilterMode.Bilinear, true);

        Texture2D assemblyMatTex = EnsureTexture("Tex_AssemblyMat.png", GenerateAssemblyMatTexture(512, 320), false, FilterMode.Bilinear, false);
        Texture2D rugTex = EnsureTexture("Tex_FloorRug.png", GenerateRugTexture(512, 320, out float[,] rugH), false, FilterMode.Bilinear, false);
        Texture2D rugN = EnsureTexture("Tex_FloorRug_N.png", HeightToNormalMap(rugH, 512, 320, 1.8f), false, FilterMode.Bilinear, true);

        Texture2D pegboardTex = EnsureTexture("Tex_Pegboard.png", GeneratePegboardTexture(256, 256), true, FilterMode.Bilinear, false);
        Texture2D blueprintTex = EnsureTexture("Tex_Blueprint.png", GenerateBlueprintTexture(256, 192), false, FilterMode.Bilinear, false);
        Texture2D birthdayNoteTex = EnsureTexture("Tex_BirthdayNote.png", GenerateBirthdayNoteTexture(256, 192), false, FilterMode.Bilinear, false);
        Texture2D sunShaftTex = EnsureTexture("Tex_SunShaft.png", GenerateSunShaftTexture(256, 256), false, FilterMode.Bilinear, false);

        // Update existing robot materials in place to harmonize with the single-source palette.
        UpdateLitMaterial(RobotMaterialsFolder + "/PrintedPlastic.mat", WorkshopPalette.RobotPlastic, 0.0f, 0.44f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone);
        UpdateLitMaterial(RobotMaterialsFolder + "/ServoDark.mat", WorkshopPalette.RobotServo, 0.25f, 0.54f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone);
        UpdateLitMaterial(RobotMaterialsFolder + "/Highlight.mat", WorkshopPalette.HighlightAccent, 0.0f, 0.45f, null, null, 0f, Vector2.one, WorkshopPalette.HighlightEmission);
        UpdateLitMaterial(RobotMaterialsFolder + "/Ground.mat", WorkshopPalette.FloorPlank, 0.0f, 0.24f, floorPlankTex, floorPlankN, 0.55f, new Vector2(3.8f, 2.6f), WorkshopPalette.EmissionNone);

        var set = new MaterialSet
        {
            FloorPlank = UpdateLitMaterial(MaterialsFolder + "/Mat_FloorPlank.mat", WorkshopPalette.TintNeutral, 0.0f, 0.26f, floorPlankTex, floorPlankN, 0.60f, new Vector2(3.8f, 2.6f), WorkshopPalette.EmissionNone),
            FloorRug = UpdateLitMaterial(MaterialsFolder + "/Mat_FloorRug.mat", WorkshopPalette.TintNeutral, 0.0f, 0.08f, rugTex, rugN, 0.50f, Vector2.one, WorkshopPalette.EmissionNone),
            WallPlaster = UpdateLitMaterial(MaterialsFolder + "/Mat_WallPlaster.mat", WorkshopPalette.TintNeutral, 0.0f, 0.14f, plasterTex, plasterN, 0.35f, new Vector2(3f, 2f), WorkshopPalette.EmissionNone),
            WallWainscot = UpdateLitMaterial(MaterialsFolder + "/Mat_WallWainscot.mat", WorkshopPalette.WallWainscot, 0.0f, 0.28f, oakTex, oakN, 0.35f, new Vector2(2f, 1f), WorkshopPalette.EmissionNone),
            WallTrim = UpdateLitMaterial(MaterialsFolder + "/Mat_WallTrim.mat", WorkshopPalette.WallTrim, 0.0f, 0.30f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            CeilingPlaster = UpdateLitMaterial(MaterialsFolder + "/Mat_CeilingPlaster.mat", WorkshopPalette.CeilingPlaster, 0.0f, 0.10f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            CeilingBeam = UpdateLitMaterial(MaterialsFolder + "/Mat_CeilingBeam.mat", WorkshopPalette.CeilingBeam, 0.0f, 0.22f, oakTex, oakN, 0.40f, new Vector2(3f, 1f), WorkshopPalette.EmissionNone),
            WorkbenchOak = UpdateLitMaterial(MaterialsFolder + "/Mat_WorkbenchOak.mat", WorkshopPalette.TintNeutral, 0.0f, 0.36f, oakTex, oakN, 0.35f, new Vector2(2f, 1f), WorkshopPalette.EmissionNone),
            WoodOakDark = UpdateLitMaterial(MaterialsFolder + "/Mat_WoodOakDark.mat", WorkshopPalette.WoodOakDark, 0.0f, 0.30f, oakTex, oakN, 0.30f, Vector2.one, WorkshopPalette.EmissionNone),
            MetalCharcoal = UpdateLitMaterial(MaterialsFolder + "/Mat_MetalCharcoal.mat", WorkshopPalette.MetalCharcoal, 0.45f, 0.46f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            MetalBrushed = UpdateLitMaterial(MaterialsFolder + "/Mat_MetalBrushed.mat", WorkshopPalette.MetalBrushed, 0.72f, 0.64f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            BrassAccent = UpdateLitMaterial(MaterialsFolder + "/Mat_BrassAccent.mat", WorkshopPalette.BrassAccent, 0.82f, 0.70f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            AssemblyMat = UpdateLitMaterial(MaterialsFolder + "/Mat_AssemblyMat.mat", WorkshopPalette.TintNeutral, 0.0f, 0.22f, assemblyMatTex, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            PartsTrayMat = UpdateLitMaterial(MaterialsFolder + "/Mat_PartsTrayMat.mat", WorkshopPalette.SageMat, 0.0f, 0.20f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            Pegboard = UpdateLitMaterial(MaterialsFolder + "/Mat_Pegboard.mat", WorkshopPalette.TintNeutral, 0.0f, 0.18f, pegboardTex, null, 0f, new Vector2(16f, 3f), WorkshopPalette.EmissionNone),
            Blueprint = UpdateLitMaterial(MaterialsFolder + "/Mat_Blueprint.mat", WorkshopPalette.TintNeutral, 0.0f, 0.12f, blueprintTex, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            Terracotta = UpdateLitMaterial(MaterialsFolder + "/Mat_Terracotta.mat", WorkshopPalette.Terracotta, 0.0f, 0.36f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            SageFridge = UpdateLitMaterial(MaterialsFolder + "/Mat_SageFridge.mat", WorkshopPalette.SageFridge, 0.14f, 0.56f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            CreamPaper = UpdateLitMaterial(MaterialsFolder + "/Mat_CreamPaper.mat", WorkshopPalette.CreamPaper, 0.0f, 0.16f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            BirthdayBox = UpdateLitMaterial(MaterialsFolder + "/Mat_BirthdayBox.mat", WorkshopPalette.WarmOat, 0.0f, 0.22f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            BirthdayRibbon = UpdateLitMaterial(MaterialsFolder + "/Mat_BirthdayRibbon.mat", WorkshopPalette.BirthdayRibbon, 0.05f, 0.48f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            BirthdayNote = UpdateLitMaterial(MaterialsFolder + "/Mat_BirthdayNote.mat", WorkshopPalette.TintNeutral, 0.0f, 0.12f, birthdayNoteTex, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            BoxCardboard = UpdateLitMaterial(MaterialsFolder + "/Mat_BoxCardboard.mat", WorkshopPalette.BoxCardboard, 0.0f, 0.16f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            MugCeramic = UpdateLitMaterial(MaterialsFolder + "/Mat_MugCeramic.mat", WorkshopPalette.MugCeramic, 0.05f, 0.68f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            CoffeeDark = UpdateLitMaterial(MaterialsFolder + "/Mat_CoffeeDark.mat", WorkshopPalette.CoffeeDark, 0.0f, 0.85f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            SoilDark = UpdateLitMaterial(MaterialsFolder + "/Mat_SoilDark.mat", WorkshopPalette.SoilDark, 0.0f, 0.08f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            LeafDark = UpdateLitMaterial(MaterialsFolder + "/Mat_LeafDark.mat", WorkshopPalette.LeafDark, 0.0f, 0.35f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            BackyardGrass = UpdateLitMaterial(MaterialsFolder + "/Mat_BackyardGrass.mat", WorkshopPalette.BackyardGrass, 0.0f, 0.14f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            SunShaft = UpdateSunShaftMaterial(MaterialsFolder + "/Mat_SunShaft.mat", WorkshopPalette.SunShaftTint, sunShaftTex),
            MonitorScreen = UpdateLitMaterial(MaterialsFolder + "/Mat_MonitorScreen.mat", WorkshopPalette.MonitorScreen, 0.10f, 0.72f, null, null, 0f, Vector2.one, WorkshopPalette.MonitorGlow),
            LampBulbEmissive = UpdateLitMaterial(MaterialsFolder + "/Mat_LampBulbEmissive.mat", WorkshopPalette.CreamPaper, 0.0f, 0.50f, null, null, 0f, Vector2.one, WorkshopPalette.LampBulbEmission),
            WindowGlassEmissive = UpdateLitMaterial(MaterialsFolder + "/Mat_WindowGlassEmissive.mat", WorkshopPalette.CreamPaper, 0.0f, 0.30f, null, null, 0f, Vector2.one, WorkshopPalette.WindowGlassGlow),
            PrinterBedEmissive = UpdateLitMaterial(MaterialsFolder + "/Mat_PrinterBedEmissive.mat", WorkshopPalette.DeepInk, 0.20f, 0.50f, null, null, 0f, Vector2.one, WorkshopPalette.PrinterBedGlow),
            FilamentAmber = UpdateLitMaterial(MaterialsFolder + "/Mat_FilamentAmber.mat", WorkshopPalette.HeroAmber, 0.05f, 0.50f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            FilamentCoral = UpdateLitMaterial(MaterialsFolder + "/Mat_FilamentCoral.mat", WorkshopPalette.FilamentCoral, 0.05f, 0.45f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            FilamentMint = UpdateLitMaterial(MaterialsFolder + "/Mat_FilamentMint.mat", WorkshopPalette.FilamentMint, 0.05f, 0.45f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            FilamentSky = UpdateLitMaterial(MaterialsFolder + "/Mat_FilamentSky.mat", WorkshopPalette.FilamentSky, 0.05f, 0.45f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            FilamentCream = UpdateLitMaterial(MaterialsFolder + "/Mat_FilamentCream.mat", WorkshopPalette.FilamentCream, 0.05f, 0.40f, null, null, 0f, Vector2.one, WorkshopPalette.EmissionNone),
            Skybox = EnsureSkyboxMaterial(),
            GhostValid = UpdateTransparentMaterial(RobotMaterialsFolder + "/GhostValid.mat", WorkshopPalette.GhostValid),
            GhostInvalid = UpdateTransparentMaterial(RobotMaterialsFolder + "/GhostInvalid.mat", WorkshopPalette.GhostInvalid)
        };

        AssetDatabase.SaveAssets();
        RemapWorkshopModels(set);
        return set;
    }

    static void RemapWorkshopModels(MaterialSet set)
    {
        var byName = new Dictionary<string, Material>
        {
            { "Mat_FloorPlank", set.FloorPlank },
            { "Mat_FloorRug", set.FloorRug },
            { "Mat_WallPlaster", set.WallPlaster },
            { "Mat_WallWainscot", set.WallWainscot },
            { "Mat_WallTrim", set.WallTrim },
            { "Mat_CeilingPlaster", set.CeilingPlaster },
            { "Mat_CeilingBeam", set.CeilingBeam },
            { "Mat_WorkbenchOak", set.WorkbenchOak },
            { "Mat_WoodOakDark", set.WoodOakDark },
            { "Mat_MetalCharcoal", set.MetalCharcoal },
            { "Mat_MetalBrushed", set.MetalBrushed },
            { "Mat_BrassAccent", set.BrassAccent },
            { "Mat_AssemblyMat", set.AssemblyMat },
            { "Mat_PartsTrayMat", set.PartsTrayMat },
            { "Mat_Pegboard", set.Pegboard },
            { "Mat_Blueprint", set.Blueprint },
            { "Mat_Terracotta", set.Terracotta },
            { "Mat_SageFridge", set.SageFridge },
            { "Mat_CreamPaper", set.CreamPaper },
            { "Mat_BirthdayBox", set.BirthdayBox },
            { "Mat_BirthdayRibbon", set.BirthdayRibbon },
            { "Mat_BirthdayNote", set.BirthdayNote },
            { "Mat_BoxCardboard", set.BoxCardboard },
            { "Mat_MugCeramic", set.MugCeramic },
            { "Mat_CoffeeDark", set.CoffeeDark },
            { "Mat_SoilDark", set.SoilDark },
            { "Mat_LeafDark", set.LeafDark },
            { "Mat_MonitorScreen", set.MonitorScreen },
            { "Mat_LampBulbEmissive", set.LampBulbEmissive },
            { "Mat_WindowGlassEmissive", set.WindowGlassEmissive },
            { "Mat_PrinterBedEmissive", set.PrinterBedEmissive },
            { "Mat_FilamentAmber", set.FilamentAmber },
            { "Mat_FilamentCoral", set.FilamentCoral },
            { "Mat_FilamentMint", set.FilamentMint },
            { "Mat_FilamentSky", set.FilamentSky },
            { "Mat_FilamentCream", set.FilamentCream },
        };

        AssetDatabase.Refresh();
        foreach (string guid in AssetDatabase.FindAssets("t:Model", new[] { ModelsFolder }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            var importer = AssetImporter.GetAtPath(path) as ModelImporter;
            if (importer == null) continue;

            bool changed = false;
            if (importer.importCameras) { importer.importCameras = false; changed = true; }
            if (importer.importLights) { importer.importLights = false; changed = true; }
            if (!importer.useFileScale) { importer.useFileScale = true; changed = true; }
            if (importer.materialImportMode != ModelImporterMaterialImportMode.ImportStandard)
            {
                importer.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
                changed = true;
            }

            // Remap every embedded material name that matches our WorkshopPalette material set!
            var existingMap = importer.GetExternalObjectMap();
            foreach (Object subAsset in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (!(subAsset is Material embeddedMat)) continue;
                string key = embeddedMat.name;
                // Handle Blender .001 suffixes gracefully if any occur
                int dot = key.IndexOf('.');
                if (dot > 0 && !byName.ContainsKey(key)) key = key.Substring(0, dot);
                if (!byName.TryGetValue(key, out Material targetMat) || targetMat == null) continue;

                var id = new AssetImporter.SourceAssetIdentifier(typeof(Material), embeddedMat.name);
                if (!existingMap.TryGetValue(id, out Object current) || current != targetMat)
                {
                    importer.AddRemap(id, targetMat);
                    changed = true;
                }
            }

            if (changed) importer.SaveAndReimport();
        }
    }

    static Material UpdateLitMaterial(string path, Color baseColor, float metallic, float smoothness,
        Texture2D baseMap, Texture2D normalMap, float bumpScale, Vector2 tiling, Color emission)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            material = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
            AssetDatabase.CreateAsset(material, path);
        }

        material.SetFloat("_Surface", 0f);
        material.SetColor("_BaseColor", baseColor);
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Smoothness", smoothness);
        material.SetTexture("_BaseMap", baseMap);
        material.SetTextureScale("_BaseMap", tiling);
        material.SetTextureOffset("_BaseMap", Vector2.zero);

        if (normalMap != null)
        {
            material.EnableKeyword("_NORMALMAP");
            material.SetTexture("_BumpMap", normalMap);
            material.SetFloat("_BumpScale", bumpScale);
        }
        else
        {
            material.DisableKeyword("_NORMALMAP");
            material.SetTexture("_BumpMap", null);
        }

        if (emission.maxColorComponent > 0.001f)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", emission);
            material.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        else
        {
            material.DisableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", WorkshopPalette.EmissionNone);
        }

        EditorUtility.SetDirty(material);
        return material;
    }

    static Material UpdateTransparentMaterial(string path, Color color)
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
        material.SetFloat("_Smoothness", 0.25f);
        EditorUtility.SetDirty(material);
        return material;
    }

    static Material UpdateSunShaftMaterial(string path, Color color, Texture2D gradientTex)
    {
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Universal Render Pipeline/Lit");
        if (material == null)
        {
            material = new Material(shader) { name = Path.GetFileNameWithoutExtension(path) };
            AssetDatabase.CreateAsset(material, path);
        }
        else if (shader != null && material.shader != shader)
        {
            material.shader = shader;
        }

        material.SetFloat("_Surface", 1f);
        material.SetFloat("_Blend", 2f); // Additive glow
        material.SetFloat("_Cull", 0f);  // Double-sided
        material.SetOverrideTag("RenderType", "Transparent");
        material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
        material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
        material.SetInt("_ZWrite", 0);
        material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent + 10;
        material.SetColor("_BaseColor", color);
        material.SetTexture("_BaseMap", gradientTex);
        material.SetTextureScale("_BaseMap", Vector2.one);
        material.SetTextureOffset("_BaseMap", Vector2.zero);
        EditorUtility.SetDirty(material);
        return material;
    }

    static Material EnsureSkyboxMaterial()
    {
        var sky = AssetDatabase.LoadAssetAtPath<Material>(SkyboxPath);
        if (sky == null)
        {
            Shader shader = Shader.Find("Skybox/Procedural");
            if (shader == null) shader = Shader.Find("Universal Render Pipeline/Unlit");
            sky = new Material(shader) { name = "WorkshopSkybox" };
            AssetDatabase.CreateAsset(sky, SkyboxPath);
        }

        if (sky.HasProperty("_SunSize")) sky.SetFloat("_SunSize", 0.055f);
        if (sky.HasProperty("_SunSizeConvergence")) sky.SetFloat("_SunSizeConvergence", 6f);
        if (sky.HasProperty("_AtmosphereThickness")) sky.SetFloat("_AtmosphereThickness", 1.10f);
        if (sky.HasProperty("_SkyTint")) sky.SetColor("_SkyTint", WorkshopPalette.SkyTint);
        if (sky.HasProperty("_GroundColor")) sky.SetColor("_GroundColor", WorkshopPalette.SkyGround);
        if (sky.HasProperty("_Exposure")) sky.SetFloat("_Exposure", 1.28f);
        EditorUtility.SetDirty(sky);
        return sky;
    }

    static Texture2D EnsureTexture(string fileName, Texture2D generated, bool repeat, FilterMode filterMode, bool isNormalMap)
    {
        string assetPath = TexturesFolder + "/" + fileName;
        byte[] png = generated.EncodeToPNG();
        Object.DestroyImmediate(generated);
        File.WriteAllBytes(assetPath, png);
        AssetDatabase.ImportAsset(assetPath, ImportAssetOptions.ForceUpdate);

        var importer = AssetImporter.GetAtPath(assetPath) as TextureImporter;
        if (importer != null)
        {
            importer.textureType = isNormalMap ? TextureImporterType.NormalMap : TextureImporterType.Default;
            importer.wrapMode = repeat ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            importer.filterMode = filterMode;
            importer.sRGBTexture = !isNormalMap;
            importer.mipmapEnabled = true;
            importer.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(assetPath);
    }

    #region Procedural Palette Textures & Normal Maps

    static float Hash(int x, int y)
    {
        int n = x * 374761393 + y * 668265263;
        n = (n ^ (n >> 13)) * 1274126177;
        return ((n ^ (n >> 16)) & 0x7FFFFFFF) / (float)0x7FFFFFFF;
    }

    static Texture2D HeightToNormalMap(float[,] h, int width, int height, float strength)
    {
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false, true);
        for (int y = 0; y < height; y++)
        {
            int ym = (y - 1 + height) % height;
            int yp = (y + 1) % height;
            for (int x = 0; x < width; x++)
            {
                int xm = (x - 1 + width) % width;
                int xp = (x + 1) % width;
                float dx = (h[xp, y] - h[xm, y]) * strength;
                float dy = (h[x, yp] - h[x, ym]) * strength;
                Vector3 n = new Vector3(-dx, -dy, 1f).normalized;
                tex.SetPixel(x, y, new Color(n.x * 0.5f + 0.5f, n.y * 0.5f + 0.5f, n.z * 0.5f + 0.5f, 1f));
            }
        }
        tex.Apply();
        return tex;
    }

    // Crisp, straight, natural warm oak floorboards (no wavy cartoon stripes!)
    static Texture2D GenerateFloorPlanksTexture(int width, int height, out float[,] heightMap)
    {
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        heightMap = new float[width, height];
        const int plankRows = 8;
        int rowHeight = height / plankRows;

        for (int y = 0; y < height; y++)
        {
            int row = y / rowHeight;
            int localY = y % rowHeight;
            int stagger = ((row * 3) % 4) * (width / 4);

            for (int x = 0; x < width; x++)
            {
                int sx = (x + stagger) % width;
                int plankCol = sx / (width / 2);
                int localX = sx % (width / 2);
                int plankId = row * 13 + plankCol;

                float plankTone = (Hash(plankId, 17) - 0.5f) * 0.14f;
                // Subtle longitudinal oak fibers (high frequency across Y, low frequency along X)
                float fiber1 = Mathf.PerlinNoise(sx * 0.012f + plankId * 3.7f, localY * 0.28f + plankId * 1.9f);
                float fiber2 = Mathf.PerlinNoise(sx * 0.035f + plankId * 7.1f, localY * 0.65f);
                float grain = (fiber1 * 0.65f + fiber2 * 0.35f - 0.5f) * 0.085f;

                Color baseCol = Color.Lerp(WorkshopPalette.FloorPlankAlt, WorkshopPalette.FloorPlank, 0.5f + plankTone);
                Color c = OffsetValue(baseCol, grain);
                float hv = 0.65f + grain * 1.2f;

                // Subtle beveled plank seam
                bool seamH = localY <= 1 || localY >= rowHeight - 2;
                bool seamV = localX <= 1 || localX >= (width / 2) - 1;
                if (seamH || seamV)
                {
                    c = Color.Lerp(c, WorkshopPalette.FloorPlankSeam, 0.72f);
                    hv = 0.15f;
                }
                else if (localY == 2 || localY == rowHeight - 3)
                {
                    c = OffsetValue(c, 0.025f);
                    hv = 0.50f;
                }

                heightMap[x, y] = hv;
                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();
        return tex;
    }

    // Crisp butcher-block oak tabletop grain (straight horizontal laminated wood strips)
    static Texture2D GenerateWoodGrainTexture(int width, int height, Color mid, Color light, Color dark, out float[,] heightMap)
    {
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        heightMap = new float[width, height];
        const int strips = 8;
        int stripH = height / strips;

        for (int y = 0; y < height; y++)
        {
            int strip = y / stripH;
            int localY = y % stripH;
            float stripTint = (Hash(strip, 29) - 0.5f) * 0.22f;
            for (int x = 0; x < width; x++)
            {
                float fiber = Mathf.PerlinNoise(x * 0.018f + strip * 4.3f, localY * 0.42f + strip * 2.1f) - 0.5f;
                Color c = stripTint >= 0f ? Color.Lerp(mid, light, stripTint) : Color.Lerp(mid, dark, -stripTint);
                c = OffsetValue(c, fiber * 0.07f);
                float hv = 0.6f + fiber * 0.8f;

                if (localY == 0)
                {
                    c = Color.Lerp(c, dark, 0.28f);
                    hv = 0.30f;
                }
                heightMap[x, y] = hv;
                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();
        return tex;
    }

    static Texture2D GeneratePlasterTexture(int width, int height, Color light, Color shade, out float[,] heightMap)
    {
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        heightMap = new float[width, height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float n1 = Mathf.PerlinNoise(x * 0.045f + 3.1f, y * 0.045f + 7.4f);
                float n2 = Mathf.PerlinNoise(x * 0.16f + 11.2f, y * 0.16f + 2.8f);
                float t = Mathf.Clamp01(n1 * 0.65f + n2 * 0.35f);
                heightMap[x, y] = t;
                tex.SetPixel(x, y, Color.Lerp(shade, light, t));
            }
        }
        tex.Apply();
        return tex;
    }

    static Texture2D GenerateAssemblyMatTexture(int width, int height)
    {
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        Color baseGreen = WorkshopPalette.SageMat;
        Color gridLine = Color.Lerp(baseGreen, WorkshopPalette.CreamPaper, 0.32f);
        Color majorLine = Color.Lerp(baseGreen, WorkshopPalette.CreamPaper, 0.56f);
        Color borderLine = Color.Lerp(baseGreen, WorkshopPalette.HeroAmber, 0.48f);

        const int margin = 16;
        const int minorStep = 16;
        const int majorStep = 64;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Color c = baseGreen;
                bool inside = x >= margin && x < width - margin && y >= margin && y < height - margin;
                bool onBorder = (x >= margin - 2 && x <= margin + 1 || x >= width - margin - 1 && x <= width - margin + 2)
                                && y >= margin - 2 && y <= height - margin + 2
                             || (y >= margin - 2 && y <= margin + 1 || y >= height - margin - 1 && y <= height - margin + 2)
                                && x >= margin - 2 && x <= width - margin + 2;

                if (onBorder)
                {
                    c = borderLine;
                }
                else if (inside)
                {
                    int gx = x - margin;
                    int gy = y - margin;
                    if (gx % majorStep == 0 || gy % majorStep == 0) c = majorLine;
                    else if (gx % minorStep == 0 || gy % minorStep == 0) c = gridLine;

                    float dx = x - width * 0.5f;
                    float dy = y - height * 0.5f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    if (Mathf.Abs(r - 44f) < 1.5f || Mathf.Abs(r - 22f) < 1.2f)
                        c = Color.Lerp(c, WorkshopPalette.HeroAmber, 0.65f);
                }

                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();
        return tex;
    }

    static Texture2D GenerateRugTexture(int width, int height, out float[,] heightMap)
    {
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        heightMap = new float[width, height];
        Color baseCream = WorkshopPalette.WarmOat;
        Color sageStripe = WorkshopPalette.SagePegboard;
        Color terraStripe = WorkshopPalette.Terracotta;
        Color inkTrim = WorkshopPalette.DeepInk;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float weave = (((x / 2) + (y / 2)) % 2 == 0) ? 0.025f : -0.025f;
                Color c = baseCream;

                bool outerBorder = x < 14 || x >= width - 14 || y < 14 || y >= height - 14;
                bool innerBorder = (x >= 22 && x < 30) || (x >= width - 30 && x < width - 22)
                                || (y >= 22 && y < 30) || (y >= height - 30 && y < height - 22);
                bool band = (y >= 46 && y < 60) || (y >= height - 60 && y < height - 46);
                bool centerAccent = Mathf.Abs(y - height * 0.5f) < 8f && x >= 44 && x < width - 44;

                if (outerBorder) c = sageStripe;
                else if (innerBorder) c = terraStripe;
                else if (band) c = Color.Lerp(baseCream, sageStripe, 0.55f);
                else if (centerAccent) c = Color.Lerp(baseCream, inkTrim, 0.25f);

                heightMap[x, y] = 0.5f + weave * 8f;
                tex.SetPixel(x, y, OffsetValue(c, weave));
            }
        }
        tex.Apply();
        return tex;
    }

    static Texture2D GeneratePegboardTexture(int width, int height)
    {
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        Color board = WorkshopPalette.SagePegboard;
        Color hole = Color.Lerp(WorkshopPalette.DeepInk, board, 0.25f);
        const int spacing = 24;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int lx = (x % spacing) - spacing / 2;
                int ly = (y % spacing) - spacing / 2;
                float dist = Mathf.Sqrt(lx * lx + ly * ly);
                Color c = dist < 3.0f ? hole : (dist < 4.2f ? OffsetValue(board, 0.04f) : board);
                tex.SetPixel(x, y, c);
            }
        }
        tex.Apply();
        return tex;
    }

    static Texture2D GenerateBlueprintTexture(int width, int height)
    {
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        Color bg = WorkshopPalette.BlueprintBlue;
        Color grid = Color.Lerp(bg, WorkshopPalette.CreamPaper, 0.16f);
        Color line = WorkshopPalette.CreamPaper;
        Color accent = WorkshopPalette.HeroAmber;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Color c = (x % 16 == 0 || y % 16 == 0) ? grid : bg;
                if (x >= 8 && x < width - 8 && y >= 8 && y < height - 8)
                {
                    if (x == 8 || x == width - 9 || y == 8 || y == height - 9) c = line;
                }
                tex.SetPixel(x, y, c);
            }
        }

        DrawThickSegment(tex, 54, 40, 108, 40, 5, line);
        DrawThickSegment(tex, 80, 44, 80, 96, 5, line);
        DrawThickSegment(tex, 80, 96, 138, 132, 4, line);
        DrawThickSegment(tex, 138, 132, 186, 104, 4, line);
        DrawThickSegment(tex, 186, 104, 212, 114, 3, line);
        DrawThickSegment(tex, 186, 104, 212, 94, 3, line);
        DrawDisc(tex, 80, 44, 6, accent);
        DrawDisc(tex, 80, 96, 6, accent);
        DrawDisc(tex, 138, 132, 6, accent);
        DrawDisc(tex, 186, 104, 5, accent);

        tex.Apply();
        return tex;
    }

    static Texture2D GenerateBirthdayNoteTexture(int width, int height)
    {
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        Color paper = WorkshopPalette.CreamPaper;
        Color stripe = WorkshopPalette.Terracotta;
        Color ink = WorkshopPalette.DeepInk;
        Color amber = WorkshopPalette.HeroAmber;

        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                Color c = paper;
                if (x < 10 || x >= width - 10 || y < 10 || y >= height - 10) c = stripe;
                else if (y >= height - 34 && y < height - 28 && x >= 24 && x < width - 24) c = amber;
                else if ((y == 124 || y == 104 || y == 84 || y == 64) && x >= 28 && x < width - 36)
                    c = Color.Lerp(paper, ink, 0.35f);
                tex.SetPixel(x, y, c);
            }
        }
        DrawDisc(tex, width / 2, height - 52, 10, amber);
        tex.Apply();
        return tex;
    }

    // Soft edge-feathered volumetric sunbeam gradient (eliminates hard rectangular quad edges).
    static Texture2D GenerateSunShaftTexture(int width, int height)
    {
        var tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
        for (int y = 0; y < height; y++)
        {
            // v = 1 at window top, v = 0 at fading bottom tip
            float v = y / (float)(height - 1);
            float topFade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((1f - v) / 0.14f));
            float bottomFade = Mathf.Pow(Mathf.Clamp01(v), 1.85f);
            float vMask = topFade * bottomFade;

            for (int x = 0; x < width; x++)
            {
                float u = x / (float)(width - 1);
                // Smooth lateral fade so left/right borders drop completely to zero
                float uMask = Mathf.Pow(Mathf.Sin(u * Mathf.PI), 2.4f);
                // Subtle sunlit mullion / dust streaks
                float streak = 0.80f + 0.20f * Mathf.Sin(u * Mathf.PI * 6f);
                float alpha = Mathf.Clamp01(uMask * vMask * streak);
                tex.SetPixel(x, y, new Color(1f, 0.96f, 0.86f, alpha));
            }
        }
        tex.Apply();
        return tex;
    }

    static void DrawThickSegment(Texture2D tex, int x0, int y0, int x1, int y1, int radius, Color color)
    {
        int steps = Mathf.Max(Mathf.Abs(x1 - x0), Mathf.Abs(y1 - y0));
        for (int i = 0; i <= steps; i++)
        {
            float t = steps > 0 ? i / (float)steps : 0f;
            int px = Mathf.RoundToInt(Mathf.Lerp(x0, x1, t));
            int py = Mathf.RoundToInt(Mathf.Lerp(y0, y1, t));
            DrawDisc(tex, px, py, radius, color);
        }
    }

    static void DrawDisc(Texture2D tex, int cx, int cy, int r, Color color)
    {
        int r2 = r * r;
        for (int dy = -r; dy <= r; dy++)
        {
            int py = cy + dy;
            if (py < 0 || py >= tex.height) continue;
            for (int dx = -r; dx <= r; dx++)
            {
                int px = cx + dx;
                if (px < 0 || px >= tex.width) continue;
                if (dx * dx + dy * dy <= r2) tex.SetPixel(px, py, color);
            }
        }
    }

    static Color OffsetValue(Color c, float delta)
    {
        return new Color(
            Mathf.Clamp01(c.r + delta),
            Mathf.Clamp01(c.g + delta),
            Mathf.Clamp01(c.b + delta),
            c.a);
    }

    #endregion
}
