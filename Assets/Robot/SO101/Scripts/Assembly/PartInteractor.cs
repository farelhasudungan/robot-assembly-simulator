using System;
using UnityEngine;

// First person interaction with the assembly parts. The pick ray is the crosshair, because the cursor is
// locked while looking around. A held part is carried on the crosshair, using the same horizontal drag
// plane as before so the snap rules do not change. Also publishes the hovered part under the crosshair
// via HoverChanged so the HUD displays contextual pick labels with zero per-frame allocations.
public class PartInteractor : MonoBehaviour
{
    public AssemblyController controller;
    public Camera cam;
    public FirstPersonController player;
    public GameStateManager gameState;
    [Tooltip("Layers that can be picked. Must contain the Part layer only.")]
    public LayerMask partMask = ~0;
    public float maxPickDistance = 3.5f;

    IInputBackend input;
    AssemblyPart hoveredPart;

    public AssemblyPart HoveredPart { get { return hoveredPart; } }
    public event Action<AssemblyPart> HoverChanged;

    static readonly Vector3 Crosshair = new Vector3(0.5f, 0.5f, 0f);

    void Awake()
    {
        input = new DefaultInputBackend();
        if (cam == null) cam = Camera.main;
        if (player == null) player = GetComponentInParent<FirstPersonController>();
        if (gameState == null) gameState = FindAnyObjectByType<GameStateManager>();
    }

    void Update()
    {
        if (controller == null || cam == null || input == null || !input.Available) return;
        bool canControl = (gameState == null || gameState.CanControlPlayer) && (player == null || player.LookActive);
        if (!canControl)
        {
            SetHovered(null);
            return;
        }

        if (input.UndoPressed)
        {
            controller.Undo(out string _);
            return;
        }

        if (!controller.IsHolding)
        {
            AssemblyPart hitPart = RaycastPart();
            SetHovered(hitPart);
            if (input.PrimaryPressed && hitPart != null) TryPick(hitPart);
            return;
        }

        SetHovered(null);

        int steps = input.RotateSteps;
        if (steps != 0) controller.RotateHeld(steps);

        // Carry on the crosshair, centering the part's visible 3D mesh on the crosshair point so
        // parts whose URDF pivot is offset from their mesh never float away from the reticle.
        UpdateCarriedPosition();

        if (!input.PrimaryHeld) controller.ReleaseHeld(out string _);
    }

    void UpdateCarriedPosition()
    {
        Ray ray = cam.ViewportPointToRay(Crosshair);
        float planeY = controller.HeldVisualPlaneY;
        var plane = new Plane(Vector3.up, new Vector3(0f, planeY, 0f));
        Vector3 targetPoint;
        if (plane.Raycast(ray, out float enter) && enter > 0.1f && enter <= maxPickDistance)
        {
            targetPoint = ray.GetPoint(enter);
        }
        else
        {
            // When looking above the horizon or very flat, hold smoothly in front of the player at Ghost height.
            Vector3 flatForward = new Vector3(ray.direction.x, 0f, ray.direction.z);
            if (flatForward.sqrMagnitude < 0.0001f) flatForward = transform.forward;
            flatForward.Normalize();
            targetPoint = cam.transform.position + flatForward * 1.15f;
            targetPoint.y = planeY;
        }
        controller.SetHeldVisualCenter(targetPoint);
    }

    AssemblyPart RaycastPart()
    {
        Ray ray = cam.ViewportPointToRay(Crosshair);
        if (!Physics.Raycast(ray, out RaycastHit hit, maxPickDistance, partMask, QueryTriggerInteraction.Ignore)) return null;
        return hit.collider.GetComponentInParent<AssemblyPart>();
    }

    void SetHovered(AssemblyPart part)
    {
        if (ReferenceEquals(hoveredPart, part)) return;
        hoveredPart = part;
        HoverChanged?.Invoke(hoveredPart);
    }

    void TryPick(AssemblyPart part)
    {
        if (part == null) return;
        // Preserve the part's exact table orientation on pickup so the player rotates it manually with Q / E!
        if (!controller.BeginHold(part, part.transform.position, out SnapReject ignored, keepCurrentRotation: true)) return;

        // Pull the part's visible 3D mesh center straight to the crosshair immediately on pickup.
        UpdateCarriedPosition();
    }
}
