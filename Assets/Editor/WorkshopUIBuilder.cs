using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

// Configures UI Toolkit assets (SVG Preserve Viewport, ThemeStyleSheet, PanelSettings)
// and creates the AssemblyUI GameObject with UIDocument + GameStateManager + AssemblyUI.
public static class WorkshopUIBuilder
{
    public const string UiFolder = "Assets/UI";
    public const string IconsFolder = "Assets/UI/Icons";
    public const string UssPath = "Assets/UI/WorkshopTheme.uss";
    public const string TssPath = "Assets/UI/WorkshopTheme.tss";
    public const string UxmlPath = "Assets/UI/WorkshopUI.uxml";
    public const string PanelSettingsPath = "Assets/UI/PanelSettings.asset";
    public const string HighlightMatPath = "Assets/Robot/SO101/Materials/Highlight.mat";

    public static AssemblyUI BuildUI(
        AssemblyController controller,
        AssemblyStation station,
        FirstPersonController player,
        PartInteractor interactor,
        Camera mainCamera)
    {
        ConfigureSvgIcons();
        PanelSettings panelSettings = EnsurePanelSettings();
        var visualTree = AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(UxmlPath);
        if (visualTree == null)
        {
            Debug.LogError("[WorkshopUI] Missing UXML at " + UxmlPath);
        }

        var uiGo = new GameObject(AssemblyTableBuilder.UiName);
        uiGo.layer = 5;

        var doc = uiGo.AddComponent<UIDocument>();
        doc.panelSettings = panelSettings;
        doc.visualTreeAsset = visualTree;
        doc.sortingOrder = 0;

        // Also assign through SerializedObject so references always persist into the saved .unity file.
        var soDoc = new SerializedObject(doc);
        SerializedProperty spPanel = soDoc.FindProperty("m_PanelSettings");
        SerializedProperty spSource = soDoc.FindProperty("sourceAsset");
        if (spPanel != null) spPanel.objectReferenceValue = panelSettings;
        if (spSource != null) spSource.objectReferenceValue = visualTree;
        soDoc.ApplyModifiedPropertiesWithoutUndo();

        var stateMgr = uiGo.AddComponent<GameStateManager>();
        stateMgr.player = player;
        stateMgr.mainCamera = mainCamera;
        stateMgr.station = station;
        stateMgr.controller = controller;
        stateMgr.startOnTitle = true;
        stateMgr.fadeDuration = 0.30f;

        var ui = uiGo.AddComponent<AssemblyUI>();
        ui.controller = controller;
        ui.station = station;
        ui.gameState = stateMgr;
        ui.player = player;
        ui.interactor = interactor;
        ui.uiDocument = doc;
        ui.highlightMaterial = AssetDatabase.LoadAssetAtPath<Material>(HighlightMatPath);

        if (station != null)
        {
            station.ui = ui;
            station.gameState = stateMgr;
        }
        if (player != null) player.gameState = stateMgr;
        if (interactor != null) interactor.gameState = stateMgr;

        EditorUtility.SetDirty(uiGo);
        return ui;
    }

    static void ConfigureSvgIcons()
    {
        if (!AssetDatabase.IsValidFolder(IconsFolder)) return;

        string[] files = Directory.GetFiles(IconsFolder, "*.svg", SearchOption.TopDirectoryOnly);
        for (int i = 0; i < files.Length; i++)
        {
            string assetPath = files[i].Replace('\\', '/');
            AssetImporter importer = AssetImporter.GetAtPath(assetPath);
            if (importer == null) continue;

            var so = new SerializedObject(importer);
            SerializedProperty vpProp = so.FindProperty("m_ViewportOptions");
            if (vpProp != null && vpProp.intValue != 1)
            {
                vpProp.intValue = 1; // Preserve Viewport (keeps 24x24 icon framing uncropped)
                so.ApplyModifiedPropertiesWithoutUndo();
                importer.SaveAndReimport();
            }
        }
    }

    static PanelSettings EnsurePanelSettings()
    {
        // Reimport TSS after USS so @import url("WorkshopTheme.uss") is always resolved.
        if (File.Exists(TssPath))
        {
            AssetDatabase.ImportAsset(TssPath, ImportAssetOptions.ForceUpdate);
        }

        var tss = AssetDatabase.LoadAssetAtPath<ThemeStyleSheet>(TssPath);
        var settings = AssetDatabase.LoadAssetAtPath<PanelSettings>(PanelSettingsPath);
        if (settings == null)
        {
            settings = ScriptableObject.CreateInstance<PanelSettings>();
            AssetDatabase.CreateAsset(settings, PanelSettingsPath);
        }

        settings.scaleMode = PanelScaleMode.ScaleWithScreenSize;
        settings.referenceResolution = new Vector2Int(1920, 1080);
        settings.screenMatchMode = PanelScreenMatchMode.MatchWidthOrHeight;
        settings.match = 0.5f;
        settings.sortingOrder = 0;
        if (tss != null) settings.themeStyleSheet = tss;

        EditorUtility.SetDirty(settings);
        AssetDatabase.SaveAssets();
        return settings;
    }
}
