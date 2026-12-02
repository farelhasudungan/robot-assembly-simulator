using UnityEngine;

// Single-source Art Bible & Palette for Robot Workshop ("Sunlit Maker's Basement").
//
// Style: Warm, sunlit indie diorama workshop — clean matte surfaces, honeyed oak workbenches,
//        soft plaster walls, pastel-and-brass maker accents, and warm paper-and-ink UI.
// Palette: Floor #7C624A · Wood #A67B52 · Walls #E9DEC9 · Sage #5C8068 · Terracotta #C96A4B
//          Deep Ink #2A313D · Hero Amber #F0B429.
// Mood: Late-afternoon golden sun slanting through high basement hopper windows, cool slate-blue
//       shadow bounce, and a warm amber desk lamp pool over the SO-101 assembly mat.
public static class WorkshopPalette
{
    // Architecture & surfaces
    public static readonly Color FloorPlank = Hex("#7C624A");
    public static readonly Color FloorPlankAlt = Hex("#6F563F");
    public static readonly Color FloorPlankSeam = Hex("#533F2E");
    public static readonly Color WallPlaster = Hex("#E9DEC9");
    public static readonly Color WallPlasterShade = Hex("#DDD0B7");
    public static readonly Color WallWainscot = Hex("#C6A47E");
    public static readonly Color WallTrim = Hex("#B38B62");
    public static readonly Color CeilingPlaster = Hex("#EFE7D6");
    public static readonly Color CeilingBeam = Hex("#8C623E");

    // Furniture & workshop materials
    public static readonly Color WoodOak = Hex("#A67B52");
    public static readonly Color WoodOakLight = Hex("#BC9268");
    public static readonly Color WoodOakDark = Hex("#7A5638");
    public static readonly Color MetalCharcoal = Hex("#353C47");
    public static readonly Color MetalBrushed = Hex("#8C96A4");
    public static readonly Color BrassAccent = Hex("#D4A148");

    // Cozy maker accents & props
    public static readonly Color SageMat = Hex("#537963");
    public static readonly Color SagePegboard = Hex("#6C8E78");
    public static readonly Color SageFridge = Hex("#7FA28B");
    public static readonly Color Terracotta = Hex("#C96A4B");
    public static readonly Color CreamPaper = Hex("#FAF4E8");
    public static readonly Color WarmOat = Hex("#E5D5BA");
    public static readonly Color DeepInk = Hex("#2A313D");
    public static readonly Color BoxCardboard = Hex("#C49E72");
    public static readonly Color MugCeramic = Hex("#4B7B9D");
    public static readonly Color CoffeeDark = Hex("#2A180F");
    public static readonly Color SoilDark = Hex("#3E2D20");
    public static readonly Color LeafDark = Hex("#3E7657");
    public static readonly Color BackyardGrass = Hex("#6D9458");
    public static readonly Color SunShaftTint = new Color(1.0f, 0.91f, 0.72f, 0.14f);
    public static readonly Color MonitorScreen = Hex("#3A6B7C");
    public static readonly Color BlueprintBlue = Hex("#355E85");
    public static readonly Color BirthdayRibbon = Hex("#D65D4B");

    // Filament & test-block accents
    public static readonly Color HeroAmber = Hex("#F0B429");
    public static readonly Color FilamentCoral = Hex("#D86C52");
    public static readonly Color FilamentMint = Hex("#5BA383");
    public static readonly Color FilamentSky = Hex("#5B8FB9");
    public static readonly Color FilamentCream = Hex("#F2E6D0");

    // Robot SO-101 materials
    public static readonly Color RobotPlastic = Hex("#F0B429");
    public static readonly Color RobotServo = Hex("#2D333B");
    public static readonly Color GhostValid = new Color(0.25f, 0.78f, 0.49f, 0.34f);
    public static readonly Color GhostInvalid = new Color(0.86f, 0.33f, 0.30f, 0.36f);
    public static readonly Color HighlightAccent = Hex("#3FA86B");
    public static readonly Color HighlightEmission = new Color(0.10f, 0.38f, 0.22f, 1f);

    // Lighting, skybox, and atmosphere
    public static readonly Color SunWarm = Hex("#FFE6C2");
    public static readonly Color LampBulbEmission = new Color(2.6f, 2.0f, 1.25f, 1f);
    public static readonly Color DeskLampLight = Hex("#FFD499");
    public static readonly Color PendantLight = Hex("#FFE3BE");
    public static readonly Color CornerFillLight = Hex("#FFD8A8");
    public static readonly Color WindowGlassGlow = new Color(1.75f, 1.62f, 1.38f, 1f);
    public static readonly Color MonitorGlow = new Color(0.45f, 0.85f, 0.95f, 1f);
    public static readonly Color PrinterBedGlow = new Color(1.45f, 0.78f, 0.28f, 1f);

    public static readonly Color AmbientSky = Hex("#9AB4CC");
    public static readonly Color AmbientEquator = Hex("#DECBB0");
    public static readonly Color AmbientGround = Hex("#6C5543");
    public static readonly Color FogWarm = Hex("#E5D6BD");

    public static readonly Color SkyTint = Hex("#89B5D9");
    public static readonly Color SkyGround = Hex("#7E6852");

    // Semantic UI & feedback colors (reused in Milestone 2 UI Toolkit theme)
    public static readonly Color UiSuccess = Hex("#3FA86B");
    public static readonly Color UiWarning = Hex("#E69F2E");
    public static readonly Color UiError = Hex("#D9534F");

    // Neutral multipliers for textured materials & zero emission
    public static readonly Color TintNeutral = new Color(1f, 1f, 1f, 1f);
    public static readonly Color EmissionNone = new Color(0f, 0f, 0f, 1f);

    public static Color Hex(string hex)
    {
        if (ColorUtility.TryParseHtmlString(hex, out Color color)) return color;
        return new Color(0.85f, 0.75f, 0.65f, 1f);
    }
}
