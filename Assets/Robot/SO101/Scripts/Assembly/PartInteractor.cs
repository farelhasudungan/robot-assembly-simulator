using UnityEngine;

// First person interaction with the assembly parts. The pick ray is the crosshair, because the cursor is
// locked while looking around. A held part is carried on the crosshair, using the same horizontal drag
// plane as before so the snap rules do not change. Tab releases the cursor for the UI, and while it is
// free the world is left alone so clicks reach the canvas.
// No per frame allocations: one ray struct, one plane struct, cached references.
public class PartInteractor : MonoBehaviour
{
    public AssemblyController controller;
    public Camera cam;
    public FirstPersonController player;
    [Tooltip("Layers that can be picked. Must contain the Part layer only.")]
    public LayerMask partMask = ~0;
    public float maxPickDistance = 3.5f;

    IInputBackend input;

    static readonly Vector3 Crosshair = new Vector3(0.5f, 0.5f, 0f);

    void Awake()
    {
        input = new DefaultInputBackend();
        if (cam == null) cam = Camera.main;
        if (player == null) player = GetComponentInParent<FirstPersonController>();
    }

    void Update()
    {
        if (controller == null || cam == null || input == null || !input.Available) return;
        if (player != null && !player.LookActive) return;

        if (input.UndoPressed)
        {
            controller.Undo(out string _);
            return;
        }

        if (!controller.IsHolding)
        {
            if (input.PrimaryPressed) TryPick();
            return;
        }

        int steps = input.RotateSteps;
        if (steps != 0) controller.RotateHeld(steps);

        // Carry on the crosshair. The plane sits at the height of the part's own target, which the
        // controller works out when the part is picked up.
        Ray ray = cam.ViewportPointToRay(Crosshair);
        var plane = new Plane(Vector3.up, new Vector3(0f, controller.HeldHeight, 0f));
        if (plane.Raycast(ray, out float enter) && enter > 0f) controller.UpdateHeldPoint(ray.GetPoint(enter));

        if (!input.PrimaryHeld) controller.ReleaseHeld(out string _);
    }

    void TryPick()
    {
        Ray ray = cam.ViewportPointToRay(Crosshair);
        if (!Physics.Raycast(ray, out RaycastHit hit, maxPickDistance, partMask, QueryTriggerInteraction.Ignore)) return;
        AssemblyPart part = hit.collider.GetComponentInParent<AssemblyPart>();
        if (part == null) return;
        if (!controller.BeginHold(part, part.transform.position, out SnapReject ignored)) return;

        // Pull the part straight to the crosshair instead of keeping a grab offset, which is what first
        // person carrying expects.
        var plane = new Plane(Vector3.up, new Vector3(0f, controller.HeldHeight, 0f));
        if (plane.Raycast(ray, out float enter) && enter > 0f) controller.UpdateHeldPoint(ray.GetPoint(enter));
    }
}
