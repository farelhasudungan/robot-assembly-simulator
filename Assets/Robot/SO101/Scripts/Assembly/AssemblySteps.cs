using System;
using UnityEngine;

// One assembly step per printed part. Generated from SO101_Assembled by
// Tools > SO101 > Generate Assembly Steps, so the data always matches the prefab.
// The order in this asset is only a display order: a step is allowed as soon as all of its
// prerequisites are placed, so the player is free to build in any valid order.
[Serializable]
public class AssemblyStepDef
{
    public string partId;
    public string displayName;
    [Tooltip("Path of the part node inside the assembly, for example Base/ShoulderPan.")]
    public string nodePath;
    [Tooltip("Path of the node this part parents to. Empty for the root part.")]
    public string parentNodePath;
    [Tooltip("Ancestor part ids, nearest first. All of them must be placed before this part.")]
    public string[] prerequisitePartIds;
    public Vector3 targetLocalPosition;
    public Quaternion targetLocalRotation;
    [Tooltip("URDF joint owned by this part, empty when the part has no joint.")]
    public string jointName;
    public Vector3 jointAxis = Vector3.up;
    public float jointMinAngle;
    public float jointMaxAngle;
}

// Step list plus the rules that the assembly state machine reads. One asset, no behaviour.
[CreateAssetMenu(menuName = "SO101/Assembly Steps", fileName = "AssemblySteps")]
public class AssemblySteps : ScriptableObject
{
    public AssemblyStepDef[] steps = new AssemblyStepDef[0];

    public AssemblyStepDef Find(string partId)
    {
        if (string.IsNullOrEmpty(partId)) return null;
        for (int i = 0; i < steps.Length; i++)
        {
            if (steps[i].partId == partId) return steps[i];
        }
        return null;
    }

    public int IndexOf(string partId)
    {
        for (int i = 0; i < steps.Length; i++)
        {
            if (steps[i].partId == partId) return i;
        }
        return -1;
    }
}
