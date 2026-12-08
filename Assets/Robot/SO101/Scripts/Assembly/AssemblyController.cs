using System;
using System.Collections.Generic;
using UnityEngine;

public enum SnapReject
{
    None = 0,
    NotHeld,
    WrongPart,
    PrerequisiteMissing,
    TooFar,
    WrongOrientation,
    AlreadyPlaced
}

// Core assembly state machine. It owns which parts are placed, the single held part, the snap rules,
// undo and reset. The mouse layer (PartInteractor) and the test runner both drive it through the same
// BeginHold / SetHeldPosition / RotateHeld / ReleaseHeld calls, so no input device is needed to test it.
//
// How a part is placed: the live assembly root already contains the full node skeleton (link pivots with
// JointInfo, plus one node per printed part with its Visual removed). Placing a part moves that part's
// Visual from the bin instance into its node, so the part ends up on its exact target local pose by
// construction and the kinematic chain is never rebuilt. Undo moves the Visual back.
//
// Servos are not player actions: each printed part owns zero or more servo placeholder nodes, and their
// visuals are switched on when that printed part is placed.
public class AssemblyController : MonoBehaviour
{
    public const float RotateStepDegrees = 15f;
    const float HoldRangeAboveTable = 0.45f;
    const float ReturnDuration = 0.25f;
    const int ReturnSlots = 4;

    [Header("Data")]
    public AssemblySteps steps;
    [Tooltip("Live assembly root: full node skeleton, printed part visuals removed.")]
    public Transform liveRoot;
    [Tooltip("Parts bin root, one child per part prefab instance.")]
    public Transform binRoot;

    [Header("Ghost")]
    public Transform ghost;
    public Transform ghostMesh;
    public MeshRenderer ghostRenderer;
    public Material ghostValid;
    public Material ghostInvalid;

    [Header("Snap rules")]
    [Tooltip("Maximum distance in meters between the held part root and the socket.")]
    public float snapDistance = 0.03f;
    [Tooltip("Maximum angle in degrees between the held part and the socket. Ignored when Assist is on.")]
    public float snapAngle = 25f;
    public bool assist;
    public bool guided = true;

    public event Action StateChanged;
    public event Action<string> MessageShown;

    class Placement
    {
        public AssemblyStepDef step;
        public Transform node;
        public AssemblyPart binPart;
        public Transform binVisual;
        public MeshFilter binMeshFilter;
        public Collider binCollider;
        public Material binMaterial;
        public Vector3 binPosition;
        public Quaternion binRotation;
        public Vector3 visualLocalPosition;
        public Quaternion visualLocalRotation;
        public SnapSocket socket;
        public Transform assemblyVisual;
        public bool placed;
    }

    struct ReturnTween
    {
        public Transform target;
        public Vector3 from;
        public Quaternion fromRotation;
        public Vector3 to;
        public Quaternion toRotation;
        public float time;
        public float duration;
        public bool active;
    }

    Placement[] placements = new Placement[0];
    readonly Dictionary<string, Placement> byId = new Dictionary<string, Placement>();
    readonly Dictionary<string, JointInfo> joints = new Dictionary<string, JointInfo>();
    readonly Dictionary<string, Transform> assemblyNodes = new Dictionary<string, Transform>();
    readonly List<Placement> placedOrder = new List<Placement>();
    readonly ReturnTween[] returns = new ReturnTween[ReturnSlots];
    SnapSocket[] sockets = new SnapSocket[0];
    int[] socketOwner = new int[0];

    bool built;
    bool holding;
    Placement held;
    Transform heldTransform;
    Vector3 heldGrabOffset;
    float heldY;
    int heldYawSteps;
    Quaternion heldBaseRotation;
    float dragMinY;
    float dragMaxY;
    bool dragBoundsValid;
    float dragMinX, dragMaxX, dragMinZ, dragMaxZ;

    Renderer hintRenderer;
    Material hintOriginalMaterial;
    float hintTimer;

    public string LastMessage { get; private set; }
    // True between Begin and End: an assembly session is running for one spawned robot skeleton.
    public bool Active { get; private set; }
    public bool IsHolding { get { return holding; } }
    public int PlacedCount { get { return placedOrder.Count; } }
    public int TotalCount { get { return placements.Length; } }
    public bool IsComplete { get { return placements.Length > 0 && placedOrder.Count == placements.Length; } }
    public bool Assist { get { return assist; } }
    public bool Guided { get { return guided; } }
    public bool HasJoints { get { return joints.Count > 0; } }

    // Exact 3D world vector from the held part's URDF root pivot to its visible mesh center
    // (computed via TransformPoint so it is never stale immediately after position/rotation updates).
    public Vector3 HeldVisualWorldOffset
    {
        get
        {
            if (!holding || held == null || heldTransform == null || held.binVisual == null) return Vector3.zero;
            if (held.binMeshFilter != null && held.binMeshFilter.sharedMesh != null)
            {
                Vector3 worldCenter = held.binVisual.TransformPoint(held.binMeshFilter.sharedMesh.bounds.center);
                return worldCenter - heldTransform.position;
            }
            Renderer r = held.binVisual.GetComponent<Renderer>();
            return r != null ? (r.bounds.center - heldTransform.position) : Vector3.zero;
        }
    }

    // Target world Y of the held part's visible mesh center (aligned with the target Ghost's visual center)
    // so dragging the part's visible center onto the Ghost lines up all 3 axes cleanly.
    public float HeldVisualPlaneY { get { return heldVisualPlaneY; } }

    float heldVisualPlaneY;

    void Start()
    {
        // In Play Mode, keep the Parts Bench clear until the player actually unpacks a kit!
        if (Application.isPlaying && !Active && binRoot != null)
        {
            binRoot.gameObject.SetActive(false);
        }
    }

    void Update()
    {
        Advance(Time.deltaTime);
    }

    // Starts a session for one robot: binds the steps and the spawned skeleton, then builds the caches.
    public void Begin(AssemblySteps assemblySteps, Transform assemblyRoot)
    {
        if (Active) End();
        if (binRoot != null)
        {
            binRoot.gameObject.SetActive(true);
            ShowBinParts(assemblySteps);
        }
        steps = assemblySteps;
        liveRoot = assemblyRoot;
        built = false;
        Initialize();
        Active = built;
        StateChanged?.Invoke();
    }

    // The bin holds the parts of every robot, so only those of the chosen one are shown.
    void ShowBinParts(AssemblySteps assemblySteps)
    {
        if (assemblySteps == null) return;
        foreach (Transform child in binRoot)
        {
            AssemblyPart part = child.GetComponent<AssemblyPart>();
            if (part != null) child.gameObject.SetActive(assemblySteps.Find(part.partId) != null);
        }
    }

    // Ends the session and forgets the skeleton. The spawned skeleton itself is owned by the station.
    public void End()
    {
        Active = false;
        built = false;
        holding = false;
        held = null;
        HideGhost();
        ClearHint();
        for (int i = 0; i < returns.Length; i++) returns[i].active = false;
        placedOrder.Clear();
        byId.Clear();
        assemblyNodes.Clear();
        joints.Clear();
        placements = new Placement[0];
        sockets = new SnapSocket[0];
        socketOwner = new int[0];
        steps = null;
        liveRoot = null;
        LastMessage = null;
        if (Application.isPlaying && binRoot != null) binRoot.gameObject.SetActive(false);
        StateChanged?.Invoke();
    }

    // Rebuilds every cache from the scene. Used by the tools and the tests so a stale cache can never
    // survive an edit mode run.
    public void Rebuild()
    {
        built = false;
        Initialize();
    }

    // Safe to call more than once. Builds the caches from the scene and puts the scene in its initial
    // state, so it must run before the player can interact.
    public void Initialize()
    {
        if (built && placements.Length == (steps != null ? steps.steps.Length : 0)) return;
        built = false;
        if (steps == null || liveRoot == null || binRoot == null)
        {
            Debug.LogError("[SO101] AssemblyController is missing its steps asset, live root or bin root.", this);
            return;
        }
        BuildPlacements();
        BuildSockets();
        CacheDragLimits();
        built = true;
        ResetAssembly();
    }

    void BuildPlacements()
    {
        placements = new Placement[steps.steps.Length];
        byId.Clear();
        joints.Clear();
        assemblyNodes.Clear();
        Dictionary<string, Transform> nodesById = assemblyNodes;

        foreach (AssemblyPart part in liveRoot.GetComponentsInChildren<AssemblyPart>(true))
        {
            nodesById[part.partId] = part.transform;
            JointInfo joint = part.GetComponent<JointInfo>();
            if (joint != null && !string.IsNullOrEmpty(joint.jointName)) joints[joint.jointName] = joint;
        }

        for (int i = 0; i < steps.steps.Length; i++)
        {
            AssemblyStepDef step = steps.steps[i];
            var placement = new Placement { step = step };
            nodesById.TryGetValue(step.partId, out placement.node);
            placement.binPart = FindBinPart(step.partId);
            if (placement.node == null || placement.binPart == null)
            {
                Debug.LogError("[SO101] Assembly part not found in the scene: " + step.partId, this);
                continue;
            }
            placement.binVisual = placement.binPart.transform.Find("Visual");
            if (placement.binVisual != null)
            {
                placement.binMeshFilter = placement.binVisual.GetComponent<MeshFilter>();
                placement.binCollider = placement.binVisual.GetComponent<Collider>();
                MeshRenderer renderer = placement.binVisual.GetComponent<MeshRenderer>();
                if (renderer != null) placement.binMaterial = renderer.sharedMaterial;
                placement.visualLocalPosition = placement.binVisual.localPosition;
                placement.visualLocalRotation = placement.binVisual.localRotation;
            }
            placement.binPosition = placement.binPart.transform.position;
            placement.binRotation = placement.binPart.transform.rotation;

            placements[i] = placement;
            byId[step.partId] = placement;
        }
    }

    AssemblyPart FindBinPart(string partId)
    {
        foreach (Transform child in binRoot)
        {
            AssemblyPart part = child.GetComponent<AssemblyPart>();
            if (part != null && part.partId == partId) return part;
        }
        return null;
    }

    void BuildSockets()
    {
        var found = new List<SnapSocket>();
        var owners = new List<int>();
        foreach (SnapSocket socket in liveRoot.GetComponentsInChildren<SnapSocket>(true))
        {
            found.Add(socket);
            // Owner is the nearest placed-part ancestor. The live root socket has no owner, so it is
            // always available.
            AssemblyPart owner = socket.GetComponentInParent<AssemblyPart>();
            Placement placement = null;
            if (owner != null) byId.TryGetValue(owner.partId, out placement);
            owners.Add(placement != null ? Array.IndexOf(placements, placement) : -1);
        }
        sockets = found.ToArray();
        socketOwner = owners.ToArray();
        foreach (Placement placement in placements)
        {
            if (placement == null) continue;
            if (placement.socket != null) continue;
            for (int i = 0; i < sockets.Length; i++)
            {
                if (sockets[i].acceptedPartId == placement.step.partId)
                {
                    placement.socket = sockets[i];
                    break;
                }
            }
        }
    }

    void CacheDragLimits()
    {
        bool first = true;
        Bounds bounds = new Bounds();
        foreach (Renderer renderer in binRoot.GetComponentsInChildren<Renderer>(false))
        {
            if (first) { bounds = renderer.bounds; first = false; }
            else bounds.Encapsulate(renderer.bounds);
        }
        if (first) bounds = new Bounds(binRoot.position, Vector3.one * 0.5f);
        // The assembly area is included so a part can be dragged across to it.
        bounds.Encapsulate(new Bounds(liveRoot.position + Vector3.up * 0.2f, new Vector3(0.8f, 0.4f, 0.8f)));
        dragMinY = bounds.min.y + 0.02f;
        dragMaxY = dragMinY + HoldRangeAboveTable;
        dragMinX = bounds.min.x - 0.3f;
        dragMaxX = bounds.max.x + 0.3f;
        dragMinZ = bounds.min.z - 0.3f;
        dragMaxZ = bounds.max.z + 0.3f;
        dragBoundsValid = true;
    }

    #region Queries

    public AssemblyPart GetBinPart(string partId)
    {
        Placement placement;
        return byId.TryGetValue(partId, out placement) ? placement.binPart : null;
    }

    public SnapSocket GetSocket(string partId)
    {
        Placement placement;
        return byId.TryGetValue(partId, out placement) ? placement.socket : null;
    }

    public Transform GetNode(string partId)
    {
        Transform node;
        return assemblyNodes.TryGetValue(partId, out node) ? node : null;
    }

    public AssemblyStepDef GetStep(string partId)
    {
        return steps != null ? steps.Find(partId) : null;
    }

    public JointInfo GetJoint(string jointName)
    {
        JointInfo joint;
        return joints.TryGetValue(jointName, out joint) ? joint : null;
    }

    public bool IsPlaced(string partId)
    {
        Placement placement;
        return byId.TryGetValue(partId, out placement) && placement.placed;
    }

    public string DisplayName(string partId)
    {
        AssemblyStepDef step = GetStep(partId);
        if (step != null && !string.IsNullOrEmpty(step.displayName)) return step.displayName;
        return partId;
    }

    public bool CanPlaceNow(AssemblyStepDef step)
    {
        if (step == null || IsPlaced(step.partId)) return false;
        for (int i = 0; i < step.prerequisitePartIds.Length; i++)
        {
            if (!IsPlaced(step.prerequisitePartIds[i])) return false;
        }
        return true;
    }

    // First step in asset order that is allowed right now. Used by the Hint button.
    public string NextHintPartId()
    {
        for (int i = 0; i < placements.Length; i++)
        {
            Placement placement = placements[i];
            if (placement != null && CanPlaceNow(placement.step)) return placement.step.partId;
        }
        return null;
    }

    #endregion

    #region Hold and drag

    // grabPoint is the pointer hit on the drag plane. Tests pass the part position, which means no
    // grab offset. When keepCurrentRotation is true (live player pickup), the part preserves its
    // exact table orientation so the player rotates it manually with Q / E.
    public bool BeginHold(AssemblyPart binPart, Vector3 grabPoint, out SnapReject reason, bool keepCurrentRotation = false)
    {
        reason = SnapReject.None;
        Placement placement = null;
        if (binPart == null || !byId.TryGetValue(binPart.partId, out placement))
        {
            reason = SnapReject.WrongPart;
            return false;
        }
        if (holding)
        {
            reason = SnapReject.NotHeld;
            return false;
        }
        if (placement.placed)
        {
            reason = SnapReject.AlreadyPlaced;
            LastMessage = ReasonText(reason, placement, null);
            MessageShown?.Invoke(LastMessage);
            return false;
        }

        held = placement;
        holding = true;
        heldTransform = placement.binPart.transform;
        heldBaseRotation = keepCurrentRotation
            ? heldTransform.rotation
            : (placement.socket != null ? placement.socket.transform.rotation : heldTransform.rotation);
        heldTransform.rotation = heldBaseRotation;
        heldYawSteps = 0;

        // Compute the target socket's height AND the Ghost's visible mesh center height so 3D carrying
        // places every part's visible center right on the crosshair ray (zero vertical parallax drift).
        float targetY = placement.socket != null ? placement.socket.transform.position.y : heldTransform.position.y;
        heldY = Mathf.Clamp(targetY, dragMinY, dragMaxY);

        float visualYOffset = 0f;
        if (placement.socket != null && placement.binVisual != null && placement.binMeshFilter != null && placement.binMeshFilter.sharedMesh != null)
        {
            Vector3 meshLocalCenter = placement.binMeshFilter.sharedMesh.bounds.center;
            Vector3 visualCenterLocalToPart = placement.visualLocalPosition + placement.visualLocalRotation * meshLocalCenter;
            visualYOffset = (placement.socket.transform.rotation * visualCenterLocalToPart).y;
        }
        heldVisualPlaneY = Mathf.Clamp(targetY + visualYOffset, dragMinY, dragMaxY + 0.18f);

        Vector3 start = heldTransform.position;
        heldGrabOffset = new Vector3(start.x - grabPoint.x, 0f, start.z - grabPoint.z);
        heldTransform.position = ClampHeld(start);
        UpdateGhost();
        StateChanged?.Invoke();
        return true;
    }

    public bool BeginHold(AssemblyPart binPart, out SnapReject reason)
    {
        return BeginHold(binPart, binPart != null ? binPart.transform.position : Vector3.zero, out reason, false);
    }

    // Pointer position on the drag plane, in world space.
    public void UpdateHeldPoint(Vector3 planePoint)
    {
        if (!holding) return;
        heldTransform.position = ClampHeld(planePoint + heldGrabOffset);
        UpdateGhost();
    }

    // Places the held part so its visible 3D mesh center sits exactly at worldVisualCenter (X, Y, Z),
    // eliminating horizontal AND vertical crosshair parallax offsets for every part.
    public void SetHeldVisualCenter(Vector3 worldVisualCenter)
    {
        if (!holding || heldTransform == null) return;
        Vector3 clampedVis = worldVisualCenter;
        if (dragBoundsValid)
        {
            const float carryPad = 0.45f;
            clampedVis.x = Mathf.Clamp(clampedVis.x, dragMinX - carryPad, dragMaxX + carryPad);
            clampedVis.z = Mathf.Clamp(clampedVis.z, dragMinZ - carryPad, dragMaxZ + carryPad);
            clampedVis.y = Mathf.Clamp(clampedVis.y, dragMinY, dragMaxY + 0.30f);
        }
        Vector3 visualOffset = HeldVisualWorldOffset;
        heldTransform.position = clampedVis - visualOffset;
        UpdateGhost();
    }

    // Exact world position for the held part root, used by tests and by anything that already knows
    // where the part should be. Clamped the same way as the pointer path.
    public void SetHeldPosition(Vector3 worldPosition)
    {
        if (!holding) return;
        heldTransform.position = ClampHeld(worldPosition);
        UpdateGhost();
    }

    // Height of the horizontal drag plane, which is the target height of the held part.
    public float HeldHeight { get { return heldY; } }

    Vector3 ClampHeld(Vector3 position)
    {
        if (!dragBoundsValid) return position;
        position.y = heldY;
        position.x = Mathf.Clamp(position.x, dragMinX, dragMaxX);
        position.z = Mathf.Clamp(position.z, dragMinZ, dragMaxZ);
        return position;
    }

    public void RotateHeld(int steps)
    {
        if (!holding || steps == 0) return;
        heldYawSteps += steps;
        heldTransform.rotation = Quaternion.AngleAxis(heldYawSteps * RotateStepDegrees, Vector3.up) * heldBaseRotation;
        UpdateGhost();
    }

    public void SetHeldRotationOffset(float degrees)
    {
        if (!holding) return;
        heldYawSteps = Mathf.RoundToInt(degrees / RotateStepDegrees);
        heldTransform.rotation = Quaternion.AngleAxis(heldYawSteps * RotateStepDegrees, Vector3.up) * heldBaseRotation;
        UpdateGhost();
    }

    // Dry run of the snap rules, used by the ghost colour and by the UI.
    public SnapReject Evaluate(out string missingPrerequisite)
    {
        if (!holding)
        {
            missingPrerequisite = null;
            return SnapReject.NotHeld;
        }
        return Evaluate(held.binPart, heldTransform.position, heldTransform.rotation, out missingPrerequisite);
    }

    SnapReject Evaluate(AssemblyPart part, Vector3 position, Quaternion rotation, out string missingPrerequisite)
    {
        missingPrerequisite = null;
        Placement placement;
        if (part == null || !byId.TryGetValue(part.partId, out placement)) return SnapReject.WrongPart;
        if (placement.placed) return SnapReject.AlreadyPlaced;

        AssemblyStepDef step = placement.step;
        for (int i = 0; i < step.prerequisitePartIds.Length; i++)
        {
            if (!IsPlaced(step.prerequisitePartIds[i]))
            {
                missingPrerequisite = step.prerequisitePartIds[i];
                return SnapReject.PrerequisiteMissing;
            }
        }

        SnapSocket own = placement.socket;
        if (own == null) return SnapReject.WrongPart;
        // Distance and reach are measured in the horizontal plane: the drag plane already holds the part at
        // the height of its own target, so the vertical offset is fixed by the interaction and must not be
        // counted twice.
        float ownDistance = PlanarDistance(position, own.transform.position);

        // Several printed parts share one link frame, so their sockets sit on the same point. Aiming at a
        // different socket only counts as the wrong part when that socket is strictly closer and in reach.
        SnapSocket nearest = FindNearestAvailableSocket(position);
        if (nearest != null && !ReferenceEquals(nearest, own))
        {
            float otherDistance = PlanarDistance(position, nearest.transform.position);
            if (otherDistance <= snapDistance && otherDistance < ownDistance - 0.001f) return SnapReject.WrongPart;
        }
        if (ownDistance > snapDistance) return SnapReject.TooFar;
        if (!assist && Quaternion.Angle(rotation, own.transform.rotation) > snapAngle) return SnapReject.WrongOrientation;
        return SnapReject.None;
    }

    static float PlanarDistance(Vector3 a, Vector3 b)
    {
        float dx = a.x - b.x;
        float dz = a.z - b.z;
        return Mathf.Sqrt(dx * dx + dz * dz);
    }

    SnapSocket FindNearestAvailableSocket(Vector3 position)
    {
        SnapSocket best = null;
        float bestDistance = float.MaxValue;
        for (int i = 0; i < sockets.Length; i++)
        {
            int owner = socketOwner[i];
            if (owner >= 0 && (placements[owner] == null || !placements[owner].placed)) continue;
            float dx = sockets[i].transform.position.x - position.x;
            float dz = sockets[i].transform.position.z - position.z;
            float distance = dx * dx + dz * dz;
            if (distance < bestDistance)
            {
                bestDistance = distance;
                best = sockets[i];
            }
        }
        return best;
    }

    public SnapReject ReleaseHeld(out string message)
    {
        message = null;
        if (!holding) return SnapReject.NotHeld;
        Placement placement = held;
        SnapReject reason = Evaluate(placement.binPart, heldTransform.position, heldTransform.rotation, out string missing);
        holding = false;
        held = null;
        HideGhost();
        if (reason == SnapReject.None)
        {
            Place(placement);
        }
        else
        {
            message = ReasonText(reason, placement, missing);
            LastMessage = message;
            ReturnToBin(placement);
            MessageShown?.Invoke(message);
        }
        StateChanged?.Invoke();
        return reason;
    }

    public void CancelHold()
    {
        if (!holding) return;
        Placement placement = held;
        holding = false;
        held = null;
        HideGhost();
        ReturnToBin(placement);
        StateChanged?.Invoke();
    }

    string ReasonText(SnapReject reason, Placement placement, string missingPrerequisite)
    {
        switch (reason)
        {
            case SnapReject.WrongPart: return "Wrong part";
            case SnapReject.PrerequisiteMissing: return "Install " + DisplayName(missingPrerequisite) + " first";
            case SnapReject.TooFar: return "Too far";
            case SnapReject.WrongOrientation: return "Wrong orientation";
            case SnapReject.AlreadyPlaced: return "Already placed";
            default: return "Nothing held";
        }
    }

    #endregion

    #region Place, undo, reset

    void Place(Placement placement)
    {
        // The visual is copied into the node instead of being reparented: a child of a prefab instance
        // cannot be moved out of it. The copy keeps the visual offset, so the part lands exactly on the
        // pose generated from SO101_Assembled, and the bin copy is hidden so the part reads as moved.
        if (placement.assemblyVisual != null) UnityEngine.Object.DestroyImmediate(placement.assemblyVisual.gameObject);
        placement.assemblyVisual = CreateAssemblyVisual(placement);
        if (placement.binVisual != null) placement.binVisual.gameObject.SetActive(false);
        SetPickable(placement, false);
        placement.binPart.transform.SetPositionAndRotation(placement.binPosition, placement.binRotation);
        placement.placed = true;
        if (!placedOrder.Contains(placement)) placedOrder.Add(placement);
    }

    Transform CreateAssemblyVisual(Placement placement)
    {
        if (placement.binVisual == null || placement.node == null) return null;
        Transform copy = UnityEngine.Object.Instantiate(placement.binVisual, placement.node, false);
        copy.name = "Visual";
        copy.gameObject.SetActive(true);
        copy.localPosition = placement.visualLocalPosition;
        copy.localRotation = placement.visualLocalRotation;
        copy.localScale = Vector3.one;
        foreach (Collider collider in copy.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
        return copy;
    }

    void Detach(Placement placement)
    {
        if (placement.assemblyVisual != null)
        {
            UnityEngine.Object.DestroyImmediate(placement.assemblyVisual.gameObject);
            placement.assemblyVisual = null;
        }
        if (placement.binVisual != null) placement.binVisual.gameObject.SetActive(true);
        placement.binPart.transform.SetPositionAndRotation(placement.binPosition, placement.binRotation);
        SetPickable(placement, true);
        placement.placed = false;
        placedOrder.Remove(placement);
    }

    void SetPickable(Placement placement, bool pickable)
    {
        if (placement.binCollider != null) placement.binCollider.enabled = pickable;
    }

    void ReturnToBin(Placement placement)
    {
        if (placement == null || placement.binPart == null) return;
        if (!Application.isPlaying)
        {
            placement.binPart.transform.SetPositionAndRotation(placement.binPosition, placement.binRotation);
            return;
        }
        for (int i = 0; i < returns.Length; i++)
        {
            if (returns[i].active) continue;
            returns[i] = new ReturnTween
            {
                target = placement.binPart.transform,
                from = placement.binPart.transform.position,
                fromRotation = placement.binPart.transform.rotation,
                to = placement.binPosition,
                toRotation = placement.binRotation,
                time = 0f,
                duration = ReturnDuration,
                active = true
            };
            return;
        }
        placement.binPart.transform.SetPositionAndRotation(placement.binPosition, placement.binRotation);
    }

    // Removes one placed part, only when no placed part depends on it. This is the guard the brief asks
    // for; Undo applies it to the most recently placed part.
    public bool UndoPart(string partId, out string message)
    {
        message = null;
        if (holding) return false;
        Placement placement;
        if (partId == null || !byId.TryGetValue(partId, out placement) || !placement.placed)
        {
            message = "Not placed";
            MessageShown?.Invoke(message);
            return false;
        }
        Placement dependent = FindPlacedDependent(partId);
        if (dependent != null)
        {
            message = "Remove " + dependent.step.displayName + " first";
            LastMessage = message;
            MessageShown?.Invoke(message);
            StateChanged?.Invoke();
            return false;
        }
        Detach(placement);
        MessageShown?.Invoke("Removed " + placement.step.displayName);
        StateChanged?.Invoke();
        return true;
    }

    public bool Undo(out string message)
    {
        message = null;
        if (holding) return false;
        if (placedOrder.Count == 0)
        {
            message = "Nothing to undo";
            MessageShown?.Invoke(message);
            return false;
        }
        return UndoPart(placedOrder[placedOrder.Count - 1].step.partId, out message);
    }

    Placement FindPlacedDependent(string partId)
    {
        for (int i = 0; i < placedOrder.Count; i++)
        {
            Placement candidate = placedOrder[i];
            if (candidate.step.partId == partId) continue;
            for (int p = 0; p < candidate.step.prerequisitePartIds.Length; p++)
            {
                if (candidate.step.prerequisitePartIds[p] == partId) return candidate;
            }
        }
        return null;
    }

    public void ResetAssembly()
    {
        if (!built) return;
        holding = false;
        held = null;
        HideGhost();
        ClearHint();
        for (int i = 0; i < returns.Length; i++) returns[i].active = false;
        for (int i = placedOrder.Count - 1; i >= 0; i--) Detach(placedOrder[i]);
        placedOrder.Clear();
        // Make sure every part is back in the bin even if the scene was saved mid assembly.
        for (int i = 0; i < placements.Length; i++)
        {
            Placement placement = placements[i];
            if (placement == null) continue;
            placement.placed = false;
            if (placement.assemblyVisual != null)
            {
                UnityEngine.Object.DestroyImmediate(placement.assemblyVisual.gameObject);
                placement.assemblyVisual = null;
            }
            Transform stray = placement.node != null ? placement.node.Find("Visual") : null;
            if (stray != null) UnityEngine.Object.DestroyImmediate(stray.gameObject);
            if (placement.binVisual != null) placement.binVisual.gameObject.SetActive(true);
            placement.binPart.transform.SetPositionAndRotation(placement.binPosition, placement.binRotation);
            SetPickable(placement, true);
        }
        ZeroPose();
        LastMessage = null;
        StateChanged?.Invoke();
    }

    #endregion

    #region Joints

    public void SetJointAngle(string jointName, float degrees)
    {
        JointInfo joint = GetJoint(jointName);
        if (joint != null) joint.SetAngle(degrees);
    }

    public void ZeroPose()
    {
        foreach (KeyValuePair<string, JointInfo> pair in joints) pair.Value.SetAngle(0f);
    }

    #endregion

    #region Ghost, hint, options

    public void SetAssist(bool value)
    {
        assist = value;
        UpdateGhost();
        StateChanged?.Invoke();
    }

    public void SetGuided(bool value)
    {
        guided = value;
        UpdateGhost();
        StateChanged?.Invoke();
    }

    void UpdateGhost()
    {
        if (ghost == null) return;
        if (!holding || !guided || held == null || held.socket == null)
        {
            HideGhost();
            return;
        }
        Transform socket = held.socket.transform;
        ghost.gameObject.SetActive(true);
        ghost.SetPositionAndRotation(socket.position, socket.rotation);
        if (ghostMesh != null)
        {
            ghostMesh.localPosition = held.visualLocalPosition;
            ghostMesh.localRotation = held.visualLocalRotation;
            MeshFilter filter = ghostMesh.GetComponent<MeshFilter>();
            if (filter != null && held.binMeshFilter != null) filter.sharedMesh = held.binMeshFilter.sharedMesh;
        }
        if (ghostRenderer != null)
        {
            SnapReject reason = Evaluate(held.binPart, heldTransform.position, heldTransform.rotation, out string ignored);
            Material wanted = reason == SnapReject.None ? ghostValid : ghostInvalid;
            if (wanted != null && ghostRenderer.sharedMaterial != wanted) ghostRenderer.sharedMaterial = wanted;
        }
    }

    void HideGhost()
    {
        if (ghost != null && ghost.gameObject.activeSelf) ghost.gameObject.SetActive(false);
    }

    // Highlights the next valid part in the bin for a few seconds. Swaps the shared material, so no
    // per instance material is created.
    public string ShowHint(Material highlight)
    {
        ClearHint();
        string partId = NextHintPartId();
        if (partId == null) return null;
        Placement placement;
        if (byId.TryGetValue(partId, out placement) && placement.binVisual != null)
        {
            Renderer renderer = placement.binVisual.GetComponent<Renderer>();
            if (renderer != null && highlight != null)
            {
                hintRenderer = renderer;
                hintOriginalMaterial = renderer.sharedMaterial;
                renderer.sharedMaterial = highlight;
                hintTimer = 2.5f;
            }
        }
        LastMessage = "Next: " + DisplayName(partId);
        MessageShown?.Invoke(LastMessage);
        return partId;
    }

    void ClearHint()
    {
        if (hintRenderer != null && hintOriginalMaterial != null) hintRenderer.sharedMaterial = hintOriginalMaterial;
        hintRenderer = null;
        hintOriginalMaterial = null;
        hintTimer = 0f;
    }

    public void Advance(float deltaTime)
    {
        for (int i = 0; i < returns.Length; i++)
        {
            if (!returns[i].active) continue;
            returns[i].time += deltaTime;
            float t = Mathf.Clamp01(returns[i].time / returns[i].duration);
            float eased = t * t * (3f - 2f * t);
            if (returns[i].target != null)
            {
                returns[i].target.SetPositionAndRotation(
                    Vector3.Lerp(returns[i].from, returns[i].to, eased),
                    Quaternion.Slerp(returns[i].fromRotation, returns[i].toRotation, eased));
            }
            if (t >= 1f) returns[i].active = false;
        }
        if (hintTimer > 0f)
        {
            hintTimer -= deltaTime;
            if (hintTimer <= 0f) ClearHint();
        }
    }

    #endregion
}
