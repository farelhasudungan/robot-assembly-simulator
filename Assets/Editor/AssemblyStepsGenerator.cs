using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

// Generates Assets/Robot/SO101/Data/AssemblySteps.asset from SO101_Assembled.prefab, so the dependency
// data can never drift from the prefab. Safe to run repeatedly: the asset is updated in place, so its
// GUID and every reference to it survive.
public static class AssemblyStepsGenerator
{
    public const string AssemblyPrefabPath = "Assets/Robot/SO101/Prefabs/Assembly/SO101_Assembled.prefab";
    public const string StepsFolder = "Assets/Robot/SO101/Data";
    public const string StepsAssetPath = StepsFolder + "/AssemblySteps.asset";

    [MenuItem("Tools/SO101/Generate Assembly Steps")]
    public static void GenerateFromMenu()
    {
        AssemblySteps asset = Generate();
        Debug.Log("[SO101] Generated " + asset.steps.Length + " assembly steps into " + StepsAssetPath);
        foreach (AssemblyStepDef step in asset.steps)
        {
            var line = new StringBuilder();
            line.Append("  ").Append(step.partId).Append("  parent=").Append(step.parentNodePath)
                .Append("  requires=").Append(step.prerequisitePartIds.Length == 0 ? "nothing" : string.Join(",", step.prerequisitePartIds));
            Debug.Log(line.ToString());
        }
    }

    public static AssemblySteps Generate()
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssemblyPrefabPath);
        if (prefab == null) throw new FileNotFoundException("Assembly prefab not found: " + AssemblyPrefabPath);
        Transform root = prefab.transform;

        var steps = new List<AssemblyStepDef>();
        foreach (AssemblyPart part in prefab.GetComponentsInChildren<AssemblyPart>(true))
        {
            var step = new AssemblyStepDef
            {
                partId = part.partId,
                displayName = string.IsNullOrEmpty(part.displayName) ? part.partId : part.displayName,
                nodePath = RelativePath(root, part.transform),
                parentNodePath = part.transform.parent == root ? string.Empty : RelativePath(root, part.transform.parent),
                targetLocalPosition = part.transform.localPosition,
                targetLocalRotation = part.transform.localRotation
            };

            var prerequisites = new List<string>();
            for (Transform walk = part.transform.parent; walk != null && walk != root; walk = walk.parent)
            {
                AssemblyPart ancestor = walk.GetComponent<AssemblyPart>();
                if (ancestor != null) prerequisites.Add(ancestor.partId);
            }
            step.prerequisitePartIds = prerequisites.ToArray();

            JointInfo joint = part.GetComponent<JointInfo>();
            if (joint != null)
            {
                step.jointName = joint.jointName;
                step.jointAxis = joint.axis;
                step.jointMinAngle = joint.minAngle;
                step.jointMaxAngle = joint.maxAngle;
            }
            steps.Add(step);
        }

        if (!AssetDatabase.IsValidFolder(StepsFolder))
        {
            Stl2Mesh.EnsureFolder(StepsFolder);
        }
        var asset = AssetDatabase.LoadAssetAtPath<AssemblySteps>(StepsAssetPath);
        if (asset == null)
        {
            asset = ScriptableObject.CreateInstance<AssemblySteps>();
            AssetDatabase.CreateAsset(asset, StepsAssetPath);
        }
        asset.steps = steps.ToArray();
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssets();
        return asset;
    }

    static string RelativePath(Transform root, Transform item)
    {
        var parts = new List<string>();
        for (Transform walk = item; walk != null && walk != root; walk = walk.parent) parts.Add(walk.name);
        parts.Reverse();
        return string.Join("/", parts.ToArray());
    }
}
