using UnityEngine;

// A flat icon that hovers in the air, bobs gently and always turns its face to the camera (around the
// vertical axis only, so it stays upright). Put it on a quad: the quad's visible side faces -Z.
public class FloatingIcon : MonoBehaviour
{
    [Tooltip("Height of the centre of the bob above the parent, in metres.")]
    public float height = 1.1f;
    public float bobAmplitude = 0.06f;
    [Tooltip("Bobs per second.")]
    public float bobSpeed = 0.5f;

    Camera cam;

    void LateUpdate()
    {
        if (cam == null || !cam.isActiveAndEnabled) cam = Camera.main;

        Vector3 local = transform.localPosition;
        local.y = height + Mathf.Sin(Time.time * bobSpeed * Mathf.PI * 2f) * bobAmplitude;
        transform.localPosition = local;

        if (cam == null) return;
        Vector3 away = transform.position - cam.transform.position;
        away.y = 0f;
        if (away.sqrMagnitude > 1e-6f) transform.rotation = Quaternion.LookRotation(away, Vector3.up);
    }
}
