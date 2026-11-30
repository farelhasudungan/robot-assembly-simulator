using UnityEngine;

// Empty child of a part prefab that marks where the next part snaps on. Its local pose is exact by
// construction: the assembly was built by parenting each part instance to the socket with the same
// local position and rotation, so snapping is just "make the local pose match this transform".
public class SnapSocket : MonoBehaviour
{
    [Tooltip("partId of the part allowed to snap here.")]
    public string acceptedPartId;
    [Tooltip("Maximum distance in meters between the dragged part root and this socket.")]
    public float snapDistance = 0.03f;
    [Tooltip("Maximum angle in degrees between the dragged part and this socket.")]
    public float snapAngle = 25f;
}
