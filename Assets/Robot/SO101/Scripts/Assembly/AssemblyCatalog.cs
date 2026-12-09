using System;
using UnityEngine;

// One robot that can be assembled: the steps that define the parts and the skeleton prefab that is
// spawned on the assembly table when the player starts. Adding a second robot means adding an entry here,
// with its own generated steps asset and skeleton prefab.
[Serializable]
public class RobotAssemblyEntry
{
    public string displayName = "SO-101 Follower";
    [TextArea] public string description = "Six axis printed arm, 11 printed parts and 6 servos.";
    public AssemblySteps steps;
    public GameObject skeletonPrefab;
    [Tooltip("Height added to the spawn point, so a robot with a different base rests on the table.")]
    public float spawnHeightOffset;
    [Tooltip("Educational guide book shown in the Guide Book modal ([G]) for this robot.")]
    public AssemblyGuideBook guideBook;
}

[CreateAssetMenu(menuName = "SO101/Robot Assembly Catalog", fileName = "RobotAssemblyCatalog")]
public class AssemblyCatalog : ScriptableObject
{
    public RobotAssemblyEntry[] robots = new RobotAssemblyEntry[0];

    public int Count { get { return robots != null ? robots.Length : 0; } }

    public RobotAssemblyEntry Get(int index)
    {
        if (robots == null || index < 0 || index >= robots.Length) return null;
        return robots[index];
    }
}
