using UnityEngine;

// Metadata for one printed part, used by the assembly and snap logic. No behaviour: the assembly
// simulator adds its own drag, snap and attachment code on top of this.
public class AssemblyPart : MonoBehaviour
{
    [Tooltip("Stable id used by SnapSocket.acceptedPartId, for example RotationPitch.")]
    public string partId;
    public string displayName;
    [Tooltip("Parts that must already be assembled before this part can be attached.")]
    public string[] prerequisitePartIds;
    [Tooltip("Sockets owned by this part. Filled in by the prefab builder.")]
    public SnapSocket[] sockets;
}
