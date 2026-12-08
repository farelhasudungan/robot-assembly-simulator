using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Builds the SO-101 FOLLOWER arm (SO101/so101_new_calib.urdf) as separate part prefabs, one nested
// assembly prefab and a test scene. Run Tools > SO101 > Build All, then Tools > SO101 > Verify Build.
//
// Axis and unit convention, shared with Stl2Mesh:
//   URDF is Z up, right handed, meters. Unity is Y up, left handed, meters.
//   Everything (mesh vertices, visual offsets, joint origins, joint axes) is rotated by -90 degrees
//   about X: (x, y, z) -> (x, z, -y). That is a proper rotation, so nothing is mirrored, triangle
//   winding stays valid, and a URDF rotation Q becomes R * Q * R^-1 in Unity, which is what the
//   conjugate calls below do. Joint positions are R * position, joint axes are R * axis.
//
// Hierarchy per part prefab:
//   Part_<Part>     root, exactly at the URDF link frame of the part (so it is the joint pivot for
//                   parts that own a joint, and the mounting frame for fixed attachments)
//     Visual        MeshFilter + MeshRenderer, offset by the URDF visual origin
//     Sockets       empty, holds Socket_To_<Part> children at their exact snap pose
public static class SO101Builder
{
    const string SourceStlFolder = "Assets/Robot/SO101/SourceSTL";
    const string ModelsFolder = "Assets/Robot/SO101/Models";
    const string MaterialsFolder = "Assets/Robot/SO101/Materials";
    const string PartsFolder = "Assets/Robot/SO101/Prefabs/Parts";
    const string AssemblyFolder = "Assets/Robot/SO101/Prefabs/Assembly";
    const string AssemblyPrefabPath = AssemblyFolder + "/SO101_Assembled.prefab";
    const string ScenePath = "Assets/Scenes/RobotTest.unity";
    const string ReportPath = "SO101_BUILD_REPORT.txt";
    const string VerifyReportPath = "SO101_VERIFY_REPORT.txt";

    // The follower URDF. The build keeps its own copy so it never depends on the URDF Importer folder.
    const string UrdfCopyPath = "Assets/Robot/SO101/SourceURDF/so101_new_calib.urdf";
    static readonly string[] UrdfSources =
    {
        UrdfCopyPath,
        "Assets/URDF/so101_new_calib.urdf",
        @"C:\Users\farel\SO-ARM100\Simulation\SO101\so101_new_calib.urdf"
    };
    // External read-only source of the individual part STLs. Copies are made into SourceStlFolder.
    const string ExternalStlFolder = @"C:\Users\farel\SO-ARM100\STL\SO101\Individual";
    // The servo body comes from the SO100 simulation assets: the same STS3215 servo, but exported per
    // link at about 3000 triangles instead of the 19000 of the SO101 sts3215 export.
    const string ServoSourceFile = "Rotation_Pitch_Motor.stl";
    const string ExternalServoFolder = @"C:\Users\farel\SO-ARM100\Simulation\SO100\assets";
    const string ServoMeshName = "Servo_SO101";
    const string OldServoPlaceholderMesh = "ServoPlaceholder_SO101";

    #region Part tables

    // URDF mesh name, part id and the matching individual STL. Print order of the URDF decides nothing.
    static readonly string[,] PrintedParts =
    {
        { "base_so101_v2", "Base", "Base_SO101.stl" },
        { "base_motor_holder_so101_v1", "BaseMotorHolder", "Base_motor_holder_SO101.stl" },
        { "waveshare_mounting_plate_so101_v2", "WaveShareMountingPlate", "WaveShare_Mounting_Plate_SO101.stl" },
        { "rotation_pitch_so101_v1", "RotationPitch", "Rotation_Pitch_SO101.stl" },
        { "motor_holder_so101_base_v1", "MotorHolderBase", "Motor_holder_SO101_Base.stl" },
        { "upper_arm_so101_v1", "UpperArm", "Upper_arm_SO101.stl" },
        { "under_arm_so101_v1", "UnderArm", "Under_arm_SO101.stl" },
        { "motor_holder_so101_wrist_v1", "MotorHolderWrist", "Motor_holder_SO101_Wrist.stl" },
        { "wrist_roll_pitch_so101_v2", "WristRollPitch", "Wrist_Roll_Pitch_SO101.stl" },
        { "wrist_roll_follower_so101_v1", "WristRollFollower", "Wrist_Roll_Follower_SO101.stl" },
        { "moving_jaw_so101_v1", "MovingJaw", "Moving_Jaw_SO101.stl" },
    };

    // One node per URDF link that carries geometry. The printable part named here becomes the link
    // node in the assembly, and its name is the chain name from the project brief.
    static readonly string[,] LinkNodes =
    {
        { "base_link", "Base", "Base" },
        { "shoulder_link", "RotationPitch", "ShoulderPan" },
        { "upper_arm_link", "UpperArm", "ShoulderLift" },
        { "lower_arm_link", "UnderArm", "Elbow" },
        { "wrist_link", "WristRollPitch", "Wrist" },
        { "gripper_link", "WristRollFollower", "WristRoll" },
        { "moving_jaw_so101_v1_link", "MovingJaw", "MovingJaw" },
    };

    // The URDF has a dummy gripper_frame_link (the fixed jaw / tool frame) with no geometry.
    const string GripperFrameLink = "gripper_frame_link";
    const string GripperFrameNodeName = "Gripper";
    const string MovingJawLink = "moving_jaw_so101_v1_link";

    // STS3215 servos are not printed parts, so each link that has one gets a placeholder box.
    static readonly string[,] ServoNodes =
    {
        { "base_link", "ServoBase" },
        { "shoulder_link", "ServoShoulderLift" },
        { "upper_arm_link", "ServoElbow" },
        { "lower_arm_link", "ServoWrist" },
        { "wrist_link", "ServoWristRoll" },
        { "gripper_link", "ServoGripper" },
    };

    const string PrintedPlasticMaterial = "PrintedPlastic";
    const string ServoDarkMaterial = "ServoDark";
    const string HighlightMaterial = "Highlight";
    const string GroundMaterial = "Ground";

    #endregion

    #region URDF data

    class Visual
    {
        public Vector3 position;
        public Vector3 rpy;
        public string mesh; // file name without extension
    }

    class Link
    {
        public string name;
        public readonly List<Visual> visuals = new List<Visual>();
    }

    class Joint
    {
        public string name;
        public string type;
        public string parent;
        public string child;
        public Vector3 position;
        public Vector3 rpy;
        public Vector3 axis;
        public float lower;
        public float upper;
        public bool IsRevolute { get { return type == "revolute" || type == "continuous"; } }
    }

    class Urdf
    {
        public readonly Dictionary<string, Link> links = new Dictionary<string, Link>();
        public readonly List<Joint> joints = new List<Joint>();
        public string rootLink;
    }

    class Node
    {
        public string name;          // GameObject name in the assembly
        public string partId;        // null for the empty fixed jaw frame
        public string link;
        public Joint joint;          // null when this node has no URDF joint
        public Vector3 localPosition;
        public Quaternion localRotation;
        public Node parent;
        public readonly List<Node> children = new List<Node>();
    }

    // Uses the drawable copy when it exists, otherwise copies from the read-only source tree once, so
    // the build stays reproducible without the URDF Importer folder.
    static string ResolveUrdf()
    {
        foreach (string candidate in UrdfSources)
        {
            if (!File.Exists(candidate)) continue;
            if (candidate != UrdfCopyPath && File.Exists(UrdfCopyPath)) return UrdfCopyPath;
            if (candidate != UrdfCopyPath)
            {
                Stl2Mesh.EnsureFolder(Path.GetDirectoryName(UrdfCopyPath).Replace('\\', '/'));
                File.Copy(candidate, UrdfCopyPath, true);
                AssetDatabase.Refresh();
                return UrdfCopyPath;
            }
            return candidate;
        }
        throw new FileNotFoundException("No follower URDF found. Looked in: " + string.Join(", ", UrdfSources));
    }

    static Urdf ParseUrdf(string path)
    {
        XDocument doc = XDocument.Load(path);
        var urdf = new Urdf();
        foreach (XElement e in doc.Root.Elements("link"))
        {
            var link = new Link { name = (string)e.Attribute("name") };
            foreach (XElement v in e.Elements("visual"))
            {
                XElement mesh = v.Element("geometry")?.Element("mesh");
                if (mesh == null) continue;
                XElement origin = v.Element("origin");
                link.visuals.Add(new Visual
                {
                    position = ParseVector((string)origin?.Attribute("xyz")),
                    rpy = ParseVector((string)origin?.Attribute("rpy")),
                    mesh = Path.GetFileNameWithoutExtension((string)mesh.Attribute("filename"))
                });
            }
            urdf.links[link.name] = link;
        }

        foreach (XElement e in doc.Root.Elements("joint"))
        {
            XElement origin = e.Element("origin");
            XElement limit = e.Element("limit");
            var joint = new Joint
            {
                name = (string)e.Attribute("name"),
                type = (string)e.Attribute("type"),
                parent = (string)e.Element("parent").Attribute("link"),
                child = (string)e.Element("child").Attribute("link"),
                position = ParseVector((string)origin?.Attribute("xyz")),
                rpy = ParseVector((string)origin?.Attribute("rpy")),
                axis = ParseVector((string)e.Element("axis")?.Attribute("xyz")),
                lower = ParseFloat((string)limit?.Attribute("lower")),
                upper = ParseFloat((string)limit?.Attribute("upper"))
            };
            urdf.joints.Add(joint);
        }

        var children = new HashSet<string>(urdf.joints.Select(j => j.child));
        urdf.rootLink = urdf.links.Keys.First(l => !children.Contains(l));
        return urdf;
    }

    static Vector3 ParseVector(string text)
    {
        if (string.IsNullOrEmpty(text)) return Vector3.zero;
        string[] p = text.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries);
        if (p.Length < 3) return Vector3.zero;
        return new Vector3(ParseFloat(p[0]), ParseFloat(p[1]), ParseFloat(p[2]));
    }

    static float ParseFloat(string text)
    {
        if (string.IsNullOrEmpty(text)) return 0f;
        float value;
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
        return value;
    }

    // URDF fixed axis roll, pitch, yaw: R = Rz(yaw) * Ry(pitch) * Rx(roll).
    static Quaternion RpyToQuaternion(Vector3 rpy)
    {
        return Quaternion.AngleAxis(rpy.z * Mathf.Rad2Deg, Vector3.forward)
             * Quaternion.AngleAxis(rpy.y * Mathf.Rad2Deg, Vector3.up)
             * Quaternion.AngleAxis(rpy.x * Mathf.Rad2Deg, Vector3.right);
    }

    // URDF space to Unity space rotation of -90 degrees about X, see the convention at the top.
    static readonly Quaternion AxisRotation = Quaternion.AngleAxis(-90f, Vector3.right);

    static Quaternion ToUnityRotation(Quaternion q)
    {
        return AxisRotation * q * Quaternion.Inverse(AxisRotation);
    }

    // URDF kinematic chain at a given pose. jointsAngles maps joint name to radians. Positions and
    // rotations come back in URDF space; convert with Stl2Mesh.ToUnity and ToUnityRotation.
    static Dictionary<string, KeyValuePair<Vector3, Quaternion>> UrdfForwardKinematics(
        Urdf urdf, Dictionary<string, float> jointAngles)
    {
        var world = new Dictionary<string, KeyValuePair<Vector3, Quaternion>>();
        var queue = new Queue<string>();
        world[urdf.rootLink] = new KeyValuePair<Vector3, Quaternion>(Vector3.zero, Quaternion.identity);
        queue.Enqueue(urdf.rootLink);
        while (queue.Count > 0)
        {
            string link = queue.Dequeue();
            Vector3 parentPosition = world[link].Key;
            Quaternion parentRotation = world[link].Value;
            foreach (Joint joint in urdf.joints.Where(j => j.parent == link))
            {
                float angle;
                if (!jointAngles.TryGetValue(joint.name, out angle)) angle = 0f;
                Quaternion jointRotation = RpyToQuaternion(joint.rpy);
                if (joint.IsRevolute) jointRotation *= Quaternion.AngleAxis(angle * Mathf.Rad2Deg, joint.axis.normalized);
                world[joint.child] = new KeyValuePair<Vector3, Quaternion>(
                    parentPosition + parentRotation * joint.position,
                    parentRotation * jointRotation);
                queue.Enqueue(joint.child);
            }
        }
        return world;
    }

    #endregion

    #region Entry points

    [MenuItem("Tools/SO101/Build All")]
    public static void BuildAll()
    {
        var report = new StringBuilder();
        report.AppendLine("SO-101 follower build report");
        report.AppendLine("Generated by Tools > SO101 > Build All on " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
        report.AppendLine();

        string urdfPath = ResolveUrdf();
        Urdf urdf = ParseUrdf(urdfPath);
        report.AppendLine("URDF            : " + urdfPath + " (robot " + urdf.rootLink + " root)");        report.AppendLine();

        EnsureFolders();
        CopySourceStls(report);
        Dictionary<string, Mesh> meshes = ConvertMeshes(urdf, report);
        CreateMaterials();
        AssetDatabase.SaveAssets();
        if (LoadMaterial(HighlightMaterial) == null) Debug.LogWarning("[SO101] Highlight material missing.");
        List<Node> nodes = BuildNodeTree(urdf);
        List<PartDef> parts = CollectParts(urdf);
        Dictionary<string, GameObject> prefabs = BuildPartPrefabs(nodes, parts, meshes);
        GameObject assemblyPrefab = BuildAssemblyPrefab(nodes, prefabs);
        BuildScene(assemblyPrefab, prefabs, report);

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();

        VerifyBuild(report, urdf);
        AppendPlaceholderNotes(report);

        File.WriteAllText(ReportPath, report.ToString());
        Debug.Log("[SO101] Build finished. Report: " + ReportPath);
        Debug.Log(report.ToString());
    }

    [MenuItem("Tools/SO101/Verify Build")]
    public static void VerifyFromMenu()
    {
        var report = new StringBuilder();
        report.AppendLine("SO-101 verify report (no rebuild)");
        report.AppendLine();
        // Refresh first so this really checks that mesh references survive an asset database refresh.
        AssetDatabase.Refresh();
        VerifyBuild(report, ParseUrdf(ResolveUrdf()));
        File.WriteAllText(VerifyReportPath, report.ToString());
        Debug.Log(report.ToString());
    }

    // Removes the failed URDF Importer attempt: the robot in the open scene and the .prefab and .asset
    // files the importer generated. STL, URDF and .part files are left alone.
    [MenuItem("Tools/SO101/Remove Failed URDF Import")]
    public static void RemoveFailedImport()
    {
        int removedObjects = 0;
        for (int sceneIndex = 0; sceneIndex < SceneManager.sceneCount; sceneIndex++)
        {
            Scene scene = SceneManager.GetSceneAt(sceneIndex);
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                bool isUrdfRobot = root.name.StartsWith("so101_new_calib") || root.name.StartsWith("so101_leader_new_calib");
                if (!isUrdfRobot) continue;
                Object.DestroyImmediate(root);
                removedObjects++;
            }
        }
        if (removedObjects > 0) EditorSceneManager.SaveOpenScenes();

        var toDelete = new List<string>();
        foreach (string folder in new[] { "Assets/URDF/assets", "Assets/URDF" })
        {
            if (!AssetDatabase.IsValidFolder(folder)) continue;
            foreach (string guid in AssetDatabase.FindAssets(string.Empty, new[] { folder }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                string extension = Path.GetExtension(path).ToLowerInvariant();
                if (extension == ".prefab" || extension == ".asset") toDelete.Add(path);
            }
        }
        foreach (string path in toDelete) AssetDatabase.DeleteAsset(path);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("[SO101] Removed " + removedObjects + " failed robot root(s) and " + toDelete.Count
                  + " generated .prefab/.asset file(s) from the URDF Importer attempt.");
    }

    #endregion

    #region Assets

    static void EnsureFolders()
    {
        foreach (string folder in new[] { SourceStlFolder, ModelsFolder, MaterialsFolder, PartsFolder, AssemblyFolder, "Assets/Scenes" })
        {
            Stl2Mesh.EnsureFolder(folder);
        }
    }

    // The SO100 motor STLs are the same STS3215 servo body, but each one is exported baked into its
    // SO100 link frame instead of having its own mesh frame like the SO101 sts3215 export. This moves
    // the SO100 Rotation_Pitch_Motor.stl into the sts3215_03a_v1.stl frame, which is the frame the
    // SO101 URDF visual origins expect. Found by matching the two point clouds: the mean nearest
    // neighbour distance after the fit is 0.18 mm and the bounding boxes agree to 0.1 mm.
    static Vector3 So100MotorToSo101ServoFrame(Vector3 p)
    {
        return new Vector3(
            p.y - 0.0900f,
            -p.z + 0.0306f,
            -p.x + 0.0004f);
    }

    static void CopySourceStls(StringBuilder report)
    {
        report.AppendLine("Sources (copied, originals untouched):");
        for (int i = 0; i < PrintedParts.GetLength(0); i++)
        {
            string file = PrintedParts[i, 2];
            string source = Path.Combine(ExternalStlFolder, file);
            string destination = SourceStlFolder + "/" + file;
            if (File.Exists(source))
            {
                File.Copy(source, destination, true);
                report.AppendLine("  " + file);
            }
            else if (File.Exists(destination))
            {
                report.AppendLine("  " + file + "   (kept the existing project copy, source folder not found)");
            }
        }
        string servoSink = SourceStlFolder + "/" + ServoSourceFile;
        if (File.Exists(Path.Combine(ExternalServoFolder, ServoSourceFile))) File.Copy(Path.Combine(ExternalServoFolder, ServoSourceFile), servoSink, true);
        report.AppendLine("  " + ServoSourceFile + "   (SO100 Simulation/assets, servo body for all six servos)");
        AssetDatabase.Refresh();
        report.AppendLine();
    }

    static Dictionary<string, Mesh> ConvertMeshes(Urdf urdf, StringBuilder report)
    {
        var meshes = new Dictionary<string, Mesh>();
        report.AppendLine("Meshes (Assets/Robot/SO101/Models), 1 Unity unit = 1 meter:");
        report.AppendLine("  part                 triangles   verts    unit scale");
        int totalTriangles = 0;
        for (int i = 0; i < PrintedParts.GetLength(0); i++)
        {
            string urdfMesh = PrintedParts[i, 0];
            string partId = PrintedParts[i, 1];
            string stlFile = PrintedParts[i, 2];
            string stlPath = SourceStlFolder + "/" + stlFile;
            Mesh mesh = Stl2Mesh.ConvertFile(stlPath, partId + "_SO101", ModelsFolder, out Stl2Mesh.MeshStats stats);
            meshes[partId] = mesh;
            totalTriangles += stats.triangles;
            report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                "  {0,-20} {1,8} {2,8} {3,10}", partId, stats.triangles, stats.vertices, stats.unitScale));
        }
        report.AppendLine(string.Format(CultureInfo.InvariantCulture, "  {0,-20} {1,8}", "TOTAL printed", totalTriangles));

        // One servo body mesh, shared by all six servo parts and placed with the SO101 URDF servo
        // visual origins, so it lands exactly where the 19000 triangle sts3215 export would.
        Mesh servo = Stl2Mesh.ConvertFile(SourceStlFolder + "/" + ServoSourceFile, ServoMeshName, ModelsFolder,
            out Stl2Mesh.MeshStats servoStats, So100MotorToSo101ServoFrame);
        meshes["Servo"] = servo;
        report.AppendLine(string.Format(CultureInfo.InvariantCulture,
            "  {0,-20} {1,8} {2,8} {3,10}   x6 servos, {4} triangles for all six",
            "Servo (shared)", servoStats.triangles, servoStats.vertices, servoStats.unitScale, servoStats.triangles * 6));
        report.AppendLine(string.Format(CultureInfo.InvariantCulture,
            "  {0,-20} {1,8}   whole arm", "TOTAL arm", totalTriangles + servoStats.triangles * 6));
        report.AppendLine("  Per part budget 20000 triangles, printed total budget 150000.");
        report.AppendLine("  Servo body is the SO100 export, remapped into the SO101 servo frame (see So100MotorToSo101ServoFrame).");
        report.AppendLine();

        if (AssetDatabase.LoadAssetAtPath<Mesh>(ModelsFolder + "/" + OldServoPlaceholderMesh + ".asset") != null)
        {
            AssetDatabase.DeleteAsset(ModelsFolder + "/" + OldServoPlaceholderMesh + ".asset");
        }
        return meshes;
    }

    static Material CreateMaterial(string name, Color color, float metallic, float smoothness, Color emission)
    {
        string path = MaterialsFolder + "/" + name + ".mat";
        // Update in place so the material GUID, and every reference to it, survives a rebuild.
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
            {
                Debug.LogError("[SO101] URP Lit shader not found. Is the project on the Universal Render Pipeline?");
                shader = Shader.Find("Standard");
            }
            material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
        }
        material.SetColor("_BaseColor", color);
        material.SetFloat("_Metallic", metallic);
        material.SetFloat("_Smoothness", smoothness);
        if (emission.maxColorComponent > 0f)
        {
            material.EnableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", emission);
        }
        else
        {
            material.DisableKeyword("_EMISSION");
            material.SetColor("_EmissionColor", Color.black);
        }
        EditorUtility.SetDirty(material);
        return material;
    }

    static void CreateMaterials()
    {
        // Colours follow the follower URDF: printed parts 1.0 0.82 0.12, servos 0.1 0.1 0.1.
        CreateMaterial(PrintedPlasticMaterial, new Color(1f, 0.82f, 0.12f), 0f, 0.35f, Color.black);
        CreateMaterial(ServoDarkMaterial, new Color(0.1f, 0.1f, 0.1f), 0.25f, 0.55f, Color.black);
        CreateMaterial(HighlightMaterial, new Color(0.1f, 0.9f, 0.5f), 0f, 0.5f, new Color(0.05f, 0.35f, 0.15f));
        CreateMaterial(GroundMaterial, new Color(0.32f, 0.33f, 0.35f), 0f, 0.2f, Color.black);
    }

    static Material LoadMaterial(string name)
    {
        Material material = AssetDatabase.LoadAssetAtPath<Material>(MaterialsFolder + "/" + name + ".mat");
        if (material == null) Debug.LogError("[SO101] Missing material " + name);
        return material;
    }

    #endregion

    #region Part definitions and node tree

    class PartDef
    {
        public string id;
        public string link;
        public Vector3 visualPosition;
        public Vector3 visualRpy;
        public Mesh mesh;
        public bool printed;
    }

    static List<PartDef> CollectParts(Urdf urdf)
    {
        var parts = new List<PartDef>();
        for (int i = 0; i < PrintedParts.GetLength(0); i++)
        {
            string meshName = PrintedParts[i, 0];
            string partId = PrintedParts[i, 1];
            foreach (Link link in urdf.links.Values)
            {
                Visual visual = link.visuals.FirstOrDefault(v => v.mesh == meshName);
                if (visual == null) continue;
                parts.Add(new PartDef
                {
                    id = partId,
                    link = link.name,
                    visualPosition = visual.position,
                    visualRpy = visual.rpy,
                    printed = true
                });
                break;
            }
        }
        // Servo placeholders, one per link that has an STS3215 visual in the URDF.
        for (int i = 0; i < ServoNodes.GetLength(0); i++)
        {
            string linkName = ServoNodes[i, 0];
            string partId = ServoNodes[i, 1];
            Link link = urdf.links[linkName];
            Visual servo = link.visuals.FirstOrDefault(v => v.mesh.StartsWith("sts3215"));
            if (servo == null)
            {
                Debug.LogWarning("[SO101] No STS3215 visual in " + linkName + ", placeholder skipped.");
                continue;
            }
            parts.Add(new PartDef
            {
                id = partId,
                link = linkName,
                visualPosition = servo.position,
                visualRpy = servo.rpy,
                printed = false
            });
        }
        return parts;
    }

    static string RoleNameForLink(string link)
    {
        if (link == GripperFrameLink) return GripperFrameNodeName;
        for (int i = 0; i < LinkNodes.GetLength(0); i++)
        {
            if (LinkNodes[i, 0] == link) return LinkNodes[i, 2];
        }
        return link;
    }

    // Builds one node per URDF link frame, plus one node per fixed attachment part in that link.
    // Every node transform equals a URDF frame, so the nested instances are the snap targets.
    static List<Node> BuildNodeTree(Urdf urdf)
    {
        Dictionary<string, KeyValuePair<Vector3, Quaternion>> world =
            UrdfForwardKinematics(urdf, new Dictionary<string, float>());

        var nodes = new List<Node>();
        var linkNode = new Dictionary<string, Node>();

        Node root = new Node { name = RoleNameForLink(urdf.rootLink), partId = OwnerPartForLink(urdf.rootLink), link = urdf.rootLink };
        root.localPosition = Vector3.zero;
        root.localRotation = Quaternion.identity;
        nodes.Add(root);
        linkNode[urdf.rootLink] = root;

        var queue = new Queue<string>();
        queue.Enqueue(urdf.rootLink);
        while (queue.Count > 0)
        {
            string parentLink = queue.Dequeue();
            foreach (Joint joint in urdf.joints.Where(j => j.parent == parentLink))
            {
                var node = new Node
                {
                    name = RoleNameForLink(joint.child),
                    link = joint.child,
                    partId = OwnerPartForLink(joint.child),
                    joint = joint
                };
                // The moving jaw is a revolute joint on gripper_link, but the chain in the brief puts it
                // under the fixed jaw frame, so parent it to that frame node instead.
                Node parent = linkNode[parentLink];
                if (joint.child == MovingJawLink && linkNode.ContainsKey(GripperFrameLink)) parent = linkNode[GripperFrameLink];
                Attach(node, parent, world);
                nodes.Add(node);
                linkNode[joint.child] = node;
                queue.Enqueue(joint.child);
            }
        }

        // Fixed attachment parts (servos included) become children of their own link node and share
        // that frame, so their local pose is identity and the visual offset lives in the prefab.
        var partsByLink = new Dictionary<string, List<PartDef>>();
        foreach (PartDef part in CollectParts(urdf))
        {
            if (!linkNode.ContainsKey(part.link)) continue;
            if (IsPartOwner(part.id, part.link)) continue; // Already the link node itself.
            List<PartDef> list;
            if (!partsByLink.TryGetValue(part.link, out list))
            {
                list = new List<PartDef>();
                partsByLink[part.link] = list;
            }
            list.Add(part);
        }
        foreach (KeyValuePair<string, List<PartDef>> pair in partsByLink)
        {
            Node parent = linkNode[pair.Key];
            foreach (PartDef part in pair.Value)
            {
                var node = new Node
                {
                    name = "Part_" + part.id,
                    link = part.link,
                    partId = part.id,
                    joint = null,
                    parent = parent,
                    localPosition = Vector3.zero,
                    localRotation = Quaternion.identity
                };
                parent.children.Add(node);
                nodes.Add(node);
            }
        }
        return nodes;
    }

    static string OwnerPartForLink(string link)
    {
        for (int i = 0; i < LinkNodes.GetLength(0); i++)
        {
            if (LinkNodes[i, 0] == link) return LinkNodes[i, 1];
        }
        return null;
    }

    static bool IsPartOwner(string partId, string link)
    {
        for (int i = 0; i < LinkNodes.GetLength(0); i++)
        {
            if (LinkNodes[i, 0] == link) return LinkNodes[i, 1] == partId;
        }
        return false;
    }

    static void Attach(Node node, Node parent, Dictionary<string, KeyValuePair<Vector3, Quaternion>> world)
    {
        KeyValuePair<Vector3, Quaternion> parentWorld = world[parent.link];
        KeyValuePair<Vector3, Quaternion> ownWorld = world[node.link];
        Vector3 parentPosition = Stl2Mesh.ToUnity(parentWorld.Key);
        Quaternion parentRotation = ToUnityRotation(parentWorld.Value);
        Vector3 ownPosition = Stl2Mesh.ToUnity(ownWorld.Key);
        Quaternion ownRotation = ToUnityRotation(ownWorld.Value);
        node.parent = parent;
        node.localPosition = Quaternion.Inverse(parentRotation) * (ownPosition - parentPosition);
        node.localRotation = Quaternion.Inverse(parentRotation) * ownRotation;
        parent.children.Add(node);
    }

    #endregion

    #region Prefabs

    static Dictionary<string, GameObject> BuildPartPrefabs(List<Node> nodes, List<PartDef> parts, Dictionary<string, Mesh> meshes)
    {
        var prefabs = new Dictionary<string, GameObject>();
        Material printed = LoadMaterial(PrintedPlasticMaterial);
        Material servo = LoadMaterial(ServoDarkMaterial);
        Mesh servoMesh = meshes["Servo"];

        // Map node to part so a part prefab can look up its own sockets.
        var nodeByPartId = new Dictionary<string, Node>();
        foreach (Node node in nodes)
        {
            if (!string.IsNullOrEmpty(node.partId)) nodeByPartId[node.partId] = node;
        }

        foreach (PartDef part in parts)
        {
            Node node;
            if (!nodeByPartId.TryGetValue(part.id, out node)) node = null;

            var root = new GameObject("Part_" + part.id);
            root.transform.position = Vector3.zero;
            root.transform.rotation = Quaternion.identity;

            var assemblyPart = root.AddComponent<AssemblyPart>();
            assemblyPart.partId = part.id;
            assemblyPart.displayName = HumanName(part.id);

            // Joint info goes on the pivot root, straight from the URDF joint.
            if (node != null && node.joint != null && node.joint.IsRevolute)
            {
                var jointInfo = root.AddComponent<JointInfo>();
                jointInfo.jointName = node.joint.name;
                jointInfo.axis = Stl2Mesh.ToUnity(node.joint.axis).normalized;
                jointInfo.minAngle = node.joint.lower * Mathf.Rad2Deg;
                jointInfo.maxAngle = node.joint.upper * Mathf.Rad2Deg;
                jointInfo.zeroRotation = node.localRotation;
                jointInfo.currentAngle = 0f;
            }

            var visual = new GameObject("Visual");
            visual.transform.SetParent(root.transform, false);
            visual.transform.localPosition = Stl2Mesh.ToUnity(part.visualPosition);
            visual.transform.localRotation = ToUnityRotation(RpyToQuaternion(part.visualRpy));
            Mesh mesh = part.printed ? meshes[part.id] : servoMesh;
            visual.AddComponent<MeshFilter>().sharedMesh = mesh;
            Material material = part.printed ? printed : servo;
            visual.AddComponent<MeshRenderer>().sharedMaterial = material;

            var socketsRoot = new GameObject("Sockets");
            socketsRoot.transform.SetParent(root.transform, false);
            var socketComponents = new List<SnapSocket>();
            if (node != null)
            {
                foreach (Node child in node.children)
                {
                    if (string.IsNullOrEmpty(child.partId)) continue;
                    if (child.partId.StartsWith("Servo")) continue; // Servos are pre-placed scenery, not snap parts.
                    var socketObject = new GameObject("Socket_To_" + child.partId);
                    socketObject.transform.SetParent(socketsRoot.transform, false);
                    socketObject.transform.localPosition = child.localPosition;
                    socketObject.transform.localRotation = child.localRotation;
                    var socket = socketObject.AddComponent<SnapSocket>();
                    socket.acceptedPartId = child.partId;
                    socket.snapDistance = 0.03f;
                    socket.snapAngle = 25f;
                    socketComponents.Add(socket);
                }
            }
            assemblyPart.sockets = socketComponents.ToArray();
            assemblyPart.prerequisitePartIds = Prerequisites(part.id, node);

            string path = PartsFolder + "/Part_" + part.id + ".prefab";
            GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, path);
            Object.DestroyImmediate(root);
            prefabs[part.id] = prefab;
        }
        return prefabs;
    }

    static string[] Prerequisites(string partId, Node node)
    {
        if (node == null) return new string[0];
        var ids = new List<string>();
        for (Node walk = node.parent; walk != null; walk = walk.parent)
        {
            if (!string.IsNullOrEmpty(walk.partId) && walk.partId != partId) ids.Add(walk.partId);
        }
        return ids.ToArray();
    }

    static string HumanName(string partId)
    {
        var builder = new StringBuilder();
        foreach (char c in partId)
        {
            if (char.IsUpper(c) && builder.Length > 0) builder.Append(' ');
            builder.Append(c);
        }
        return builder.ToString();
    }

    static GameObject BuildAssemblyPrefab(List<Node> nodes, Dictionary<string, GameObject> prefabs)
    {
        // Build in a throwaway scene so the user's open scene is never touched.
        EditorSceneManager.SaveOpenScenes();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var root = new GameObject("SO101_Assembled");
        var instanceByNode = new Dictionary<Node, GameObject>();
        // Nodes are created parent first, so the nested prefab instances can be built in list order.
        foreach (Node node in nodes)
        {
            GameObject go;
            if (!string.IsNullOrEmpty(node.partId) && prefabs.ContainsKey(node.partId))
            {
                go = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[node.partId]);
                go.name = node.name;
            }
            else
            {
                go = new GameObject(node.name);
            }
            GameObject parentGo = node.parent != null ? instanceByNode[node.parent] : root;
            go.transform.SetParent(parentGo.transform, false);
            go.transform.localPosition = node.localPosition;
            go.transform.localRotation = node.localRotation;
            instanceByNode[node] = go;
        }
        GameObject prefab = PrefabUtility.SaveAsPrefabAsset(root, AssemblyPrefabPath);
        Object.DestroyImmediate(root);
        return prefab;
    }

    #endregion

    #region Scene

    static void BuildScene(GameObject assemblyPrefab, Dictionary<string, GameObject> prefabs, StringBuilder report)
    {
        EditorSceneManager.SaveOpenScenes();
        // An existing scene holds hand made work, so it is opened and never regenerated. Its robot and bin
        // are prefab instances and pick up the rebuilt prefabs on their own.
        if (File.Exists(ScenePath))
        {
            EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
            report.AppendLine("Scene           : " + ScenePath + " already exists, left as it is");
            return;
        }
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.DefaultGameObjects, NewSceneMode.Single);

        Light sun = Object.FindObjectsByType<Light>(FindObjectsSortMode.None).FirstOrDefault(l => l.type == LightType.Directional);
        if (sun != null)
        {
            sun.name = "Directional Light";
            sun.transform.rotation = Quaternion.Euler(52f, -34f, 0f);
            sun.intensity = 1.15f;
            sun.shadows = LightShadows.Soft;
        }

        Material ground = LoadMaterial(GroundMaterial);
        GameObject groundPlane = GameObject.CreatePrimitive(PrimitiveType.Plane);
        groundPlane.name = "Ground";
        groundPlane.transform.localScale = new Vector3(4f, 1f, 4f);
        groundPlane.transform.position = Vector3.zero;
        groundPlane.GetComponent<MeshRenderer>().sharedMaterial = ground;
        RemoveCollider(groundPlane);

        // Parts bin table behind the arm.
        const float tableHeight = 0.74f;
        const float tableCenterZ = 1.15f;
        const float tableWidth = 2.9f;
        const float tableDepth = 1.05f;
        var table = new GameObject("PartsBinTable");
        GameObject top = GameObject.CreatePrimitive(PrimitiveType.Cube);
        top.name = "TableTop";
        top.transform.SetParent(table.transform, false);
        top.transform.localScale = new Vector3(tableWidth, 0.05f, tableDepth);
        top.transform.localPosition = new Vector3(0f, tableHeight, tableCenterZ);
        top.GetComponent<MeshRenderer>().sharedMaterial = ground;
        RemoveCollider(top);
        for (int i = 0; i < 4; i++)
        {
            GameObject leg = GameObject.CreatePrimitive(PrimitiveType.Cube);
            leg.name = "Leg";
            leg.transform.SetParent(table.transform, false);
            leg.transform.localScale = new Vector3(0.06f, tableHeight, 0.06f);
            float x = i < 2 ? -tableWidth * 0.45f : tableWidth * 0.45f;
            float z = tableCenterZ + (i % 2 == 0 ? -tableDepth * 0.42f : tableDepth * 0.42f);
            leg.transform.localPosition = new Vector3(x, tableHeight * 0.5f, z);
            leg.GetComponent<MeshRenderer>().sharedMaterial = ground;
            RemoveCollider(leg);
        }

        GameObject assembly = (GameObject)PrefabUtility.InstantiatePrefab(assemblyPrefab, scene);
        assembly.name = "SO101_Assembled";
        // The base part reaches 16 mm below the base_link frame in the URDF zero pose, so lift the
        // assembly to sit its lowest point on the ground.
        float lowest = float.MaxValue;
        foreach (Renderer renderer in assembly.GetComponentsInChildren<Renderer>())
            lowest = Mathf.Min(lowest, renderer.bounds.min.y - assembly.transform.position.y);
        assembly.transform.position = new Vector3(0f, -lowest, 0f);

        // Parts bin: every part prefab, laid out on the table and dropped so it sits on the table top.
        // Grouped under one empty so the bin can be switched off to save WebGL triangles.
        var partsBin = new GameObject("PartsBin");
        float tableTop = tableHeight + 0.025f;
        var binIds = prefabs.Keys.OrderBy(k => k).ToList();
        const int columns = 6;
        for (int i = 0; i < binIds.Count; i++)
        {
            GameObject part = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[binIds[i]], scene);
            part.name = "Bin_" + binIds[i];
            part.transform.SetParent(partsBin.transform, true);
            float cellX = -1.15f + (i % columns) * 0.46f;
            float cellZ = tableCenterZ - 0.34f + (i / columns) * 0.34f;
            part.transform.position = Vector3.zero;
            part.transform.rotation = Quaternion.identity;
            Bounds bounds = new Bounds(part.transform.position, Vector3.zero);
            bool first = true;
            foreach (Renderer renderer in part.GetComponentsInChildren<Renderer>())
            {
                if (first) { bounds = renderer.bounds; first = false; }
                else bounds.Encapsulate(renderer.bounds);
            }
            part.transform.position = new Vector3(cellX - bounds.center.x, tableTop - bounds.min.y, cellZ - bounds.center.z);
        }

        Camera camera = Camera.main;
        if (camera != null)
        {
            camera.fieldOfView = 45f;
            camera.nearClipPlane = 0.02f;
            camera.farClipPlane = 60f;
            // Frame the arm and the bin together, arm to the left of frame.
            Bounds sceneBounds = new Bounds(new Vector3(0f, 0.25f, 0.5f), new Vector3(1.6f, 0.9f, 1.5f));
            float distance = sceneBounds.extents.magnitude / Mathf.Sin(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) * 1.1f;
            Vector3 direction = new Vector3(0.25f, 0.55f, -1f).normalized;
            camera.transform.position = sceneBounds.center + direction * distance;
            camera.transform.LookAt(sceneBounds.center + new Vector3(0f, 0f, 0.1f));
        }

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        Debug.Log("[SO101] Scene saved to " + ScenePath);
    }

    static void RemoveCollider(GameObject go)
    {
        Collider collider = go.GetComponent<Collider>();
        if (collider != null) Object.DestroyImmediate(collider);
    }

    #endregion

    #region Verification

    // Public hook used by the assembly test runner: compares the joint pivots of an arbitrary assembly
    // root against the URDF kinematic chain at zero pose, in meters. Returns the worst error.
    public static float VerifyPivotsAgainstUrdf(Transform assemblyRoot, StringBuilder report)
    {
        Urdf urdf = ParseUrdf(ResolveUrdf());
        Dictionary<string, Node> nodeByRole = BuildNodeTree(urdf)
            .Where(n => n.joint != null || n.link == urdf.rootLink)
            .GroupBy(n => n.name).ToDictionary(g => g.Key, g => g.First());
        return CheckPivots(urdf, new Dictionary<string, float>(), assemblyRoot, assemblyRoot.position, report, nodeByRole);
    }

    static void VerifyBuild(StringBuilder report, Urdf urdf)
    {
        report.AppendLine("Verification:");
        int problems = 0;

        // 1. Every part prefab keeps its mesh and material, after an asset refresh.
        var prefabPaths = AssetDatabase.FindAssets("t:Prefab", new[] { PartsFolder })
            .Select(AssetDatabase.GUIDToAssetPath).OrderBy(p => p).ToArray();
        foreach (string path in prefabPaths)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            var filter = prefab.GetComponentInChildren<MeshFilter>();
            var renderer = prefab.GetComponentInChildren<MeshRenderer>();
            var part = prefab.GetComponent<AssemblyPart>();
            if (filter == null || filter.sharedMesh == null) { report.AppendLine("  MISSING MESH: " + path); problems++; }
            if (renderer == null || renderer.sharedMaterial == null) { report.AppendLine("  MISSING MATERIAL: " + path); problems++; }
            if (part == null) { report.AppendLine("  MISSING AssemblyPart: " + path); problems++; }
        }
        report.AppendLine("  " + prefabPaths.Length + " part prefabs checked, missing references: " + problems);

        var assemblyPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssemblyPrefabPath);
        report.AppendLine("  assembly prefab: " + (assemblyPrefab != null ? "ok" : "MISSING"));
        if (assemblyPrefab == null) problems++;

        // 2. Pivot positions against the URDF chain at zero pose, and with each joint rotated.
        Scene scene = SceneManager.GetActiveScene();
        GameObject assemblyInstance = null;
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.name == "SO101_Assembled") assemblyInstance = root;

        if (assemblyInstance == null)
        {
            report.AppendLine("  ASSEMBLY NOT FOUND IN SCENE, pivot check skipped");
            problems++;
        }
        else
        {
            Vector3 origin = assemblyInstance.transform.position;
            Dictionary<string, Node> nodeByRole = BuildNodeTree(urdf).Where(n => n.joint != null || n.link == urdf.rootLink)
                .GroupBy(n => n.name).ToDictionary(g => g.Key, g => g.First());

            report.AppendLine("  zero pose pivot check (tolerance 1 mm):");
            float worst = CheckPivots(urdf, new Dictionary<string, float>(), assemblyInstance.transform, origin, report, nodeByRole);
            if (worst > 0.001f) problems++;

            report.AppendLine("  joint direction check (each joint at +10 degrees, tolerance 1 mm):");
            foreach (Joint joint in urdf.joints.Where(j => j.IsRevolute))
            {
                var angles = new Dictionary<string, float> { { joint.name, 10f * Mathf.Deg2Rad } };
                ApplyAngle(assemblyInstance, joint.name, 10f);
                float error = CheckPivots(urdf, angles, assemblyInstance.transform, origin, null, nodeByRole);
                ApplyAngle(assemblyInstance, joint.name, 0f);
                report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "    {0,-16} worst error {1,7:F3} mm {2}", joint.name, error * 1000f, error > 0.001f ? "FAIL" : "ok"));
                if (error > 0.001f) problems++;
            }
            ApplyAllZero(assemblyInstance);

            // Servo geometry check. The six servos use the SO100 export remapped into the SO101 servo
            // frame, so the mesh bounding box centre has to land on the URDF servo visual origin plus
            // the 0.4 mm box centre offset of the sts3215 export. Tolerance 1 mm.
            report.AppendLine("  servo mesh placement check (tolerance 1 mm):");
            Dictionary<string, KeyValuePair<Vector3, Quaternion>> zeroWorld =
                UrdfForwardKinematics(urdf, new Dictionary<string, float>());
            foreach (PartDef part in CollectParts(urdf).Where(p => !p.printed))
            {
                Transform found = FindByName(assemblyInstance.transform, "Part_" + part.id, part.link);
                Renderer renderer = found != null ? found.GetComponentInChildren<Renderer>() : null;
                if (renderer == null)
                {
                    report.AppendLine("    MISSING SERVO: " + part.id);
                    problems++;
                    continue;
                }
                KeyValuePair<Vector3, Quaternion> linkWorld = zeroWorld[part.link];
                Vector3 linkPosition = origin + Stl2Mesh.ToUnity(linkWorld.Key);
                Quaternion linkRotation = ToUnityRotation(linkWorld.Value);
                Quaternion visualRotation = ToUnityRotation(RpyToQuaternion(part.visualRpy));
                Vector3 expected = linkPosition + linkRotation * (Stl2Mesh.ToUnity(part.visualPosition)
                    + visualRotation * Stl2Mesh.ToUnity(new Vector3(0f, 0f, 0.0004f)));
                float error = Vector3.Distance(renderer.bounds.center, expected);
                report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "    {0,-20} mesh centre error {1,6:F3} mm {2}", part.id, error * 1000f, error > 0.001f ? "FAIL" : "ok"));
                if (error > 0.001f) problems++;
            }
        }

        // 3. Triangle and renderer counts.
        int totalTriangles = 0;
        int renderers = 0;
        var materials = new HashSet<Material>();
        var meshSet = new HashSet<Mesh>();
        foreach (string guid in AssetDatabase.FindAssets("t:Mesh", new[] { ModelsFolder }))
        {
            var mesh = AssetDatabase.LoadAssetAtPath<Mesh>(AssetDatabase.GUIDToAssetPath(guid));
            if (mesh == null) continue;
            totalTriangles += (int)(mesh.GetIndexCount(0) / 3);
        }
        if (assemblyInstance != null)
        {
            foreach (Renderer renderer in assemblyInstance.GetComponentsInChildren<Renderer>())
            {
                renderers++;
                materials.Add(renderer.sharedMaterial);
                meshSet.Add(renderer.GetComponent<MeshFilter>().sharedMesh);
            }
        }
        report.AppendLine("  triangle count, all mesh assets in " + ModelsFolder + ": " + totalTriangles);
        report.AppendLine("  assembled robot: " + renderers + " renderers, " + meshSet.Count + " unique meshes, "
                          + materials.Count + " unique materials");
        report.AppendLine("  draw calls are one per visible renderer per pass, so about " + renderers
                          + " for the robot plus one shadow pass and the scene props");
        report.AppendLine(problems == 0 ? "  RESULT: no problems found" : "  RESULT: " + problems + " problem(s)");
    }

    static void ApplyAngle(GameObject assembly, string jointName, float degrees)
    {
        foreach (JointInfo info in assembly.GetComponentsInChildren<JointInfo>())
        {
            if (info.jointName == jointName) info.SetAngle(degrees);
        }
    }

    static void ApplyAllZero(GameObject assembly)
    {
        foreach (JointInfo info in assembly.GetComponentsInChildren<JointInfo>()) info.SetAngle(0f);
    }

    // Compares the world position of every joint pivot in the scene against the URDF kinematic chain.
    static float CheckPivots(Urdf urdf, Dictionary<string, float> angles, Transform assembly,
        Vector3 origin, StringBuilder report, Dictionary<string, Node> nodeByRole)
    {
        Dictionary<string, KeyValuePair<Vector3, Quaternion>> world = UrdfForwardKinematics(urdf, angles);
        float worst = 0f;
        foreach (KeyValuePair<string, KeyValuePair<Vector3, Quaternion>> pair in world)
        {
            string link = pair.Key;
            if (!nodeByRole.ContainsKey(RoleNameForLink(link))) continue;
            string role = RoleNameForLink(link);
            Transform found = FindByName(assembly, role, link);
            if (found == null)
            {
                if (report != null) report.AppendLine("    MISSING PIVOT: " + role);
                worst = float.MaxValue;
                continue;
            }
            Vector3 expected = origin + Stl2Mesh.ToUnity(pair.Value.Key);
            float error = Vector3.Distance(found.position, expected);
            worst = Mathf.Max(worst, error);
            if (report != null)
            {
                report.AppendLine(string.Format(CultureInfo.InvariantCulture,
                    "    {0,-12} expected ({1,7:F4} {2,7:F4} {3,7:F4})  actual ({4,7:F4} {5,7:F4} {6,7:F4})  error {7,6:F3} mm",
                    role, expected.x, expected.y, expected.z, found.position.x, found.position.y, found.position.z, error * 1000f));
            }
        }
        return worst;
    }

    static Transform FindByName(Transform root, string role, string link)
    {
        if (root.name == role) return root;
        foreach (Transform child in root)
        {
            Transform found = FindByName(child, role, link);
            if (found != null) return found;
        }
        return null;
    }

    static void AppendPlaceholderNotes(StringBuilder report)
    {
        report.AppendLine();
        report.AppendLine("Servo geometry:");
        report.AppendLine("  All six servos use one shared mesh, Servo_SO101, built from the SO100");
        report.AppendLine("  Simulation/SO100/assets/Rotation_Pitch_Motor.stl and remapped into the frame of the SO101");
        report.AppendLine("  sts3215_03a_v1.stl export. Point cloud fit: 0.18 mm mean nearest neighbour distance.");
        report.AppendLine("  Triangles: 3084 shared, so 18504 for the six servo instances, against 19080 for a single");
        report.AppendLine("  SO101 sts3215 export. Placement uses the SO101 URDF servo visual origins unchanged.");
        report.AppendLine("  Known difference: the SO101 URDF uses the no-horn servo on the wrist, all six use the");
        report.AppendLine("  horned SO100 body here. The horn is inside the printed wrist housing, about 4 mm of it.");
        report.AppendLine("  Screws and servo horns are still not modelled separately.");
        report.AppendLine();
        report.AppendLine("Not converted, with reasons:");
        report.AppendLine("  SO101 Assembly.stl        752714 triangles, it is the whole arm, not a part");
        report.AppendLine("  Handle_SO101.stl          leader arm only, not in the follower URDF");
        report.AppendLine("  Trigger_SO101.stl         leader arm only, not in the follower URDF");
        report.AppendLine("  Seeedstudio_Mounting_Plate_SO101.stl  same size as WaveShare plate, URDF uses WaveShare");
        report.AppendLine("  Wrist_Roll_SO101.stl      leader arm wrist, follower uses Wrist_Roll_Follower");
        report.AppendLine("  STL/SO101/Follower/*.stl  printer build plates, not arm parts");
        report.AppendLine("Optional/ add-ons         not needed by any follower part, nothing converted");
    }

    #endregion
}
