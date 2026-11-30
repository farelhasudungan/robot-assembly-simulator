using UnityEngine;

// Per pivot joint data, copied from the follower URDF (SO101/so101_new_calib.urdf).
// Attached to the root of every part prefab that owns a URDF joint, so the root transform is the
// joint pivot. The axis is already converted to Unity space (see SO101Builder for the convention)
// and lives in this transform's local frame, so SetAngle always turns the part the same way the
// real joint turns.
public class JointInfo : MonoBehaviour
{
    public string jointName;
    public Vector3 axis = Vector3.up;
    [Tooltip("Minimum angle in degrees, from the URDF joint limit.")]
    public float minAngle = -180f;
    [Tooltip("Maximum angle in degrees, from the URDF joint limit.")]
    public float maxAngle = 180f;
    public float currentAngle;
    [Tooltip("URDF zero pose as a local rotation. SetAngle multiplies onto this, so angle 0 is the URDF zero pose.")]
    public Quaternion zeroRotation = Quaternion.identity;

    // No allocation, no Unity API calls beyond the transform write.
    public void SetAngle(float degrees)
    {
        currentAngle = Mathf.Clamp(degrees, minAngle, maxAngle);
        transform.localRotation = zeroRotation * Quaternion.AngleAxis(currentAngle, axis);
    }
}
