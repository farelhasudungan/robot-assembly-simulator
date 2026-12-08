using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

// Drives the assembly rules without the mouse and reports a pass or fail table.
// Menu: Tools > SO101 > Run Assembly Tests
// Batch: -batchmode -executeMethod AssemblyTestRunner.RunFromBatch
//
// The tests call the same public API the player uses (BeginHold, SetHeldPosition, RotateHeld,
// ReleaseHeld, Undo, ResetAssembly), so a passing run means the real snap path is correct.
public static class AssemblyTestRunner
{
    public const string ReportPath = "SO101_ASSEMBLY_TEST_REPORT.txt";
    const float PositionTolerance = 0.001f;
    const float RotationTolerance = 0.5f;

    static readonly StringBuilder report = new StringBuilder();
    static readonly StringBuilder caseDetail = new StringBuilder();
    static string caseName;
    static int caseFails;
    static int caseCount;
    static int passCount;
    static int failCount;
    static int logErrors;
    static int logWarnings;
    static AssemblyController controller;
    static AssemblyStation station;

    [MenuItem("Tools/SO101/Run Assembly Tests")]
    public static void RunFromMenu()
    {
        Run();
    }

    public static void RunFromBatch()
    {
        Run();
    }

    public static void Run()
    {
        report.Length = 0;
        caseCount = 0;
        passCount = 0;
        failCount = 0;
        logErrors = 0;
        logWarnings = 0;

        report.AppendLine("SO-101 assembly test report");
        report.AppendLine("Run: " + DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture));
        report.AppendLine();

        Scene scene = SceneManager.GetActiveScene();
        if (scene.path != AssemblyTableBuilder.ScenePath)
        {
            scene = EditorSceneManager.OpenScene(AssemblyTableBuilder.ScenePath, OpenSceneMode.Single);
        }

        // Refresh first, so the reference checks below really run after an asset database refresh.
        AssetDatabase.Refresh();

        controller = UnityEngine.Object.FindFirstObjectByType<AssemblyController>();
        if (controller == null)
        {
            report.AppendLine("FAIL  setup   no AssemblyController in " + AssemblyTableBuilder.ScenePath);
            File.WriteAllText(ReportPath, report.ToString());
            Debug.LogError("[SO101] Assembly tests failed: no AssemblyController in the scene. See " + ReportPath);
            return;
        }

        station = UnityEngine.Object.FindFirstObjectByType<AssemblyStation>();

        Application.LogCallback callback = OnLog;
        Application.logMessageReceived += callback;
        try
        {
            BeginCase("station starts a session for the selected robot");
            Assert(station != null, "no AssemblyStation in the scene");
            Assert(station != null && station.catalog != null && station.catalog.Count > 0, "catalog is empty");
            Assert(station != null && station.StartAssembly(0), "StartAssembly refused");
            Assert(controller.Active, "controller is not active after StartAssembly");
            Assert(controller.TotalCount == 17, "expected 17 steps (11 printed and 6 servos), got " + controller.TotalCount);
            EndCase();
            CheckSceneReferences();

            TestPositiveOrders();
            TestHierarchyAndPivots();
            TestJoints();
            TestRejections();
            TestUndoAndReset();
            TestRobustness();
        }
        catch (Exception exception)
        {
            BeginCase("setup or test threw");
            Assert(false, exception.GetType().Name + ": " + exception.Message + " at " + exception.StackTrace);
            EndCase();
        }
        finally
        {
            Application.logMessageReceived -= callback;
            if (station != null) station.EndAssembly();
            controller.Advance(1f);
            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene);
        }

        // Console cleanliness is measured at the end so it covers everything above.
        BeginCase("no console errors or warnings");
        Assert(logErrors == 0, logErrors + " console errors");
        Assert(logWarnings == 0, logWarnings + " console warnings");
        EndCase();

        report.AppendLine();
        report.AppendLine("Cases: " + caseCount + "   passed: " + passCount + "   failed: " + failCount);
        report.AppendLine(failCount == 0 ? "RESULT: ALL TESTS PASSED" : "RESULT: " + failCount + " CASE(S) FAILED");
        File.WriteAllText(ReportPath, report.ToString());

        if (failCount == 0) Debug.Log("[SO101] Assembly tests: all " + passCount + " cases passed.\n" + report);
        else Debug.LogError("[SO101] Assembly tests: " + failCount + " of " + caseCount + " cases failed.\n" + report);
    }

    #region Case plumbing

    static void BeginCase(string name)
    {
        caseName = name;
        caseFails = 0;
        caseDetail.Length = 0;
    }

    static void Assert(bool ok, string detail)
    {
        if (ok) return;
        caseFails++;
        if (caseDetail.Length < 400)
        {
            if (caseDetail.Length > 0) caseDetail.Append(" | ");
            caseDetail.Append(detail);
        }
    }

    static void EndCase()
    {
        caseCount++;
        if (caseFails == 0) passCount++;
        else failCount++;
        report.AppendLine((caseFails == 0 ? "PASS  " : "FAIL  ") + caseName + (caseFails == 0 ? "" : "   " + caseDetail));
    }

    static void OnLog(string condition, string stackTrace, LogType type)
    {
        if (type == LogType.Error || type == LogType.Exception) logErrors++;
        else if (type == LogType.Warning) logWarnings++;
    }

    #endregion

    #region Helpers

    static AssemblyPart BinPart(string partId)
    {
        return controller.GetBinPart(partId);
    }

    static SnapSocket SocketOf(string partId)
    {
        return controller.GetSocket(partId);
    }

    // Same three calls the mouse layer makes.
    static SnapReject PlaceAttempt(string partId, Vector3 position, Quaternion? rotation, out string message)
    {
        message = null;
        AssemblyPart part = controller.GetBinPart(partId);
        if (part == null) return SnapReject.WrongPart;
        SnapReject reason;
        if (!controller.BeginHold(part, part.transform.position, out reason)) return reason;
        if (rotation.HasValue)
        {
            float angle = Quaternion.Angle(controller.GetSocket(partId) != null ? controller.GetSocket(partId).transform.rotation : Quaternion.identity, rotation.Value);
            controller.SetHeldRotationOffset(angle);
        }
        controller.SetHeldPosition(position);
        return controller.ReleaseHeld(out message);
    }

    static SnapReject PlaceAtSocket(string partId, out string message)
    {
        return PlaceAttempt(partId, SocketOf(partId).transform.position, null, out message);
    }

    static bool Place(string partId)
    {
        string message;
        SnapReject result = PlaceAtSocket(partId, out message);
        return result == SnapReject.None;
    }

    static string ChainOf(Transform transform, Transform root)
    {
        var parts = new List<string>();
        for (Transform walk = transform; walk != null; walk = walk.parent)
        {
            if (walk == root) break;
            parts.Add(walk.name);
        }
        parts.Reverse();
        return string.Join("/", parts.ToArray());
    }

    static Transform FindByPath(Transform root, string path)
    {
        if (string.IsNullOrEmpty(path)) return root;
        return root.Find(path);
    }

    static int CountVisuals(Transform root, string partId)
    {
        int count = 0;
        foreach (Transform transform in root.GetComponentsInChildren<Transform>(true))
        {
            if (transform.name != "Visual") continue;
            AssemblyPart owner = transform.GetComponentInParent<AssemblyPart>();
            if (owner != null && owner.partId == partId) count++;
        }
        return count;
    }

    static string Fmt(Vector3 value)
    {
        return "(" + value.x.ToString("F4", CultureInfo.InvariantCulture) + ", " + value.y.ToString("F4", CultureInfo.InvariantCulture)
            + ", " + value.z.ToString("F4", CultureInfo.InvariantCulture) + ")";
    }

    #endregion

    #region Cases

    static void CheckSceneReferences()
    {
        BeginCase("scene references after AssetDatabase.Refresh");
        Assert(controller.steps != null, "steps asset missing");
        Assert(controller.liveRoot != null, "live root missing");
        Assert(controller.binRoot != null, "bin root missing");
        Assert(controller.ghost != null, "ghost missing");
        Assert(controller.ghostRenderer != null, "ghost renderer missing");
        Assert(controller.ghostValid != null && controller.ghostInvalid != null, "ghost materials missing");
        int missingSocket = 0;
        foreach (AssemblyStepDef step in controller.steps.steps)
            if (controller.GetSocket(step.partId) == null) missingSocket++;
        Assert(missingSocket == 0, missingSocket + " steps have no socket");

        int missingMesh = 0;
        int missingMaterial = 0;
        int parts = 0;
        foreach (MeshFilter filter in UnityEngine.Object.FindObjectsByType<MeshFilter>(FindObjectsSortMode.None))
            if (filter.sharedMesh == null) missingMesh++;
        foreach (MeshRenderer renderer in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            if (renderer.sharedMaterial == null) missingMaterial++;
        foreach (AssemblyPart part in UnityEngine.Object.FindObjectsByType<AssemblyPart>(FindObjectsSortMode.None))
            parts++;
        Assert(missingMesh == 0, missingMesh + " mesh filters without a mesh");
        Assert(missingMaterial == 0, missingMaterial + " renderers without a material");
        Assert(parts == 51, "expected 51 AssemblyPart components (17 reference arm, 17 bin, 17 live root), found " + parts);

        AssemblyUI ui = UnityEngine.Object.FindFirstObjectByType<AssemblyUI>();
        Assert(ui != null && ui.enabled, "AssemblyUI missing or disabled");
        if (ui != null)
        {
            Assert(ui.uiDocument != null, "UIDocument missing on AssemblyUI");
            Assert(ui.uiDocument != null && ui.uiDocument.panelSettings != null, "PanelSettings missing on UIDocument");
            Assert(ui.uiDocument != null && ui.uiDocument.visualTreeAsset != null, "VisualTreeAsset missing on UIDocument");
            Assert(ui.gameState != null && ui.gameState.enabled, "GameStateManager missing or disabled on AssemblyUI");
            Assert(AssemblyUI.JointNames.Length == 6, "Expected 6 joint definitions");
        }

        FirstPersonController player = UnityEngine.Object.FindFirstObjectByType<FirstPersonController>();
        Assert(player != null && player.enabled, "FirstPersonController missing or disabled");
        Assert(player != null && player.cam != null, "FirstPersonController camera missing");

        PartInteractor interactor = UnityEngine.Object.FindFirstObjectByType<PartInteractor>();
        Assert(interactor != null && interactor.enabled, "PartInteractor missing or disabled");
        Assert(interactor != null && interactor.controller == controller, "interactor not wired");
        Assert(interactor != null && interactor.partMask.value != 0, "interactor pick mask empty");
        EndCase();
    }

    static readonly string[][] ValidOrders =
    {
        new[] { "Base", "ServoBase", "RotationPitch", "ServoShoulderLift", "UpperArm", "ServoElbow", "UnderArm",
                "ServoWrist", "WristRollPitch", "ServoWristRoll", "WristRollFollower", "ServoGripper", "MovingJaw",
                "BaseMotorHolder", "WaveShareMountingPlate", "MotorHolderBase", "MotorHolderWrist" },
        new[] { "Base", "BaseMotorHolder", "WaveShareMountingPlate", "RotationPitch", "MotorHolderBase", "UpperArm",
                "UnderArm", "MotorHolderWrist", "WristRollPitch", "WristRollFollower", "MovingJaw",
                "ServoBase", "ServoShoulderLift", "ServoElbow", "ServoWrist", "ServoWristRoll", "ServoGripper" },
        new[] { "Base", "RotationPitch", "ServoBase", "UpperArm", "BaseMotorHolder", "ServoShoulderLift", "UnderArm",
                "MotorHolderBase", "ServoElbow", "WristRollPitch", "ServoWrist", "MotorHolderWrist",
                "WristRollFollower", "ServoWristRoll", "WaveShareMountingPlate", "MovingJaw", "ServoGripper" }
    };

    static void TestPositiveOrders()
    {
        for (int orderIndex = 0; orderIndex < ValidOrders.Length; orderIndex++)
        {
            BeginCase("positive: build order " + (orderIndex + 1) + " of 3");
            controller.ResetAssembly();
            Assert(controller.PlacedCount == 0, "reset did not clear progress");
            string[] order = ValidOrders[orderIndex];
            for (int i = 0; i < order.Length; i++)
            {
                string message;
                SnapReject result = PlaceAtSocket(order[i], out message);
                Assert(result == SnapReject.None, "step " + (i + 1) + " " + order[i] + " rejected: " + result + " " + message);
                Assert(controller.IsPlaced(order[i]), order[i] + " not marked placed");
                Assert(controller.PlacedCount == i + 1, "progress after " + order[i] + " is " + controller.PlacedCount + " expected " + (i + 1));
            }
            Assert(controller.IsComplete, "assembly not complete after the last part");
            EndCase();
        }
    }

    static void TestHierarchyAndPivots()
    {
        // Last positive case left the arm complete in order 3.
        BeginCase("hierarchy and local poses match SO101_Assembled");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssemblyStepsGenerator.AssemblyPrefabPath);
        Assert(prefab != null, "assembly prefab missing");
        if (prefab == null) { EndCase(); return; }

        foreach (AssemblyStepDef step in controller.steps.steps)
        {
            Transform live = controller.GetNode(step.partId);
            Transform source = FindByPath(prefab.transform, step.nodePath);
            Assert(live != null, "live node missing for " + step.partId);
            Assert(source != null, "prefab node missing for " + step.partId + " at " + step.nodePath);
            if (live == null || source == null) continue;
            Assert(live.name == source.name, step.partId + " node name " + live.name + " expected " + source.name);
            float positionError = Vector3.Distance(live.localPosition, source.localPosition);
            float rotationError = Quaternion.Angle(live.localRotation, source.localRotation);
            Assert(positionError <= PositionTolerance, step.partId + " local position off by " + (positionError * 1000f).ToString("F3") + " mm");
            Assert(rotationError <= RotationTolerance, step.partId + " local rotation off by " + rotationError.ToString("F3") + " deg");
            Assert(ChainOf(live, controller.liveRoot) == ChainOf(source, prefab.transform),
                step.partId + " chain " + ChainOf(live, controller.liveRoot) + " expected " + ChainOf(source, prefab.transform));
            Transform visual = live.Find("Visual");
            Assert(visual != null && visual.GetComponent<MeshFilter>() != null && visual.GetComponent<MeshFilter>().sharedMesh != null,
                step.partId + " placed node has no visual");
        }
        EndCase();

        BeginCase("6 joint pivots match the URDF chain within 1 mm");
        var pivotReport = new StringBuilder();
        float worst = SO101Builder.VerifyPivotsAgainstUrdf(controller.liveRoot, pivotReport);
        Assert(worst <= 0.001f, "worst pivot error " + (worst * 1000f).ToString("F3") + " mm");
        report.AppendLine("      pivot detail:");
        foreach (string line in pivotReport.ToString().Split('\n'))
        {
            if (line.Trim().Length > 0) report.AppendLine("      " + line.TrimEnd());
        }
        EndCase();
    }

    static void TestJoints()
    {
        BeginCase("joints: axis, subtree, limits and zero pose");
        var before = new Dictionary<Transform, KeyValuePair<Vector3, Quaternion>>();
        foreach (Transform transform in controller.liveRoot.GetComponentsInChildren<Transform>(true))
            before[transform] = new KeyValuePair<Vector3, Quaternion>(transform.position, transform.rotation);

        string[] jointNames = AssemblyUI.JointNames;
        foreach (string jointName in jointNames)
        {
            JointInfo joint = controller.GetJoint(jointName);
            Assert(joint != null, "joint missing: " + jointName);
            if (joint == null) continue;
            Transform pivot = joint.transform;
            Quaternion zeroRotation = pivot.localRotation;

            // Limits are enforced by clamping.
            controller.SetJointAngle(jointName, joint.minAngle - 20f);
            Assert(Mathf.Abs(joint.currentAngle - joint.minAngle) < 0.01f, jointName + " did not clamp to min");
            controller.SetJointAngle(jointName, joint.maxAngle + 20f);
            Assert(Mathf.Abs(joint.currentAngle - joint.maxAngle) < 0.01f, jointName + " did not clamp to max");
            controller.SetJointAngle(jointName, 0f);
            Assert(Quaternion.Angle(zeroRotation, pivot.localRotation) < 0.01f, jointName + " zero pose not restored");

            // Rotate 12 degrees and compare the whole subtree against an independent prediction.
            Quaternion parentWorld = pivot.parent.rotation;
            Quaternion baseWorld = parentWorld * joint.zeroRotation;
            Vector3 axisWorld = baseWorld * joint.axis;
            Quaternion delta = Quaternion.AngleAxis(12f, axisWorld);
            controller.SetJointAngle(jointName, 12f);

            int movedDescendants = 0;
            foreach (Transform transform in pivot.GetComponentsInChildren<Transform>(true))
            {
                KeyValuePair<Vector3, Quaternion> start = before[transform];
                Vector3 expected = pivot.position + delta * (start.Key - pivot.position);
                Quaternion expectedRotation = delta * start.Value;
                float positionError = Vector3.Distance(transform.position, expected);
                float rotationError = Quaternion.Angle(transform.rotation, expectedRotation);
                Assert(positionError <= 0.0005f, jointName + " subtree " + transform.name + " moved " + (positionError * 1000f).ToString("F3") + " mm off prediction");
                Assert(rotationError <= 0.05f, jointName + " subtree " + transform.name + " rotated " + rotationError.ToString("F3") + " deg off prediction");
                if (Vector3.Distance(transform.position, start.Key) > 0.0001f
                    || Quaternion.Angle(transform.rotation, start.Value) > 0.01f) movedDescendants++;
            }
            Assert(movedDescendants > 0, jointName + " moved nothing");

            // Nothing outside the subtree may move.
            int outsideMoved = 0;
            foreach (KeyValuePair<Transform, KeyValuePair<Vector3, Quaternion>> pair in before)
            {
                if (pair.Key.IsChildOf(pivot)) continue;
                if (Vector3.Distance(pair.Key.position, pair.Value.Key) > 0.0001f) outsideMoved++;
            }
            Assert(outsideMoved == 0, jointName + " moved " + outsideMoved + " transform(s) outside its subtree");
            controller.SetJointAngle(jointName, 0f);
        }

        // Random pose then zero, and compare the whole arm against the assembled pose.
        foreach (string jointName in jointNames) controller.SetJointAngle(jointName, 20f);
        controller.ZeroPose();
        foreach (KeyValuePair<Transform, KeyValuePair<Vector3, Quaternion>> pair in before)
        {
            Assert(Vector3.Distance(pair.Key.position, pair.Value.Key) <= 0.00001f, pair.Key.name + " not restored after zero pose");
            Assert(Quaternion.Angle(pair.Key.rotation, pair.Value.Value) <= 0.01f, pair.Key.name + " rotation not restored after zero pose");
        }
        EndCase();
    }

    static void TestRejections()
    {
        BeginCase("reject: wrong part on a socket");
        controller.ResetAssembly();
        Assert(Place("Base"), "setup place Base failed");
        Assert(Place("RotationPitch"), "setup place RotationPitch failed");
        string message;
        // UpperArm belongs on the shoulder socket; the base motor holder socket sits at the base frame.
        SnapReject result = PlaceAttempt("UpperArm", SocketOf("BaseMotorHolder").transform.position, null, out message);
        Assert(result == SnapReject.WrongPart, "expected WrongPart, got " + result);
        Assert(message == "Wrong part", "message was '" + message + "'");
        Assert(controller.PlacedCount == 2, "placed count changed to " + controller.PlacedCount);
        Assert(!controller.IsPlaced("UpperArm"), "wrong part was placed anyway");
        Assert(BinPart("UpperArm").transform.Find("Visual").gameObject.activeSelf,
            "wrong part did not return to the bin");
        EndCase();

        BeginCase("reject: prerequisite missing");
        controller.ResetAssembly();
        result = PlaceAttempt("RotationPitch", SocketOf("RotationPitch").transform.position, null, out message);
        Assert(result == SnapReject.PrerequisiteMissing, "expected PrerequisiteMissing, got " + result);
        Assert(message == "Install Base first", "message was '" + message + "'");
        Assert(controller.PlacedCount == 0, "placed count changed to " + controller.PlacedCount);
        Assert(BinPart("RotationPitch").transform.Find("Visual").parent == BinPart("RotationPitch").transform,
            "rejected part did not return to the bin");
        EndCase();

        BeginCase("reject: outside snap distance");
        controller.ResetAssembly();
        Vector3 far = SocketOf("Base").transform.position + new Vector3(0.12f, 0f, 0f);
        result = PlaceAttempt("Base", far, null, out message);
        Assert(result == SnapReject.TooFar, "expected TooFar, got " + result);
        Assert(message == "Too far", "message was '" + message + "'");
        Assert(controller.PlacedCount == 0, "placed count changed");
        EndCase();

        BeginCase("reject: outside snap angle, then accepted with Assist");
        controller.ResetAssembly();
        controller.SetAssist(false);
        AssemblyPart basePart = BinPart("Base");
        SnapReject reason;
        Assert(controller.BeginHold(basePart, basePart.transform.position, out reason), "BeginHold failed: " + reason);
        controller.SetHeldPosition(SocketOf("Base").transform.position);
        controller.RotateHeld(2);
        Assert(controller.Evaluate(out string _) == SnapReject.WrongOrientation, "evaluate did not report WrongOrientation");
        result = controller.ReleaseHeld(out message);
        Assert(result == SnapReject.WrongOrientation, "expected WrongOrientation, got " + result);
        Assert(message == "Wrong orientation", "message was '" + message + "'");
        Assert(controller.PlacedCount == 0, "placed count changed");

        controller.SetAssist(true);
        Assert(controller.BeginHold(basePart, basePart.transform.position, out reason), "BeginHold failed with assist on");
        controller.SetHeldPosition(SocketOf("Base").transform.position);
        controller.RotateHeld(2);
        result = controller.ReleaseHeld(out message);
        Assert(result == SnapReject.None, "assist did not accept the rotated part, got " + result);
        Assert(controller.IsPlaced("Base"), "assist accept did not place Base");
        controller.SetAssist(false);
        EndCase();

        BeginCase("reject: socket already occupied");
        controller.ResetAssembly();
        Assert(Place("Base"), "setup place Base failed");
        AssemblyPart placedBase = BinPart("Base");
        Assert(!controller.BeginHold(placedBase, placedBase.transform.position, out reason), "placed part could be picked up again");
        Assert(reason == SnapReject.AlreadyPlaced, "expected AlreadyPlaced, got " + reason);
        Assert(controller.LastMessage == "Already placed", "message was '" + controller.LastMessage + "'");
        Assert(controller.PlacedCount == 1, "placed count changed to " + controller.PlacedCount);
        Transform visual = controller.GetNode("Base").Find("Visual");
        Assert(visual != null && visual.parent == controller.GetNode("Base"), "placed visual left its node");
        EndCase();
    }

    static void TestUndoAndReset()
    {
        BeginCase("undo: blocked while a dependent part is placed");
        controller.ResetAssembly();
        Assert(Place("Base"), "setup place Base failed");
        Assert(Place("RotationPitch"), "setup place RotationPitch failed");
        // RotationPitch depends on Base, so Base may not be removed while it is placed.
        Assert(!controller.UndoPart("Base", out string message), "removing a part with a dependent was not blocked");
        Assert(message == "Remove Rotation Pitch first", "message was '" + message + "'");
        Assert(controller.PlacedCount == 2, "placed count changed to " + controller.PlacedCount);
        EndCase();

        BeginCase("undo: restores the last part to its exact bin pose");
        Vector3 binPosition = BinPart("RotationPitch").transform.position;
        Quaternion binRotation = BinPart("RotationPitch").transform.rotation;
        Assert(controller.Undo(out message), "undo failed: " + message);
        Assert(controller.PlacedCount == 1, "placed count after undo " + controller.PlacedCount);
        Assert(!controller.IsPlaced("RotationPitch"), "RotationPitch still placed");
        Assert(Vector3.Distance(BinPart("RotationPitch").transform.position, binPosition) <= 0.0001f, "bin position not restored");
        Assert(Quaternion.Angle(BinPart("RotationPitch").transform.rotation, binRotation) <= 0.01f, "bin rotation not restored");
        Assert(BinPart("RotationPitch").transform.Find("Visual").parent == BinPart("RotationPitch").transform, "visual not back in the bin");
        Collider collider = BinPart("RotationPitch").transform.Find("Visual").GetComponent<Collider>();
        Assert(collider != null && collider.enabled, "pick collider not re-enabled");
        Assert(controller.GetNode("RotationPitch").Find("Visual") == null, "visual stayed on the node after undo");
        EndCase();

        BeginCase("reset: returns to the initial state, twice in a row");
        controller.ResetAssembly();
        Assert(Place("Base"), "place Base failed");
        Assert(Place("RotationPitch"), "place RotationPitch failed");
        Assert(Place("UpperArm"), "place UpperArm failed");
        controller.SetJointAngle("shoulder_pan", 40f);
        Assert(controller.PlacedCount == 3, "setup did not place 3 parts");
        controller.ResetAssembly();
        Assert(controller.PlacedCount == 0, "reset left " + controller.PlacedCount + " parts placed");
        Assert(!controller.IsComplete, "reset left the arm complete");
        foreach (AssemblyStepDef step in controller.steps.steps)
        {
            Assert(!controller.IsPlaced(step.partId), step.partId + " still placed after reset");
            Assert(controller.GetNode(step.partId).Find("Visual") == null, step.partId + " node still has a visual after reset");
            Transform visual = BinPart(step.partId).transform.Find("Visual");
            Assert(visual != null && visual.parent == BinPart(step.partId).transform, step.partId + " visual not back in the bin");
            Collider box = visual != null ? visual.GetComponent<Collider>() : null;
            Assert(box != null && box.enabled, step.partId + " pick collider disabled after reset");
        }
        foreach (string jointName in AssemblyUI.JointNames)
        {
            JointInfo joint = controller.GetJoint(jointName);
            Assert(joint != null && Mathf.Abs(joint.currentAngle) < 0.01f, jointName + " not at zero after reset");
        }

        // Second reset must change nothing at all.
        var snapshot = new Dictionary<Transform, KeyValuePair<Vector3, Quaternion>>();
        foreach (Transform transform in controller.binRoot.GetComponentsInChildren<Transform>(true))
            snapshot[transform] = new KeyValuePair<Vector3, Quaternion>(transform.position, transform.rotation);
        controller.ResetAssembly();
        int moved = 0;
        foreach (KeyValuePair<Transform, KeyValuePair<Vector3, Quaternion>> pair in snapshot)
        {
            if (pair.Key == null) continue;
            if (Vector3.Distance(pair.Key.position, pair.Value.Key) > 0.000001f) moved++;
            else if (Quaternion.Angle(pair.Key.rotation, pair.Value.Value) > 0.001f) moved++;
        }
        Assert(moved == 0, "second reset moved " + moved + " transforms");
        Assert(controller.PlacedCount == 0, "second reset changed the placed count");
        EndCase();
    }

    static void TestRobustness()
    {
        BeginCase("robustness: same part twice, off screen release, below table");
        controller.ResetAssembly();
        AssemblyPart basePart = BinPart("Base");
        SnapReject reason;
        Assert(controller.BeginHold(basePart, basePart.transform.position, out reason), "first hold failed");
        Assert(!controller.BeginHold(basePart, basePart.transform.position, out reason), "second hold on the same part was accepted");
        Assert(reason == SnapReject.NotHeld, "second hold reason " + reason);
        controller.SetHeldPosition(SocketOf("Base").transform.position);
        Assert(controller.ReleaseHeld(out string message) == SnapReject.None, "release after double hold failed: " + message);
        Assert(controller.PlacedCount == 1, "double hold placed " + controller.PlacedCount + " parts");

        // Release far outside the drag bounds: the part must be clamped, rejected and returned.
        var visual = BinPart("RotationPitch").transform.Find("Visual") as Transform;
        Transform binPartTransform = BinPart("RotationPitch").transform;
        Assert(controller.BeginHold(BinPart("RotationPitch"), binPartTransform.position, out reason), "hold failed");
        controller.SetHeldPosition(new Vector3(500f, -500f, 500f));
        Assert(binPartTransform.position.y > 0f, "held part was not clamped above the table, y = " + binPartTransform.position.y.ToString("F3"));
        Assert(controller.ReleaseHeld(out message) != SnapReject.None, "drop way outside was accepted");
        Assert(binPartTransform.Find("Visual") != null && binPartTransform.Find("Visual").parent == binPartTransform, "off screen part lost");

        // Drag below the table plane: clamped, then released inside the snap distance.
        Assert(controller.BeginHold(BinPart("RotationPitch"), binPartTransform.position, out reason), "hold failed");
        controller.SetHeldPosition(new Vector3(SocketOf("RotationPitch").transform.position.x, -3f, SocketOf("RotationPitch").transform.position.z));
        Assert(binPartTransform.position.y > 0f, "part went below the table, y = " + binPartTransform.position.y.ToString("F3"));
        Assert(controller.ReleaseHeld(out message) == SnapReject.None, "clamped drop into the socket was rejected: " + message);
        Assert(controller.IsPlaced("RotationPitch"), "clamped drop did not place the part");
        EndCase();

        BeginCase("robustness: no part lost or duplicated");
        controller.ResetAssembly();
        int expected = controller.steps.steps.Length;
        Assert(controller.PlacedCount == 0, "expected an empty assembly");
        int binVisuals = 0;
        // Other robots' parts sit in the same bin but are inactive during an arm session.
        foreach (Transform child in controller.binRoot)
            if (child.gameObject.activeSelf && child.Find("Visual") != null) binVisuals++;
        Assert(binVisuals == expected, "bin holds " + binVisuals + " visuals, expected " + expected);
        foreach (AssemblyStepDef step in controller.steps.steps)
        {
            int copies = 0;
            copies += CountVisuals(controller.liveRoot, step.partId);
            copies += CountVisuals(controller.binRoot, step.partId);
            Assert(copies == 1, step.partId + " has " + copies + " visuals");
        }
        EndCase();
    }

    #endregion
}
