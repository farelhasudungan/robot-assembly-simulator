using UnityEngine;

// First person walk and look for the assembly room. Movement uses a CharacterController, so the player
// walks on the floor and is blocked by the tables and walls without any Rigidbody. The mouse looks while
// the cursor is locked; Tab releases the cursor so the assembly UI can be clicked, and locks it again.
public class FirstPersonController : MonoBehaviour
{
    public Camera cam;
    public float walkSpeed = 2.4f;
    public float runSpeed = 4.2f;
    [Tooltip("Degrees per pixel of mouse movement.")]
    public float lookSensitivity = 0.12f;
    public float gravity = -18f;
    public float minPitch = -80f;
    public float maxPitch = 80f;

    IInputBackend input;
    CharacterController body;
    float pitch;
    float verticalVelocity;
    bool lookActive = true;
    int skipLookFrames;

    // True while the cursor is locked, which is also when world picking through the crosshair is allowed.
    public bool LookActive { get { return lookActive; } }

    void Awake()
    {
        input = new DefaultInputBackend();
        body = GetComponent<CharacterController>();
        if (cam == null) cam = GetComponentInChildren<Camera>();
        SetLookActive(true);
    }

    void Update()
    {
        if (input == null || !input.Available) return;
        if (input.ToggleCursorPressed) SetLookActive(!lookActive);

        if (lookActive)
        {
            // The first delta after the cursor is locked can jump by the whole screen, and some platforms
            // report spikes, so drop the first frame and clamp the rest.
            Vector2 delta = input.PointerDelta;
            if (skipLookFrames > 0)
            {
                skipLookFrames--;
                delta = Vector2.zero;
            }
            delta.x = Mathf.Clamp(delta.x, -120f, 120f);
            delta.y = Mathf.Clamp(delta.y, -120f, 120f);
            pitch = Mathf.Clamp(pitch - delta.y * lookSensitivity, minPitch, maxPitch);
            transform.Rotate(0f, delta.x * lookSensitivity, 0f, Space.Self);
            if (cam != null) cam.transform.localRotation = Quaternion.Euler(pitch, 0f, 0f);
        }

        Vector2 move = lookActive ? input.Move : Vector2.zero;
        float speed = input.Run ? runSpeed : walkSpeed;
        Vector3 direction = transform.right * move.x + transform.forward * move.y;
        verticalVelocity = verticalVelocity > -25f ? verticalVelocity + gravity * Time.deltaTime : -25f;
        Vector3 velocity = direction * speed;
        velocity.y = verticalVelocity;
        if (body != null) body.Move(velocity * Time.deltaTime);
    }

    public void SetLookActive(bool active)
    {
        lookActive = active;
        skipLookFrames = 1;
        // Only touch the real cursor while the game runs, so editor tools can use this class too.
        if (!Application.isPlaying) return;
        Cursor.lockState = active ? CursorLockMode.Locked : CursorLockMode.None;
        Cursor.visible = !active;
    }

    // Used by the station to put the player back at the start of the room.
    public void Teleport(Vector3 position, float yawDegrees)
    {
        if (body != null) body.enabled = false;
        transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yawDegrees, 0f));
        if (body != null) body.enabled = true;
        verticalVelocity = 0f;
    }
}
