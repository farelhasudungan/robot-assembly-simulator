using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Builds the cozy sunlit birthday basement workshop around the SO-101 assembly tables using
// handcrafted Blender FBX models (Assets/Workshop/Models/), natural oak/plaster textures with
// normal maps, sunlit backyard scenery outside the hopper windows, warm sunbeams, and URP lighting.
public static class WorkshopEnvironmentBuilder
{
    public const string RoomName = "Room";
    public const string VolumeName = "WorkshopGlobalVolume";
    public const string VolumeProfilePath = "Assets/Settings/WorkshopVolumeProfile.asset";

    // Cozy basement inner bounds (meters)
    const float MinX = -3.40f;
    const float MaxX = 4.60f;
    const float MinZ = -3.40f;
    const float MaxZ = 1.90f;
    const float RoomHeight = 3.05f;
    const float WallThickness = 0.20f;

    const float TableTopY = 0.74f;
    const float TableTopThickness = 0.05f;
    const float TableSurfaceY = TableTopY + TableTopThickness * 0.5f; // 0.765

    public static GameObject BuildRoomAndProps(
        WorkshopMaterialsBuilder.MaterialSet mats,
        Transform partsTable,
        Transform assemblyTable,
        Transform referenceArm,
        Transform groundPlane)
    {
        if (groundPlane != null)
        {
            // Fit the wooden basement floor neatly inside the room footprint so floorboards never poke outside!
            float outerW = (MaxX - MinX) + WallThickness * 2f;
            float outerD = (MaxZ - MinZ) + WallThickness * 2f;
            groundPlane.position = new Vector3((MinX + MaxX) * 0.5f, 0f, (MinZ + MaxZ) * 0.5f);
            groundPlane.rotation = Quaternion.identity;
            groundPlane.localScale = new Vector3(outerW * 0.1f, 1f, outerD * 0.1f);
            var gr = groundPlane.GetComponent<MeshRenderer>();
            if (gr != null) gr.sharedMaterial = mats.FloorPlank;
        }

        var room = new GameObject(RoomName);
        Transform root = room.transform;

        BuildArchitecture(root, mats);
        BuildSunlitBackyard(root, mats);
        BuildCeilingAndPendants(root, mats);
        BuildFloorRug(root, mats);
        StylePartsBinTable(root, partsTable, mats);
        DressAssemblyTable(root, assemblyTable, mats);
        BuildDisplayPedestalAndPlaceReferenceArm(root, referenceArm, mats);
        BuildNorthWallPegboardAndShelves(root, mats);
        BuildWestWallPcAndPrinter(root, mats);
        BuildEastWallStorageAndTestBench(root, mats);
        BuildSouthWallStairsAndKitchenette(root, mats);

        return room;
    }

    public static void ConfigureLightingAndPostProcessing(
        WorkshopMaterialsBuilder.MaterialSet mats,
        Camera mainCamera)
    {
        // 1. Key Directional Sun — warm afternoon light angled through the North hopper windows.
        Light sun = null;
        foreach (Light light in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
        {
            if (light.type == LightType.Directional)
            {
                sun = light;
                break;
            }
        }
        if (sun == null)
        {
            var sunGo = new GameObject("Directional Light");
            sun = sunGo.AddComponent<Light>();
            sun.type = LightType.Directional;
        }
        sun.name = "Directional Light";
        sun.transform.position = new Vector3(0f, 5f, 4f);
        sun.transform.rotation = Quaternion.Euler(48f, 168f, 0f);
        sun.color = WorkshopPalette.SunWarm;
        sun.intensity = 1.90f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.70f;
        sun.shadowBias = 0.025f;
        sun.shadowNormalBias = 0.22f;

        // 2. Skybox, Gradient Ambient & Subtle Warm Interior Fog.
        RenderSettings.skybox = mats.Skybox;
        RenderSettings.sun = sun;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = WorkshopPalette.AmbientSky;
        RenderSettings.ambientEquatorColor = WorkshopPalette.AmbientEquator;
        RenderSettings.ambientGroundColor = WorkshopPalette.AmbientGround;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = WorkshopPalette.FogWarm;
        RenderSettings.fogDensity = 0.009f;
        DynamicGI.UpdateEnvironment();

        // 3. Camera URP Post-Processing activation.
        if (mainCamera != null)
        {
            var camData = mainCamera.GetComponent<UniversalAdditionalCameraData>();
            if (camData == null) camData = mainCamera.gameObject.AddComponent<UniversalAdditionalCameraData>();
            camData.renderPostProcessing = true;
            camData.volumeLayerMask = ~0;
            camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
            camData.antialiasingQuality = AntialiasingQuality.High;
            EditorUtility.SetDirty(camData);
        }

        // 4. Global URP Post-Processing Volume.
        GameObject oldVol = GameObject.Find(VolumeName);
        if (oldVol != null) Object.DestroyImmediate(oldVol);

        VolumeProfile profile = EnsureVolumeProfile();
        var volGo = new GameObject(VolumeName);
        volGo.layer = 0;
        var volume = volGo.AddComponent<Volume>();
        volume.isGlobal = true;
        volume.priority = 1f;
        volume.weight = 1f;
        volume.sharedProfile = profile;
        EditorUtility.SetDirty(volume);
    }

    static VolumeProfile EnsureVolumeProfile()
    {
        Stl2Mesh.EnsureFolder("Assets/Settings");
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(VolumeProfilePath);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, VolumeProfilePath);
        }

        if (!profile.TryGet(out Tonemapping tonemapping)) tonemapping = profile.Add<Tonemapping>(true);
        tonemapping.active = true;
        tonemapping.mode.overrideState = true;
        tonemapping.mode.value = TonemappingMode.ACES;

        if (!profile.TryGet(out Bloom bloom)) bloom = profile.Add<Bloom>(true);
        bloom.active = true;
        bloom.threshold.overrideState = true;
        bloom.threshold.value = 1.05f;
        bloom.intensity.overrideState = true;
        bloom.intensity.value = 0.30f;
        bloom.scatter.overrideState = true;
        bloom.scatter.value = 0.65f;

        if (!profile.TryGet(out Vignette vignette)) vignette = profile.Add<Vignette>(true);
        vignette.active = true;
        vignette.color.overrideState = true;
        vignette.color.value = WorkshopPalette.DeepInk;
        vignette.intensity.overrideState = true;
        vignette.intensity.value = 0.22f;
        vignette.smoothness.overrideState = true;
        vignette.smoothness.value = 0.45f;

        if (!profile.TryGet(out ColorAdjustments colorAdj)) colorAdj = profile.Add<ColorAdjustments>(true);
        colorAdj.active = true;
        colorAdj.postExposure.overrideState = true;
        colorAdj.postExposure.value = 0.12f;
        colorAdj.contrast.overrideState = true;
        colorAdj.contrast.value = 6f;
        colorAdj.saturation.overrideState = true;
        colorAdj.saturation.value = 9f;

        if (!profile.TryGet(out WhiteBalance wb)) wb = profile.Add<WhiteBalance>(true);
        wb.active = true;
        wb.temperature.overrideState = true;
        wb.temperature.value = 9f;
        wb.tint.overrideState = true;
        wb.tint.value = 1.5f;

        EditorUtility.SetDirty(profile);
        AssetDatabase.SaveAssets();
        return profile;
    }

    #region Architecture & Backyard

    static void BuildArchitecture(Transform parent, WorkshopMaterialsBuilder.MaterialSet mats)
    {
        Transform arch = Empty("Architecture", parent);
        float width = MaxX - MinX;
        float depth = MaxZ - MinZ;
        float midX = (MinX + MaxX) * 0.5f;
        float midZ = (MinZ + MaxZ) * 0.5f;

        Box(arch, "WallSouth", new Vector3(midX, RoomHeight * 0.5f, MinZ - WallThickness * 0.5f),
            new Vector3(width + WallThickness * 2f, RoomHeight, WallThickness), mats.WallPlaster, true);
        Box(arch, "WallWest", new Vector3(MinX - WallThickness * 0.5f, RoomHeight * 0.5f, midZ),
            new Vector3(WallThickness, RoomHeight, depth), mats.WallPlaster, true);
        Box(arch, "WallEast", new Vector3(MaxX + WallThickness * 0.5f, RoomHeight * 0.5f, midZ),
            new Vector3(WallThickness, RoomHeight, depth), mats.WallPlaster, true);

        // North Wall with TWO real sunlit hopper window cutouts
        float northZ = MaxZ + WallThickness * 0.5f;
        const float winBottom = 2.05f;
        const float winTop = 2.75f;

        Box(arch, "WallNorth_Lower", new Vector3(midX, winBottom * 0.5f, northZ),
            new Vector3(width + WallThickness * 2f, winBottom, WallThickness), mats.WallPlaster, true);
        float headerH = RoomHeight - winTop;
        Box(arch, "WallNorth_Header", new Vector3(midX, winTop + headerH * 0.5f, northZ),
            new Vector3(width + WallThickness * 2f, headerH, WallThickness), mats.WallPlaster, true);

        float winH = winTop - winBottom;
        float winMidY = (winBottom + winTop) * 0.5f;
        AddNorthPillar(arch, "WallNorth_Left", MinX - WallThickness, -1.15f, winMidY, winH, northZ, mats.WallPlaster);
        AddNorthPillar(arch, "WallNorth_Mid", 0.85f, 1.55f, winMidY, winH, northZ, mats.WallPlaster);
        AddNorthPillar(arch, "WallNorth_Right", 3.35f, MaxX + WallThickness, winMidY, winH, northZ, mats.WallPlaster);

        BuildHopperWindow(arch, "HopperWindow_West", -1.15f, 0.85f, winBottom, winTop, MaxZ, mats);
        BuildHopperWindow(arch, "HopperWindow_East", 1.55f, 3.35f, winBottom, winTop, MaxZ, mats);

        // Warm wooden wainscoting + dado rail + baseboards + crown corner molding
        const float wainscotH = 0.96f;
        const float wainscotT = 0.025f;
        const float baseH = 0.11f;
        const float baseT = 0.036f;
        const float railH = 0.048f;
        const float railT = 0.048f;

        Box(arch, "Wainscot_North", new Vector3(midX, wainscotH * 0.5f, MaxZ - wainscotT * 0.5f), new Vector3(width, wainscotH, wainscotT), mats.WallWainscot, false);
        Box(arch, "DadoRail_North", new Vector3(midX, wainscotH + railH * 0.5f, MaxZ - railT * 0.5f), new Vector3(width, railH, railT), mats.WallTrim, false);
        Box(arch, "Baseboard_North", new Vector3(midX, baseH * 0.5f, MaxZ - baseT * 0.5f), new Vector3(width, baseH, baseT), mats.WallTrim, false);

        Box(arch, "Wainscot_South", new Vector3(midX, wainscotH * 0.5f, MinZ + wainscotT * 0.5f), new Vector3(width, wainscotH, wainscotT), mats.WallWainscot, false);
        Box(arch, "DadoRail_South", new Vector3(midX, wainscotH + railH * 0.5f, MinZ + railT * 0.5f), new Vector3(width, railH, railT), mats.WallTrim, false);
        Box(arch, "Baseboard_South", new Vector3(midX, baseH * 0.5f, MinZ + baseT * 0.5f), new Vector3(width, baseH, baseT), mats.WallTrim, false);

        Box(arch, "Wainscot_West", new Vector3(MinX + wainscotT * 0.5f, wainscotH * 0.5f, midZ), new Vector3(wainscotT, wainscotH, depth), mats.WallWainscot, false);
        Box(arch, "DadoRail_West", new Vector3(MinX + railT * 0.5f, wainscotH + railH * 0.5f, midZ), new Vector3(railT, railH, depth), mats.WallTrim, false);
        Box(arch, "Baseboard_West", new Vector3(MinX + baseT * 0.5f, baseH * 0.5f, midZ), new Vector3(baseT, baseH, depth), mats.WallTrim, false);

        Box(arch, "Wainscot_East", new Vector3(MaxX - wainscotT * 0.5f, wainscotH * 0.5f, midZ), new Vector3(wainscotT, wainscotH, depth), mats.WallWainscot, false);
        Box(arch, "DadoRail_East", new Vector3(MaxX - railT * 0.5f, wainscotH + railH * 0.5f, midZ), new Vector3(railT, railH, depth), mats.WallTrim, false);
        Box(arch, "Baseboard_East", new Vector3(MaxX - baseT * 0.5f, baseH * 0.5f, midZ), new Vector3(baseT, baseH, depth), mats.WallTrim, false);
    }

    static void AddNorthPillar(Transform parent, string name, float x0, float x1, float midY, float height, float z, Material mat)
    {
        float w = x1 - x0;
        Box(parent, name, new Vector3((x0 + x1) * 0.5f, midY, z), new Vector3(w, height, WallThickness), mat, true);
    }

    static void BuildHopperWindow(Transform parent, string name, float x0, float x1, float y0, float y1, float innerZ, WorkshopMaterialsBuilder.MaterialSet mats)
    {
        Transform win = Empty(name, parent);
        float w = x1 - x0;
        float h = y1 - y0;
        float cx = (x0 + x1) * 0.5f;
        float cy = (y0 + y1) * 0.5f;
        float frameZ = innerZ + WallThickness * 0.5f;

        Box(win, "Sill", new Vector3(cx, y0 + 0.02f, innerZ + 0.07f), new Vector3(w + 0.16f, 0.052f, 0.30f), mats.WallTrim, false);
        Box(win, "FrameTop", new Vector3(cx, y1 - 0.025f, frameZ), new Vector3(w, 0.052f, WallThickness + 0.025f), mats.WoodOakDark, false);
        Box(win, "FrameLeft", new Vector3(x0 + 0.025f, cy, frameZ), new Vector3(0.052f, h, WallThickness + 0.025f), mats.WoodOakDark, false);
        Box(win, "FrameRight", new Vector3(x1 - 0.025f, cy, frameZ), new Vector3(0.052f, h, WallThickness + 0.025f), mats.WoodOakDark, false);

        Box(win, "Mullion1", new Vector3(Mathf.Lerp(x0, x1, 0.333f), cy, frameZ), new Vector3(0.028f, h - 0.05f, 0.046f), mats.WoodOakDark, false);
        Box(win, "Mullion2", new Vector3(Mathf.Lerp(x0, x1, 0.666f), cy, frameZ), new Vector3(0.028f, h - 0.05f, 0.046f), mats.WoodOakDark, false);
        Box(win, "Transom", new Vector3(cx, cy, frameZ), new Vector3(w - 0.05f, 0.026f, 0.046f), mats.WoodOakDark, false);

        // Flush exterior window-well concrete apron resting directly on the backyard ground (Y = 2.00)
        Box(win, "ExteriorWellBase", new Vector3(cx, 2.015f, innerZ + WallThickness + 0.34f),
            new Vector3(w + 0.26f, 0.04f, 0.68f), mats.WallPlaster, false, false);

        // Airtight window pane collider so jumping on the workbench can never clip out the window
        ColliderVolume(win, "WindowGlassCollider", new Vector3(cx, cy, frameZ), new Vector3(w, h, WallThickness));

        // Soft edge-feathered warm afternoon sunbeam aligned with the Directional Light ray
        // (top edge anchored in the window opening, bottom streaming down & south into the room).
        Vector3 sunDir = Quaternion.Euler(48f, 168f, 0f) * Vector3.forward;
        Vector3 beamUp = -sunDir.normalized;
        Vector3 beamRight = Vector3.Cross(Vector3.up, sunDir).normalized;
        Vector3 beamForward = Vector3.Cross(beamRight, beamUp).normalized;
        const float shaftLen = 2.40f;

        GameObject shaft = GameObject.CreatePrimitive(PrimitiveType.Quad);
        shaft.name = "SunbeamShaft";
        shaft.transform.SetParent(win, false);
        shaft.transform.localPosition = new Vector3(cx, cy, innerZ + 0.02f) + sunDir * (shaftLen * 0.48f);
        shaft.transform.localRotation = Quaternion.LookRotation(beamForward, beamUp);
        shaft.transform.localScale = new Vector3(w * 0.92f, shaftLen, 1f);
        var sr = shaft.GetComponent<MeshRenderer>();
        sr.sharedMaterial = mats.SunShaft;
        sr.shadowCastingMode = ShadowCastingMode.Off;
        sr.receiveShadows = false;
        Collider sc = shaft.GetComponent<Collider>();
        if (sc != null) Object.DestroyImmediate(sc);
    }

    // Solid grounded subterranean earth embankment + sunlit backyard lawn (no floating slab!)
    // Wraps around all four outer basement walls from Y = -0.05 up to exterior ground level Y = 2.00.
    static void BuildSunlitBackyard(Transform parent, WorkshopMaterialsBuilder.MaterialSet mats)
    {
        Transform yard = Empty("SunlitBackyard", parent);

        const float groundY = 2.00f;
        const float soilBottomY = -0.05f;
        const float turfThickness = 0.12f;
        float soilTopY = groundY - turfThickness; // 1.88
        float soilH = soilTopY - soilBottomY;     // 1.93
        float soilMidY = (soilTopY + soilBottomY) * 0.5f;
        float turfMidY = groundY - turfThickness * 0.5f;

        float outerMinX = MinX - WallThickness; // -3.60
        float outerMaxX = MaxX + WallThickness; // +4.80
        float outerMinZ = MinZ - WallThickness; // -3.60
        float outerMaxZ = MaxZ + WallThickness; // +2.10
        float roomOuterW = outerMaxX - outerMinX; // 8.40
        float roomOuterMidX = (outerMinX + outerMaxX) * 0.5f; // 0.60

        const float padSide = 7.0f;
        const float padSouth = 5.5f;
        const float padNorth = 10.5f;
        float totalW = roomOuterW + padSide * 2f; // 22.40

        void GroundBlock(string blockName, float cx, float cz, float sx, float sz)
        {
            Box(yard, blockName + "_Earth", new Vector3(cx, soilMidY, cz), new Vector3(sx, soilH, sz), mats.SoilDark, false, false);
            Box(yard, blockName + "_Grass", new Vector3(cx, turfMidY, cz), new Vector3(sx, turfThickness, sz), mats.BackyardGrass, false, false);
        }

        // North backyard (full width, Z = 2.10 .. 12.60)
        GroundBlock("YardNorth", roomOuterMidX, outerMaxZ + padNorth * 0.5f, totalW, padNorth);
        // West embankment (X = -10.60 .. -3.60, Z = -9.10 .. +2.10)
        float sideDepth = (outerMaxZ - (outerMinZ - padSouth));
        float sideMidZ = (outerMaxZ + (outerMinZ - padSouth)) * 0.5f;
        GroundBlock("YardWest", outerMinX - padSide * 0.5f, sideMidZ, padSide, sideDepth);
        // East embankment (X = +4.80 .. +11.80, Z = -9.10 .. +2.10)
        GroundBlock("YardEast", outerMaxX + padSide * 0.5f, sideMidZ, padSide, sideDepth);
        // South embankment (between West & East, Z = -9.10 .. -3.60)
        GroundBlock("YardSouth", roomOuterMidX, outerMinZ - padSouth * 0.5f, roomOuterW, padSouth);

        // Sturdy wooden garden picket fence rooted cleanly at Y = 2.00 (rails matched to picket span!)
        const float fenceZ = 7.40f;
        const float fenceCenterX = 0.60f;
        const int halfPickets = 16;
        const float picketStep = 0.36f;
        float railSpan = halfPickets * 2 * picketStep + 0.16f;

        Box(yard, "GardenFenceRailTop", new Vector3(fenceCenterX, groundY + 1.05f, fenceZ + 0.05f), new Vector3(railSpan, 0.08f, 0.05f), mats.WorkbenchOak, false, false);
        Box(yard, "GardenFenceRailBot", new Vector3(fenceCenterX, groundY + 0.36f, fenceZ + 0.05f), new Vector3(railSpan, 0.08f, 0.05f), mats.WorkbenchOak, false, false);
        for (int i = -halfPickets; i <= halfPickets; i++)
        {
            Box(yard, "FencePicket_" + i, new Vector3(fenceCenterX + i * picketStep, groundY + 0.70f, fenceZ),
                new Vector3(0.24f, 1.40f, 0.04f), mats.WallWainscot, false, false);
        }
        // Sturdy square fence posts grounded into the lawn at regular intervals (including both ends)
        for (int p = -halfPickets; p <= halfPickets; p += 8)
        {
            Box(yard, "FencePost_" + p, new Vector3(fenceCenterX + p * picketStep, groundY + 0.74f, fenceZ + 0.09f),
                new Vector3(0.11f, 1.48f, 0.11f), mats.WoodOakDark, false, false);
        }

        // Two stylized Blender backyard trees rooted solidly ON TOP of the grass at Y = 2.00 behind the fence,
        // positioned so their lush leafy crowns frame cleanly inside both North hopper windows!
        GameObject t1 = SpawnModel("SM_BackyardTree", yard, "BackyardTree_West", new Vector3(-1.55f, groundY, 8.45f), Quaternion.Euler(0f, 28f, 0f), Vector3.one * 0.96f);
        SetCastShadows(t1, false);
        GameObject t2 = SpawnModel("SM_BackyardTree", yard, "BackyardTree_East", new Vector3(4.25f, groundY, 8.75f), Quaternion.Euler(0f, -45f, 0f), Vector3.one * 1.04f);
        SetCastShadows(t2, false);
    }

    static void BuildCeilingAndPendants(Transform parent, WorkshopMaterialsBuilder.MaterialSet mats)
    {
        Transform ceil = Empty("Ceiling", parent);
        float width = MaxX - MinX + WallThickness * 2f;
        float depth = MaxZ - MinZ + WallThickness * 2f;
        float midX = (MinX + MaxX) * 0.5f;
        float midZ = (MinZ + MaxZ) * 0.5f;

        Box(ceil, "CeilingSlab", new Vector3(midX, RoomHeight + 0.08f, midZ), new Vector3(width, 0.16f, depth), mats.CeilingPlaster, true);

        float[] beamZs = { -2.45f, -1.10f, 0.25f, 1.48f };
        for (int i = 0; i < beamZs.Length; i++)
        {
            Box(ceil, "Beam_" + i, new Vector3(midX, RoomHeight - 0.09f, beamZs[i]),
                new Vector3(MaxX - MinX, 0.18f, 0.14f), mats.CeilingBeam, false);
        }

        // Three handcrafted Blender domed enamel pendant lamps!
        BuildPendantLamp(ceil, "PendantLamp_Left", new Vector3(0.05f, RoomHeight - 0.16f, 0.25f), 2.3f, 7.5f);
        BuildPendantLamp(ceil, "PendantLamp_Right", new Vector3(2.35f, RoomHeight - 0.16f, 0.25f), 2.3f, 7.5f);
        BuildPendantLamp(ceil, "PendantLamp_Back", new Vector3(0.85f, RoomHeight - 0.16f, -2.45f), 1.4f, 6.2f);
    }

    static void BuildPendantLamp(Transform parent, string name, Vector3 ceilingAnchor, float intensity, float range)
    {
        Transform lamp = Empty(name, parent);
        lamp.position = ceilingAnchor;
        GameObject model = SpawnModel("SM_PendantLamp", lamp, "Mesh", Vector3.zero, Quaternion.identity, Vector3.one);
        SetCastShadows(model, false);

        var lightGo = new GameObject("Light");
        lightGo.transform.SetParent(lamp, false);
        lightGo.transform.localPosition = new Vector3(0f, -0.66f, 0f);
        var light = lightGo.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = WorkshopPalette.PendantLight;
        light.intensity = intensity;
        light.range = range;
        light.shadows = LightShadows.None;
    }

    static void BuildFloorRug(Transform parent, WorkshopMaterialsBuilder.MaterialSet mats)
    {
        GameObject rug = Box(parent, "WorkshopRug", new Vector3(0.80f, 0.004f, -0.55f),
            new Vector3(3.80f, 0.008f, 2.20f), mats.FloorRug, false, false);
        rug.GetComponent<MeshRenderer>().receiveShadows = true;
    }

    #endregion

    #region Workbenches & Reference Showcase

    static void StylePartsBinTable(Transform parent, Transform partsTable, WorkshopMaterialsBuilder.MaterialSet mats)
    {
        if (partsTable == null) return;

        Transform top = partsTable.Find("TableTop");
        if (top != null)
        {
            var r = top.GetComponent<MeshRenderer>();
            if (r != null) r.sharedMaterial = mats.WorkbenchOak;
        }
        foreach (Transform child in partsTable)
        {
            if (child.name == "Leg")
            {
                var r = child.GetComponent<MeshRenderer>();
                if (r != null) r.sharedMaterial = mats.MetalCharcoal;
            }
        }

        Transform dress = Empty("PartsTableDress", parent);
        Vector3 topPos = top != null ? top.position : new Vector3(0f, TableTopY, 1.15f);
        Vector3 topSize = top != null ? top.lossyScale : new Vector3(2.9f, 0.05f, 1.05f);

        // Flush sage silicone liner mat (no collider, no shadow cast)
        GameObject mat = Box(dress, "PartsSiliconeMat",
            new Vector3(topPos.x, TableSurfaceY + 0.0008f, topPos.z),
            new Vector3(topSize.x - 0.14f, 0.0016f, topSize.z - 0.14f), mats.PartsTrayMat, false, false);
        mat.GetComponent<MeshRenderer>().receiveShadows = true;

        // Steel structural apron frame & oak lower storage shelf
        Box(dress, "ApronFront", new Vector3(topPos.x, TableTopY - 0.055f, topPos.z - topSize.z * 0.42f),
            new Vector3(topSize.x - 0.24f, 0.055f, 0.035f), mats.MetalCharcoal, false);
        Box(dress, "LowerShelf", new Vector3(topPos.x, 0.20f, topPos.z),
            new Vector3(topSize.x - 0.28f, 0.035f, topSize.z - 0.24f), mats.WorkbenchOak, false);

        float shelfTop = 0.2175f;
        // Handcrafted Blender cardboard shipping boxes & Akro-style open-front organizer bins (front = -Z facing South)
        SpawnModel("SM_CardboardBox", dress, "LowerBox_1", new Vector3(topPos.x - 0.88f, shelfTop, topPos.z + 0.02f), Quaternion.Euler(0f, -4f, 0f), new Vector3(1.10f, 1.0f, 1.10f));
        SpawnModel("SM_CardboardBox", dress, "LowerBox_2", new Vector3(topPos.x - 0.24f, shelfTop, topPos.z - 0.03f), Quaternion.Euler(0f, 5f, 0f), new Vector3(0.98f, 0.90f, 1.0f));
        SpawnModel("SM_StorageBin", dress, "LowerBin_Sage", new Vector3(topPos.x + 0.42f, shelfTop, topPos.z), Quaternion.identity, Vector3.one);
        GameObject coralBin = SpawnModel("SM_StorageBin", dress, "LowerBin_Coral", new Vector3(topPos.x + 0.92f, shelfTop, topPos.z), Quaternion.identity, Vector3.one);
        SwapMaterial(coralBin, "Mat_SageFridge", mats.FilamentCoral);
    }

    static void DressAssemblyTable(Transform parent, Transform assemblyTable, WorkshopMaterialsBuilder.MaterialSet mats)
    {
        if (assemblyTable == null) return;

        Transform top = assemblyTable.Find("TableTop");
        if (top != null)
        {
            var r = top.GetComponent<MeshRenderer>();
            if (r != null) r.sharedMaterial = mats.WorkbenchOak;
        }
        foreach (Transform child in assemblyTable)
        {
            if (child.name == "Leg")
            {
                var r = child.GetComponent<MeshRenderer>();
                if (r != null) r.sharedMaterial = mats.MetalCharcoal;
            }
        }

        Vector3 center = assemblyTable.position; // (2.30, 0, 1.15)
        Transform dress = Empty("AssemblyTableDress", parent);

        // Printed cutting/assembly mat centered under SpawnPoint
        GameObject cutMat = Box(dress, "AssemblyCuttingMat",
            new Vector3(center.x, TableSurfaceY + 0.001f, center.z - 0.04f),
            new Vector3(1.06f, 0.002f, 0.68f), mats.AssemblyMat, false, false);
        cutMat.GetComponent<MeshRenderer>().receiveShadows = true;

        // Steel apron & oak lower shelf
        Box(dress, "ApronFront", new Vector3(center.x, TableTopY - 0.055f, center.z - 0.44f),
            new Vector3(1.30f, 0.055f, 0.035f), mats.MetalCharcoal, false);
        Box(dress, "LowerShelf", new Vector3(center.x, 0.20f, center.z),
            new Vector3(1.28f, 0.035f, 0.80f), mats.WorkbenchOak, false);

        float shelfTop = 0.2175f;
        // Handcrafted Blender Metal Toolbox & Spare Filament Spool under Assembly Workbench (front = -Z)
        SpawnModel("SM_MetalToolbox", dress, "RedToolbox", new Vector3(center.x - 0.26f, shelfTop, center.z - 0.04f), Quaternion.Euler(0f, -8f, 0f), Vector3.one);
        SpawnModel("SM_FilamentSpool", dress, "SpareSpool_Amber", new Vector3(center.x + 0.30f, shelfTop, center.z + 0.05f), Quaternion.Euler(0f, 20f, 0f), Vector3.one);

        // Handcrafted Front Workbench Vise mounted cleanly onto front-left edge of Assembly Workbench (front = -Z)!
        SpawnModel("SM_WorkbenchVise", dress, "WorkbenchVise", new Vector3(center.x - 0.52f, TableTopY - 0.01f, center.z - 0.525f), Quaternion.identity, Vector3.one * 0.95f);

        // Handcrafted Articulated Architect Desk Lamp at back-right corner reaching diagonally over cutting mat!
        Transform lampRoot = Empty("WorkbenchDeskLamp", dress);
        lampRoot.position = new Vector3(center.x + 0.60f, TableSurfaceY, center.z + 0.38f);
        lampRoot.rotation = Quaternion.Euler(0f, 45f, 0f);
        SpawnModel("SM_ArchitectDeskLamp", lampRoot, "Mesh", Vector3.zero, Quaternion.identity, Vector3.one * 1.05f);

        var spotGo = new GameObject("DeskLampSpot");
        spotGo.transform.SetParent(lampRoot, false);
        spotGo.transform.localPosition = new Vector3(0f, 0.44f, -0.22f);
        spotGo.transform.LookAt(new Vector3(center.x, TableSurfaceY + 0.04f, center.z - 0.02f));
        var spot = spotGo.AddComponent<Light>();
        spot.type = LightType.Spot;
        spot.color = WorkshopPalette.DeskLampLight;
        spot.intensity = 1.35f;
        spot.range = 2.6f;
        spot.spotAngle = 88f;
        spot.innerSpotAngle = 46f;
        spot.shadows = LightShadows.None;

        // Compact Soldering Station tucked neatly along the back edge with front dial facing South!
        SpawnModel("SM_SolderingStation", dress, "SolderingStation",
            new Vector3(center.x + 0.02f, TableSurfaceY, center.z + 0.36f), Quaternion.identity, Vector3.one * 0.95f);

        // Cozy 4-legged wooden workshop drafting stool tucked playfully beside the front-right corner!
        GameObject stool = SpawnModel("SM_WorkshopStool", dress, "WorkshopStool",
            new Vector3(center.x + 0.78f, 0f, center.z - 0.78f), Quaternion.Euler(0f, 22f, 0f), Vector3.one);
        ColliderVolume(stool.transform, "StoolCollider", new Vector3(0f, 0.28f, 0f), new Vector3(0.40f, 0.56f, 0.40f));
    }

    static void BuildDisplayPedestalAndPlaceReferenceArm(Transform parent, Transform referenceArm, WorkshopMaterialsBuilder.MaterialSet mats)
    {
        const float pedX = 3.84f;
        const float pedZ = 1.24f;
        const float padTopY = 0.895f;

        Transform ped = Empty("ReferenceDisplayStand", parent);
        ped.position = new Vector3(pedX, 0f, pedZ);

        // Handcrafted Blender Oak Shaker Display Cabinet with brass pulls & plaque facing South (-Z)!
        SpawnModel("SM_DisplayCabinet", ped, "CabinetMesh", Vector3.zero, Quaternion.identity, Vector3.one);
        ColliderVolume(ped, "CabinetCollider", new Vector3(0f, 0.44f, 0f), new Vector3(0.82f, 0.88f, 0.76f));

        // Place the existing SO101_Assembled cleanly on top of the display pad with identity rotation!
        if (referenceArm != null)
        {
            referenceArm.rotation = Quaternion.identity;
            float lowest = float.MaxValue;
            foreach (Renderer r in referenceArm.GetComponentsInChildren<Renderer>(true))
            {
                lowest = Mathf.Min(lowest, r.bounds.min.y - referenceArm.position.y);
            }
            if (lowest == float.MaxValue) lowest = -0.016f;
            referenceArm.position = new Vector3(pedX, padTopY - lowest, pedZ);
        }
    }

    #endregion

    #region Cozy Workshop Stations & Props

    static void BuildNorthWallPegboardAndShelves(Transform parent, WorkshopMaterialsBuilder.MaterialSet mats)
    {
        Transform wallProps = Empty("NorthWallProps", parent);
        float wallFaceZ = MaxZ - 0.02f;

        // Large framed sage pegboard spanning behind both workbenches
        float pegCenterX = 0.80f;
        float pegCenterY = 1.48f;
        float pegW = 4.40f;
        float pegH = 0.84f;
        Box(wallProps, "PegboardPanel", new Vector3(pegCenterX, pegCenterY, wallFaceZ - 0.015f),
            new Vector3(pegW, pegH, 0.025f), mats.Pegboard, false);
        Box(wallProps, "PegFrameTop", new Vector3(pegCenterX, pegCenterY + pegH * 0.5f + 0.018f, wallFaceZ - 0.02f), new Vector3(pegW + 0.07f, 0.036f, 0.04f), mats.WoodOakDark, false);
        Box(wallProps, "PegFrameBot", new Vector3(pegCenterX, pegCenterY - pegH * 0.5f - 0.018f, wallFaceZ - 0.02f), new Vector3(pegW + 0.07f, 0.036f, 0.04f), mats.WoodOakDark, false);
        Box(wallProps, "PegFrameLeft", new Vector3(pegCenterX - pegW * 0.5f - 0.018f, pegCenterY, wallFaceZ - 0.02f), new Vector3(0.036f, pegH, 0.04f), mats.WoodOakDark, false);
        Box(wallProps, "PegFrameRight", new Vector3(pegCenterX + pegW * 0.5f + 0.018f, pegCenterY, wallFaceZ - 0.02f), new Vector3(0.036f, pegH, 0.04f), mats.WoodOakDark, false);

        // Upright SO-101 Blueprint directly above the Assembly Table
        GameObject bp = Box(wallProps, "BlueprintSheet", new Vector3(2.26f, 1.50f, wallFaceZ - 0.032f),
            new Vector3(0.68f, 0.50f, 0.006f), mats.Blueprint, false, false);
        bp.transform.localRotation = Quaternion.Euler(0f, 0f, 180f);
        Sphere(wallProps, "PinTL", new Vector3(1.96f, 1.71f, wallFaceZ - 0.038f), Vector3.one * 0.022f, mats.BrassAccent, false, false);
        Sphere(wallProps, "PinTR", new Vector3(2.56f, 1.71f, wallFaceZ - 0.038f), Vector3.one * 0.022f, mats.BrassAccent, false, false);

        // Handcrafted Blender fluted Screwdrivers hanging on pegboard
        SpawnModel("SM_Screwdriver", wallProps, "Screwdriver_Terra", new Vector3(-0.98f, 1.54f, wallFaceZ - 0.048f), Quaternion.identity, Vector3.one * 1.15f);
        GameObject sd2 = SpawnModel("SM_Screwdriver", wallProps, "Screwdriver_Amber", new Vector3(-0.80f, 1.52f, wallFaceZ - 0.048f), Quaternion.identity, Vector3.one * 1.05f);
        SwapMaterial(sd2, "Mat_Terracotta", mats.FilamentAmber);
        GameObject sd3 = SpawnModel("SM_Screwdriver", wallProps, "Screwdriver_Sky", new Vector3(-0.62f, 1.56f, wallFaceZ - 0.048f), Quaternion.identity, Vector3.one * 1.20f);
        SwapMaterial(sd3, "Mat_Terracotta", mats.FilamentSky);

        // Handcrafted Blender forged open-end Wrenches hanging on pegboard
        SpawnModel("SM_Wrench", wallProps, "Wrench_L", new Vector3(-0.18f, 1.52f, wallFaceZ - 0.045f), Quaternion.identity, Vector3.one * 1.15f);
        SpawnModel("SM_Wrench", wallProps, "Wrench_M", new Vector3(-0.02f, 1.53f, wallFaceZ - 0.045f), Quaternion.identity, Vector3.one * 0.98f);
        SpawnModel("SM_Wrench", wallProps, "Wrench_S", new Vector3( 0.13f, 1.54f, wallFaceZ - 0.045f), Quaternion.identity, Vector3.one * 0.84f);

        // Pegboard mini-shelf with handcrafted Blender parts jars & mini Akro bin
        Box(wallProps, "PegMiniShelf", new Vector3(0.95f, 1.24f, wallFaceZ - 0.11f), new Vector3(0.94f, 0.028f, 0.18f), mats.WorkbenchOak, false);
        SpawnModel("SM_PartsJar", wallProps, "PartsJar_1", new Vector3(0.66f, 1.254f, wallFaceZ - 0.11f), Quaternion.identity, Vector3.one);
        GameObject jar2 = SpawnModel("SM_PartsJar", wallProps, "PartsJar_2", new Vector3(0.82f, 1.254f, wallFaceZ - 0.11f), Quaternion.identity, Vector3.one * 0.92f);
        SwapMaterial(jar2, "Mat_Terracotta", mats.BrassAccent);
        GameObject miniBin = SpawnModel("SM_StorageBin", wallProps, "PegMiniBin", new Vector3(1.16f, 1.254f, wallFaceZ - 0.11f), Quaternion.identity, new Vector3(0.65f, 0.52f, 0.38f));
        SwapMaterial(miniBin, "Mat_SageFridge", mats.FilamentMint);

        // Upper oak filament shelf above Display Pedestal with 5 Blender spoked filament spools!
        Box(wallProps, "FilamentShelf", new Vector3(3.84f, 1.72f, wallFaceZ - 0.16f), new Vector3(1.22f, 0.036f, 0.28f), mats.WorkbenchOak, false);
        Box(wallProps, "ShelfBracketL", new Vector3(3.38f, 1.62f, wallFaceZ - 0.12f), new Vector3(0.035f, 0.16f, 0.20f), mats.MetalCharcoal, false);
        Box(wallProps, "ShelfBracketR", new Vector3(4.30f, 1.62f, wallFaceZ - 0.12f), new Vector3(0.035f, 0.16f, 0.20f), mats.MetalCharcoal, false);

        Material[] spoolColors = { mats.FilamentAmber, mats.FilamentCoral, mats.FilamentMint, mats.FilamentSky, mats.FilamentCream };
        for (int i = 0; i < spoolColors.Length; i++)
        {
            GameObject sp = SpawnModel("SM_FilamentSpool", wallProps, "Spool_" + i,
                new Vector3(3.40f + i * 0.22f, 1.738f, wallFaceZ - 0.16f), Quaternion.identity, Vector3.one);
            SwapMaterial(sp, "Mat_FilamentAmber", spoolColors[i]);
        }
    }

    static void BuildWestWallPcAndPrinter(Transform parent, WorkshopMaterialsBuilder.MaterialSet mats)
    {
        Transform west = Empty("WestWall_PcAndPrinter", parent);

        // 1. Cozy Computer Desk
        Transform desk = Empty("PcDeskStation", west);
        desk.position = new Vector3(MinX + 0.44f, 0f, -0.58f);

        Box(desk, "DeskTop", new Vector3(0f, 0.74f, 0f), new Vector3(0.84f, 0.045f, 1.54f), mats.WorkbenchOak, false);
        ColliderVolume(desk, "DeskCollider", new Vector3(0f, 0.38f, 0f), new Vector3(0.84f, 0.76f, 1.54f));
        // Handcrafted 3-drawer oak chest under desk (front facing East +X = -90 deg) + steel legs on the far side!
        SpawnModel("SM_WorkbenchDrawers", desk, "DrawerChest", new Vector3(0f, 0f, -0.48f), Quaternion.Euler(0f, -90f, 0f), Vector3.one);
        Box(desk, "LegFront", new Vector3(0.35f, 0.36f, 0.68f), new Vector3(0.055f, 0.72f, 0.055f), mats.MetalCharcoal, false);
        Box(desk, "LegBack", new Vector3(-0.35f, 0.36f, 0.68f), new Vector3(0.055f, 0.72f, 0.055f), mats.MetalCharcoal, false);

        // Handcrafted Blender Retro PC Set (Monitor + Tower + Mechanical Keyboard + Mouse & Pad!) facing East (+X = -90 deg)
        SpawnModel("SM_RetroPCSet", desk, "RetroPCSet", new Vector3(-0.04f, 0.763f, -0.04f), Quaternion.Euler(0f, -90f, 0f), Vector3.one);
        // Stoneware coffee mug & lush leafy potted plant on PC Desk!
        SpawnModel("SM_CeramicMug", desk, "DeskCoffeeMug", new Vector3(0.18f, 0.763f, 0.48f), Quaternion.Euler(0f, 130f, 0f), Vector3.one);
        SpawnModel("SM_PottedPlant", desk, "DeskPlant", new Vector3(-0.18f, 0.763f, 0.56f), Quaternion.Euler(0f, 25f, 0f), Vector3.one * 0.90f);

        // Handcrafted Blender Ergonomic 5-Star Office Swivel Chair facing the PC desk (casually angled ~22 deg)!
        GameObject chair = SpawnModel("SM_OfficeChair", west, "DeskChair",
            new Vector3(MinX + 1.24f, 0f, -0.52f), Quaternion.Euler(0f, 68f, 0f), Vector3.one);
        ColliderVolume(chair.transform, "ChairCollider", new Vector3(0f, 0.45f, 0f), new Vector3(0.56f, 0.90f, 0.56f));

        // Framed cork/maker board above PC Desk
        Box(west, "PcWallFrame", new Vector3(MinX + 0.03f, 1.72f, -0.58f), new Vector3(0.03f, 0.72f, 1.20f), mats.WoodOakDark, false);
        Box(west, "PcWallBoard", new Vector3(MinX + 0.048f, 1.72f, -0.58f), new Vector3(0.014f, 0.64f, 1.12f), mats.BoxCardboard, false);
        Box(west, "PcStickyNote1", new Vector3(MinX + 0.060f, 1.84f, -0.82f), new Vector3(0.006f, 0.16f, 0.16f), mats.FilamentAmber, false, false);
        Box(west, "PcStickyNote2", new Vector3(MinX + 0.060f, 1.80f, -0.58f), new Vector3(0.006f, 0.22f, 0.28f), mats.CreamPaper, false, false);
        Box(west, "PcStickyNote3", new Vector3(MinX + 0.060f, 1.56f, -0.72f), new Vector3(0.006f, 0.16f, 0.20f), mats.FilamentMint, false, false);
        Box(west, "PcMiniPoster", new Vector3(MinX + 0.060f, 1.70f, -0.24f), new Vector3(0.006f, 0.42f, 0.30f), mats.Blueprint, false, false);

        // 2. Handcrafted Beveled 3D Printer Stand Cabinet + Blender FDM 3D Printer facing East (+X = -90 deg)!
        Transform printerStation = Empty("Printer3DStation", west);
        printerStation.position = new Vector3(MinX + 0.42f, 0f, 0.96f);
        SpawnModel("SM_PrinterCabinet", printerStation, "PrinterCabinet", Vector3.zero, Quaternion.Euler(0f, -90f, 0f), Vector3.one);
        ColliderVolume(printerStation, "PrinterCabinetCollider", new Vector3(0f, 0.38f, 0f), new Vector3(0.78f, 0.76f, 0.80f));
        // Spare filament spools tucked inside the printer cabinet's open lower cubby (deck at Y = 0.172)
        GameObject cubbySpool1 = SpawnModel("SM_FilamentSpool", printerStation, "CubbySpool_Sky", new Vector3(0.04f, 0.172f, -0.14f), Quaternion.Euler(0f, 80f, 0f), Vector3.one * 0.95f);
        SwapMaterial(cubbySpool1, "Mat_FilamentAmber", mats.FilamentSky);
        GameObject cubbySpool2 = SpawnModel("SM_FilamentSpool", printerStation, "CubbySpool_Coral", new Vector3(0.04f, 0.172f, 0.12f), Quaternion.Euler(0f, 95f, 0f), Vector3.one * 0.95f);
        SwapMaterial(cubbySpool2, "Mat_FilamentAmber", mats.FilamentCoral);
        SpawnModel("SM_Printer3D", printerStation, "Printer3D", new Vector3(0.02f, 0.761f, 0f), Quaternion.Euler(0f, -90f, 0f), Vector3.one);
    }

    static void BuildEastWallStorageAndTestBench(Transform parent, WorkshopMaterialsBuilder.MaterialSet mats)
    {
        Transform east = Empty("EastWall_StorageAndTestBench", parent);

        // 1. Tall Oak Storage Rack stocked with handcrafted Blender boxes, Akro bins & spools!
        Transform rack = Empty("StorageRack", east);
        rack.position = new Vector3(MaxX - 0.34f, 0f, -0.35f);
        ColliderVolume(rack, "RackCollider", new Vector3(0f, 1.05f, 0f), new Vector3(0.58f, 2.10f, 1.48f));

        for (int i = 0; i < 4; i++)
        {
            float px = i < 2 ? -0.25f : 0.25f;
            float pz = i % 2 == 0 ? -0.68f : 0.68f;
            Box(rack, "Post_" + i, new Vector3(px, 1.05f, pz), new Vector3(0.045f, 2.10f, 0.045f), mats.MetalCharcoal, false);
        }
        float[] shelfYs = { 0.25f, 0.82f, 1.38f, 1.94f };
        for (int s = 0; s < shelfYs.Length; s++)
        {
            Box(rack, "Shelf_" + s, new Vector3(0f, shelfYs[s], 0f), new Vector3(0.54f, 0.035f, 1.42f), mats.WorkbenchOak, false);
        }

        // Shelf 0 (Y=0.268) — fronts facing West (-X = +90 deg)
        SpawnModel("SM_CardboardBox", rack, "ShelfBox_1", new Vector3(0f, 0.268f, -0.36f), Quaternion.Euler(0f, 90f, 0f), Vector3.one);
        SpawnModel("SM_StorageBin", rack, "ShelfBin_1", new Vector3(0f, 0.268f, 0.30f), Quaternion.Euler(0f, 90f, 0f), Vector3.one);
        // Shelf 1 (Y=0.838)
        SpawnModel("SM_CardboardBox", rack, "ShelfBox_2", new Vector3(0f, 0.838f, -0.32f), Quaternion.Euler(0f, 96f, 0f), new Vector3(0.95f, 0.90f, 0.95f));
        GameObject binTerra = SpawnModel("SM_StorageBin", rack, "ShelfBin_Terra", new Vector3(0f, 0.838f, 0.28f), Quaternion.Euler(0f, 90f, 0f), new Vector3(0.92f, 0.92f, 0.92f));
        SwapMaterial(binTerra, "Mat_SageFridge", mats.Terracotta);
        // Shelf 2 (Y=1.398)
        GameObject binCream = SpawnModel("SM_StorageBin", rack, "ShelfBin_Cream", new Vector3(0f, 1.398f, -0.22f), Quaternion.Euler(0f, 90f, 0f), new Vector3(0.90f, 0.85f, 0.90f));
        SwapMaterial(binCream, "Mat_SageFridge", mats.CreamPaper);
        GameObject spMint = SpawnModel("SM_FilamentSpool", rack, "RackSpool_Mint", new Vector3(0f, 1.398f, 0.28f), Quaternion.Euler(0f, 90f, 0f), Vector3.one);
        SwapMaterial(spMint, "Mat_FilamentAmber", mats.FilamentMint);
        GameObject spCoral = SpawnModel("SM_FilamentSpool", rack, "RackSpool_Coral", new Vector3(0f, 1.398f, 0.48f), Quaternion.Euler(0f, 90f, 0f), Vector3.one);
        SwapMaterial(spCoral, "Mat_FilamentAmber", mats.FilamentCoral);
        // Shelf 3 (Y=1.958)
        SpawnModel("SM_CardboardBox", rack, "TopShelfBox_1", new Vector3(0f, 1.958f, -0.28f), Quaternion.Euler(0f, 88f, 0f), Vector3.one);
        GameObject binSky = SpawnModel("SM_StorageBin", rack, "TopShelfBin_Sky", new Vector3(0f, 1.958f, 0.30f), Quaternion.Euler(0f, 90f, 0f), Vector3.one);
        SwapMaterial(binSky, "Mat_SageFridge", mats.FilamentSky);

        // 2. Side Physics Test Table (preview for Milestone 4's Pick & Place challenges + vintage Oscilloscope!)
        Transform testBench = Empty("PhysicsTestSideBench", east);
        testBench.position = new Vector3(MaxX - 0.46f, 0f, -2.02f);
        Box(testBench, "Top", new Vector3(0f, 0.74f, 0f), new Vector3(0.82f, 0.045f, 1.18f), mats.WorkbenchOak, false);
        ColliderVolume(testBench, "Collider", new Vector3(0f, 0.38f, 0f), new Vector3(0.82f, 0.76f, 1.18f));
        for (int i = 0; i < 4; i++)
        {
            float lx = i < 2 ? -0.34f : 0.34f;
            float lz = i % 2 == 0 ? -0.50f : 0.50f;
            Box(testBench, "Leg_" + i, new Vector3(lx, 0.36f, lz), new Vector3(0.055f, 0.72f, 0.055f), mats.MetalCharcoal, false);
        }
        Box(testBench, "TestMat", new Vector3(0f, 0.765f, 0f), new Vector3(0.68f, 0.004f, 0.96f), mats.AssemblyMat, false, false);
        Box(testBench, "TestBlock_Amber", new Vector3(-0.08f, 0.798f, -0.22f), Vector3.one * 0.06f, mats.FilamentAmber, false);
        Box(testBench, "TestBlock_Coral", new Vector3(0.04f, 0.798f, -0.10f), Vector3.one * 0.06f, mats.FilamentCoral, false);
        Box(testBench, "TestBlock_Mint", new Vector3(-0.04f, 0.798f, 0.02f), Vector3.one * 0.06f, mats.FilamentMint, false);
        Box(testBench, "TargetTray", new Vector3(0.02f, 0.785f, 0.30f), new Vector3(0.28f, 0.036f, 0.24f), mats.WoodOakDark, false);
        // Vintage benchtop oscilloscope perched at back-right corner facing into the workshop!
        SpawnModel("SM_Oscilloscope", testBench, "BenchOscilloscope", new Vector3(0.18f, 0.765f, -0.36f), Quaternion.Euler(0f, 108f, 0f), Vector3.one);
    }

    static void BuildSouthWallStairsAndKitchenette(Transform parent, WorkshopMaterialsBuilder.MaterialSet mats)
    {
        Transform south = Empty("SouthWall_StairsAndKitchenette", parent);

        // 1. Cozy Wooden Basement Stairs
        Transform stairs = Empty("BasementStairs", south);
        const float stairX = MinX + 0.62f;
        const float stairW = 1.04f;
        const int steps = 6;
        for (int i = 0; i < steps; i++)
        {
            float treadH = 0.21f * (i + 1);
            float sz = -1.68f - i * 0.22f;
            Box(stairs, "Step_" + i, new Vector3(stairX, treadH * 0.5f, sz), new Vector3(stairW, treadH, 0.23f), mats.WoodOakDark, true);
            Box(stairs, "TreadCap_" + i, new Vector3(stairX, treadH + 0.012f, sz), new Vector3(stairW + 0.02f, 0.024f, 0.24f), mats.WorkbenchOak, false);
        }
        Box(stairs, "TopLanding", new Vector3(stairX, 0.70f, -3.16f), new Vector3(stairW, 1.40f, 0.48f), mats.WoodOakDark, true);
        Box(stairs, "TopLandingCap", new Vector3(stairX, 1.412f, -3.16f), new Vector3(stairW + 0.02f, 0.024f, 0.48f), mats.WorkbenchOak, false);

        Vector3 railStart = new Vector3(stairX + stairW * 0.5f + 0.04f, 0.96f, -1.62f);
        Vector3 railEnd = new Vector3(stairX + stairW * 0.5f + 0.04f, 2.22f, -3.02f);
        Vector3 railVec = railEnd - railStart;
        GameObject rail = Box(stairs, "Handrail", (railStart + railEnd) * 0.5f,
            new Vector3(0.055f, 0.055f, railVec.magnitude), mats.WorkbenchOak, false);
        rail.transform.localRotation = Quaternion.LookRotation(railVec.normalized);
        Box(stairs, "RailPostLow", new Vector3(railStart.x, 0.50f, railStart.z), new Vector3(0.065f, 1.00f, 0.065f), mats.WoodOakDark, false);
        Box(stairs, "RailPostTop", new Vector3(railEnd.x, 1.82f, railEnd.z), new Vector3(0.065f, 0.86f, 0.065f), mats.WoodOakDark, false);

        // Handcrafted Blender 4-pane paneled Basement Door at top of stairs facing North (+Z = 180 deg)!
        SpawnModel("SM_BasementDoor", stairs, "UpstairsDoor", new Vector3(stairX, 1.41f, MinZ + 0.055f), Quaternion.Euler(0f, 180f, 0f), Vector3.one);

        // Cozy South Wall Engineering Bookshelf between stairs and kitchenette (facing North +Z = 180 deg)
        SpawnModel("SM_WallBookshelf", south, "SouthWallBookshelf", new Vector3(-0.75f, 1.48f, MinZ + 0.13f), Quaternion.Euler(0f, 180f, 0f), Vector3.one);

        // 2. Cozy Basement Snack Counter / Kitchenette (stocked with handcrafted Blender appliances!)
        Transform kitchen = Empty("KitchenetteStation", south);
        kitchen.position = new Vector3(1.85f, 0f, MinZ + 0.38f);

        // Handcrafted Rounded Retro Smeg-Style Mini-Fridge facing North (+Z = 180 deg) + Potted Plant on top!
        GameObject fridge = SpawnModel("SM_RetroMiniFridge", kitchen, "RetroMiniFridge", new Vector3(-1.14f, 0f, 0f), Quaternion.Euler(0f, 180f, 0f), Vector3.one);
        ColliderVolume(fridge.transform, "FridgeCollider", new Vector3(0f, 0.58f, 0f), new Vector3(0.60f, 1.16f, 0.64f));
        SpawnModel("SM_PottedPlant", kitchen, "FridgePlant", new Vector3(-1.14f, 1.148f, -0.02f), Quaternion.Euler(0f, 40f, 0f), Vector3.one);

        // Handcrafted Shaker Kitchenette Counter with bullnose oak top, stainless sink + gooseneck faucet & burner (facing North +Z = 180 deg)!
        SpawnModel("SM_KitchenCounter", kitchen, "KitchenCounter", new Vector3(0.18f, 0f, 0f), Quaternion.Euler(0f, 180f, 0f), Vector3.one);
        ColliderVolume(kitchen, "CounterCollider", new Vector3(0.18f, 0.44f, 0f), new Vector3(1.94f, 0.88f, 0.70f));

        const float counterTopY = 0.885f;
        // Handcrafted Blender Gooseneck Kettle (perched right on induction burner), Saucepan Set, Mugs & Cutting Board
        // Note: sink sits at local X = -0.46 (kept completely clear!), induction burner at local X = +0.40.
        SpawnModel("SM_GooseneckKettle", kitchen, "GooseneckKettle", new Vector3(0.40f, 0.912f, 0.02f), Quaternion.Euler(0f, 160f, 0f), Vector3.one);
        SpawnModel("SM_SaucepanSet", kitchen, "SaucepanSet", new Vector3(0.86f, counterTopY, -0.02f), Quaternion.Euler(0f, 188f, 0f), Vector3.one * 0.92f);
        SpawnModel("SM_CeramicMug", kitchen, "KitchenMug_1", new Vector3(-0.04f, counterTopY, 0.14f), Quaternion.Euler(0f, 45f, 0f), Vector3.one);
        GameObject mug2 = SpawnModel("SM_CeramicMug", kitchen, "KitchenMug_2", new Vector3(0.09f, counterTopY, 0.16f), Quaternion.Euler(0f, 150f, 0f), Vector3.one);
        SwapMaterial(mug2, "Mat_MugCeramic", mats.FilamentAmber);

        // Upper kitchen shelf with Blender Parts Jars, Potted Plant & Recipe Book
        Box(kitchen, "KitchenShelf", new Vector3(0.18f, 1.62f, -0.18f), new Vector3(1.70f, 0.036f, 0.26f), mats.WorkbenchOak, false);
        SpawnModel("SM_PartsJar", kitchen, "SpiceJar_1", new Vector3(-0.38f, 1.638f, -0.18f), Quaternion.identity, Vector3.one);
        GameObject sjar2 = SpawnModel("SM_PartsJar", kitchen, "SpiceJar_2", new Vector3(-0.22f, 1.638f, -0.18f), Quaternion.identity, Vector3.one * 0.90f);
        SwapMaterial(sjar2, "Mat_Terracotta", mats.SageFridge);
        SpawnModel("SM_PottedPlant", kitchen, "ShelfPlant", new Vector3(0.28f, 1.638f, -0.18f), Quaternion.Euler(0f, 70f, 0f), Vector3.one * 0.72f);
        Box(kitchen, "RecipeBook", new Vector3(0.78f, 1.74f, -0.18f), new Vector3(0.05f, 0.22f, 0.18f), mats.FilamentMint, false);

        // Handcrafted Blender Vintage Brass Wall Clock above kitchenette facing North (+Z = 180 deg)!
        SpawnModel("SM_WallClock", kitchen, "WorkshopWallClock", new Vector3(-0.46f, 2.24f, -0.33f), Quaternion.Euler(0f, 180f, 0f), Vector3.one);
    }

    #endregion

    #region Model & Primitive Helpers

    static GameObject SpawnModel(string modelName, Transform parent, string instanceName, Vector3 localPos, Quaternion localRot, Vector3 localScale)
    {
        string path = WorkshopMaterialsBuilder.ModelsFolder + "/" + modelName + ".fbx";
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
        if (prefab == null)
        {
            Debug.LogError("[Workshop] Missing Blender model: " + path);
            var fallback = new GameObject(instanceName);
            fallback.transform.SetParent(parent, false);
            return fallback;
        }
        var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        instance.name = instanceName;
        instance.transform.SetParent(parent, false);
        instance.transform.localPosition = localPos;
        instance.transform.localRotation = localRot;
        instance.transform.localScale = localScale;
        foreach (Collider c in instance.GetComponentsInChildren<Collider>(true))
            Object.DestroyImmediate(c);
        return instance;
    }

    static void SwapMaterial(GameObject root, string targetMatName, Material replacement)
    {
        if (root == null || replacement == null) return;
        foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            Material[] shared = r.sharedMaterials;
            bool changed = false;
            for (int i = 0; i < shared.Length; i++)
            {
                if (shared[i] != null && shared[i].name.StartsWith(targetMatName))
                {
                    shared[i] = replacement;
                    changed = true;
                }
            }
            if (changed) r.sharedMaterials = shared;
        }
    }

    static void SetCastShadows(GameObject root, bool cast)
    {
        if (root == null) return;
        foreach (MeshRenderer r in root.GetComponentsInChildren<MeshRenderer>(true))
            r.shadowCastingMode = cast ? ShadowCastingMode.On : ShadowCastingMode.Off;
    }

    static Transform Empty(string name, Transform parent)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        return go.transform;
    }

    static void ColliderVolume(Transform parent, string name, Vector3 localPos, Vector3 size)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        var box = go.AddComponent<BoxCollider>();
        box.size = size;
    }

    static GameObject Box(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat, bool keepCollider, bool castShadows = true)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        if (!keepCollider)
        {
            Collider c = go.GetComponent<Collider>();
            if (c != null) Object.DestroyImmediate(c);
        }
        return go;
    }

    static GameObject Sphere(Transform parent, string name, Vector3 localPos, Vector3 scale, Material mat, bool keepCollider, bool castShadows = true)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = scale;
        var r = go.GetComponent<MeshRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        if (!keepCollider)
        {
            Collider c = go.GetComponent<Collider>();
            if (c != null) Object.DestroyImmediate(c);
        }
        return go;
    }

    #endregion
}
