using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

// Drives the line follower robot around the track. StartRun spawns the ready-built robot on a straight
// tile and shows the track from a dedicated camera; F or Escape ends the run.
//
// The robot is moved by script, not by physics: two wheel speeds give a forward speed and a turn rate,
// as on the real two-wheeled robot. Five sensors across the front read the track's tile pictures (black
// line on white), and a PID controller steers to keep the line under the middle sensor. When no sensor
// sees the line the robot turns on the spot toward where it saw the line last; after lostTimeout, or
// when it leaves the track area, it stops and the player can pick it up and put it back at the start.
[RequireComponent(typeof(LineTrack))]
public class LineFollowerRun : MonoBehaviour
{
    const int SensorCount = 5;
    const int MaskSize = 128;
    const float StepTime = 1f / 240f;

    [Header("Scene")]
    public LineTrack track;
    public GameStateManager gameState;
    public AssemblyUI ui;
    [Tooltip("The ready-built robot that drives the track. Its forward is +Z.")]
    public GameObject robotPrefab;
    [Tooltip("Catalog name of the robot, used to check that the player has built it.")]
    public string robotName = "Line Follower";

    [Header("Camera (changes apply live during a run)")]
    [Tooltip("Point the camera looks at, relative to the centre of the track area, or to the robot when following.")]
    public Vector3 cameraTargetOffset = Vector3.zero;
    [Tooltip("Height of the camera above its target, in metres. 0 fits the whole track area in view.")]
    public float cameraHeight = 0f;
    [Tooltip("Room left around the track area when the height is fitted automatically. 1 is a tight fit.")]
    public float cameraFitMargin = 1.12f;
    [Range(10f, 90f), Tooltip("Tilt below the horizon. 90 looks straight down.")]
    public float cameraPitch = 90f;
    [Tooltip("Turn around the vertical axis. 0 puts +Z of the track at the top of the screen.")]
    public float cameraYaw = 0f;
    [Range(20f, 100f)] public float cameraFieldOfView = 60f;
    [Tooltip("Follow the robot instead of staying over the track centre.")]
    public bool cameraFollowRobot = false;
    [Tooltip("How quickly the camera catches up, per second. 0 snaps to place.")]
    public float cameraSmoothing = 6f;

    [Header("Speed")]
    public float minSpeed = 0.1f;
    public float maxSpeed = 1f;
    [Tooltip("Change per press of - or +.")]
    public float speedStep = 0.05f;
    [Tooltip("Top wheel speed in m/s. The player changes it with the slider during a run.")]
    public float speed = 0.3f;

    [Header("Line following")]
    public float kp = 2.2f;
    public float ki = 0f;
    public float kd = 0.05f;
    [Tooltip("Seconds over which the derivative is smoothed. The sensors only see whole steps, so an " +
        "unsmoothed derivative spikes each time the line moves to the next sensor and shakes the robot.")]
    public float derivativeSmoothing = 0.08f;
    [Range(0f, 1f), Tooltip("How much the robot slows down when the line is far off centre.")]
    public float turnSlowdown = 0.5f;
    [Tooltip("Distance between neighbouring sensors, in metres. The printed line is about 3 cm wide.")]
    public float sensorSpacing = 0.02f;
    [Range(0.1f, 1f), Tooltip("Wheel speed while turning on the spot to find a lost line, as a share of the speed.")]
    public float searchTurn = 0.6f;
    [Tooltip("Seconds without seeing the line before the robot counts as off track.")]
    public float lostTimeout = 2.5f;

    public bool Running { get; private set; }
    public bool OffTrack { get; private set; }
    public float RunTime { get; private set; }
    public float Distance { get; private set; }
    public float Speed { get { return speed; } }
    public bool[] Sensors { get { return sensors; } }

    IInputBackend input;
    LineFollowerHud hud;
    Camera runCamera;
    Camera playerCamera;

    readonly Dictionary<Vector2Int, LineTrackTile> tiles = new Dictionary<Vector2Int, LineTrackTile>();
    readonly Dictionary<int, bool[]> masks = new Dictionary<int, bool[]>();
    readonly bool[] sensors = new bool[SensorCount];

    GameObject robot;
    Transform wheelLeft;
    Transform wheelRight;
    Quaternion wheelLeftRest;
    Quaternion wheelRightRest;
    float wheelLeftAngle;
    float wheelRightAngle;
    Vector3 axleLocal;
    float wheelBase = 0.35f;
    float wheelRadius = 0.03f;
    float lookahead = 0.28f;

    // Pose of the middle of the axle on the track surface.
    Vector3 position;
    float yaw;
    Vector3 startPosition;
    float startYaw;

    float lastError;
    float derivative;
    float integral;
    float lostTime;
    float stepTimeLeft;

    void Awake()
    {
        input = new DefaultInputBackend();
        if (track == null) track = GetComponent<LineTrack>();
        if (gameState == null) gameState = FindAnyObjectByType<GameStateManager>();
        if (ui == null) ui = FindAnyObjectByType<AssemblyUI>();
    }

    void OnEnable()
    {
        if (gameState != null) gameState.StateChanged += OnGameStateChanged;
    }

    void OnDisable()
    {
        if (gameState != null) gameState.StateChanged -= OnGameStateChanged;
        if (Running) EndRun();
    }

    #region Run

    // Why a run can't start, or null when it can.
    public string StartProblem()
    {
        if (robotPrefab == null) return "The line follower robot is missing. Run Tools > Line Track > Build.";
        LineTrackTile start;
        if (!FindStartTile(out start)) return "Place at least one Straight tile for the robot to start on.";
        return null;
    }

    public bool StartRun()
    {
        if (Running || StartProblem() != null) return false;

        if (gameState != null)
        {
            gameState.OpenModal(WorkshopModal.LineFollowerRun);
            if (gameState.ActiveModal != WorkshopModal.LineFollowerRun) return false;
        }

        CacheTiles();
        SpawnRobot();
        LineTrackTile start;
        FindStartTile(out start);
        // Start with the sensors over the middle of the straight, facing along it.
        yaw = start.Turns * 90f;
        Vector3 forward = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
        startPosition = OnSurface(start.transform.position - forward * lookahead);
        startYaw = yaw;
        Running = true;
        PutBackAtStart();
        RunTime = 0f;
        Distance = 0f;

        SwitchCamera(true);
        if (hud == null && ui != null && ui.Root != null) hud = new LineFollowerHud(this, ui.Root);
        if (hud != null) hud.Show(true);
        return true;
    }

    public void EndRun()
    {
        if (!Running) return;
        Running = false;
        OffTrack = false;
        if (robot != null) Destroy(robot);
        robot = null;
        SwitchCamera(false);
        if (hud != null) hud.Show(false);
        if (gameState != null && gameState.ActiveModal == WorkshopModal.LineFollowerRun) gameState.CloseModal();
    }

    // Lifts the robot off the track and sets it down at the start again.
    public void PickUp()
    {
        if (!Running) return;
        PutBackAtStart();
    }

    public void SetSpeed(float value)
    {
        float steps = Mathf.Round((value - minSpeed) / Mathf.Max(0.001f, speedStep));
        speed = Mathf.Clamp(minSpeed + steps * speedStep, minSpeed, maxSpeed);
        if (hud != null) hud.RefreshSpeed();
    }

    void PutBackAtStart()
    {
        position = startPosition;
        yaw = startYaw;
        lastError = 0f;
        derivative = 0f;
        integral = 0f;
        lostTime = 0f;
        OffTrack = false;
        ReadSensors();
        PlaceRobot();
    }

    void OnGameStateChanged(WorkshopGameState state, WorkshopModal modal)
    {
        // Something else closed the run, such as returning to the title screen.
        if (Running && modal != WorkshopModal.LineFollowerRun) EndRun();
    }

    #endregion

    #region Frame

    void Update()
    {
        if (!Running) return;

        if (input != null && input.Available)
        {
            if (input.PausePressed || input.InteractPressed)
            {
                EndRun();
                return;
            }
            if (input.ResetPressed) PickUp();
            int steps = input.SpeedSteps;
            if (steps != 0) SetSpeed(speed + steps * speedStep);
        }

        if (!OffTrack)
        {
            // Fixed small steps keep the steering steady at any frame rate.
            stepTimeLeft += Mathf.Min(Time.deltaTime, 0.1f);
            while (stepTimeLeft >= StepTime && !OffTrack)
            {
                stepTimeLeft -= StepTime;
                Step(StepTime);
            }
            RunTime += Time.deltaTime;
            PlaceRobot();
        }
        if (hud != null) hud.Refresh();
    }

    void LateUpdate()
    {
        if (Running) UpdateCamera(false);
    }

    void Step(float dt)
    {
        int seen = ReadSensors();
        float left;
        float right;
        if (seen > 0)
        {
            lostTime = 0f;
            float error = 0f;
            for (int i = 0; i < SensorCount; i++)
            {
                if (sensors[i]) error += i - (SensorCount - 1) * 0.5f;
            }
            // -1 when the line is under the leftmost sensor, +1 under the rightmost.
            error /= seen * (SensorCount - 1) * 0.5f;
            integral = Mathf.Clamp(integral + error * dt, -1f, 1f);
            float blend = derivativeSmoothing > 0f ? 1f - Mathf.Exp(-dt / derivativeSmoothing) : 1f;
            derivative += ((error - lastError) / dt - derivative) * blend;
            float turn = kp * error + ki * integral + kd * derivative;
            lastError = error;

            float forward = speed * (1f - turnSlowdown * Mathf.Abs(error));
            left = Mathf.Clamp(forward * (1f + turn), -speed, speed);
            right = Mathf.Clamp(forward * (1f - turn), -speed, speed);
        }
        else
        {
            lostTime += dt;
            if (lostTime > lostTimeout)
            {
                GoOffTrack();
                return;
            }
            float spin = speed * searchTurn * (lastError >= 0f ? 1f : -1f);
            left = spin;
            right = -spin;
        }

        // Turning right is a positive yaw, as seen from above.
        float linear = (left + right) * 0.5f;
        yaw += (left - right) / wheelBase * Mathf.Rad2Deg * dt;
        position += Quaternion.Euler(0f, yaw, 0f) * Vector3.forward * (linear * dt);
        Distance += Mathf.Abs(linear) * dt;
        wheelLeftAngle += left / wheelRadius * Mathf.Rad2Deg * dt;
        wheelRightAngle += right / wheelRadius * Mathf.Rad2Deg * dt;

        if (!track.IsOverEditArea(position, 0.05f)) GoOffTrack();
    }

    void GoOffTrack()
    {
        OffTrack = true;
        if (hud != null) hud.Refresh();
    }

    #endregion

    #region Sensors

    // Fills sensors[] (left to right) and returns how many see the line.
    int ReadSensors()
    {
        Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
        Vector3 front = position + rotation * Vector3.forward * lookahead;
        Vector3 right = rotation * Vector3.right;
        int seen = 0;
        for (int i = 0; i < SensorCount; i++)
        {
            sensors[i] = IsLine(front + right * ((i - (SensorCount - 1) * 0.5f) * sensorSpacing));
            if (sensors[i]) seen++;
        }
        return seen;
    }

    // True when a point on the track surface is on a black line. Empty cells are white board.
    bool IsLine(Vector3 world)
    {
        LineTrackTile tile;
        if (!tiles.TryGetValue(track.CellAt(track.transform.InverseTransformPoint(world)), out tile) || tile == null)
            return false;
        bool[] mask;
        if (!masks.TryGetValue(tile.Type, out mask) || mask == null) return false;

        // The tile is a quad from -0.5 to 0.5 whose texture runs from 0 to 1, so its local position is
        // the texture position, whatever way the tile is turned.
        Vector3 local = tile.transform.InverseTransformPoint(world);
        int x = Mathf.Clamp((int)((local.x + 0.5f) * MaskSize), 0, MaskSize - 1);
        int y = Mathf.Clamp((int)((local.y + 0.5f) * MaskSize), 0, MaskSize - 1);
        return mask[y * MaskSize + x];
    }

    void CacheTiles()
    {
        tiles.Clear();
        foreach (LineTrackTile tile in track.GetComponentsInChildren<LineTrackTile>())
        {
            tiles[track.CellAt(tile.transform.localPosition)] = tile;
            if (!masks.ContainsKey(tile.Type)) masks[tile.Type] = BuildMask(track.TextureFor(tile.Type));
        }
    }

    // Reads a tile picture back from the GPU at low resolution, so the textures need no Read/Write
    // import setting. Dark pixels are line.
    static bool[] BuildMask(Texture texture)
    {
        if (texture == null) return null;
        RenderTexture target = RenderTexture.GetTemporary(MaskSize, MaskSize, 0, RenderTextureFormat.ARGB32,
            RenderTextureReadWrite.Linear);
        Graphics.Blit(texture, target);
        RenderTexture previous = RenderTexture.active;
        RenderTexture.active = target;
        var read = new Texture2D(MaskSize, MaskSize, TextureFormat.RGBA32, false, true);
        read.ReadPixels(new Rect(0, 0, MaskSize, MaskSize), 0, 0);
        read.Apply(false);
        RenderTexture.active = previous;
        RenderTexture.ReleaseTemporary(target);

        Color32[] pixels = read.GetPixels32();
        Destroy(read);
        var mask = new bool[MaskSize * MaskSize];
        for (int i = 0; i < pixels.Length && i < mask.Length; i++)
            mask[i] = pixels[i].r + pixels[i].g + pixels[i].b < 3 * 110;
        return mask;
    }

    bool FindStartTile(out LineTrackTile start)
    {
        // The lowest, then leftmost straight, so the start doesn't move around between runs.
        start = null;
        Vector2Int best = Vector2Int.zero;
        foreach (LineTrackTile tile in track.GetComponentsInChildren<LineTrackTile>())
        {
            if (tile.Type != 2) continue;
            Vector2Int cell = track.CellAt(tile.transform.localPosition);
            if (start == null || cell.y < best.y || (cell.y == best.y && cell.x < best.x))
            {
                start = tile;
                best = cell;
            }
        }
        return start != null;
    }

    #endregion

    #region Robot

    void SpawnRobot()
    {
        robot = Instantiate(robotPrefab, Vector3.zero, Quaternion.identity);
        robot.name = robotName + " (Run)";
        // It is only looked at: nothing should pick it or bump into it.
        foreach (Collider collider in robot.GetComponentsInChildren<Collider>()) collider.enabled = false;

        wheelLeft = FindDeep(robot.transform, "WheelLeft");
        wheelRight = FindDeep(robot.transform, "WheelRight");
        Transform sensorBoard = FindDeep(robot.transform, "SensorBoard");
        wheelLeftAngle = 0f;
        wheelRightAngle = 0f;
        if (wheelLeft != null) wheelLeftRest = wheelLeft.localRotation;
        if (wheelRight != null) wheelRightRest = wheelRight.localRotation;

        // The prefab sits at the origin unturned, so world positions are positions in the robot.
        if (wheelLeft != null && wheelRight != null)
        {
            axleLocal = (wheelLeft.position + wheelRight.position) * 0.5f;
            wheelBase = Mathf.Max(0.05f, Mathf.Abs(wheelLeft.position.x - wheelRight.position.x));
            wheelRadius = Mathf.Max(0.01f, axleLocal.y);
        }
        if (sensorBoard != null) lookahead = Mathf.Max(0.05f, sensorBoard.position.z - axleLocal.z);
        axleLocal.y = 0f;
    }

    void PlaceRobot()
    {
        if (robot == null) return;
        Quaternion rotation = Quaternion.Euler(0f, yaw, 0f);
        robot.transform.SetPositionAndRotation(position - rotation * axleLocal, rotation);
        if (wheelLeft != null) wheelLeft.localRotation = wheelLeftRest * Quaternion.Euler(wheelLeftAngle, 0f, 0f);
        if (wheelRight != null) wheelRight.localRotation = wheelRightRest * Quaternion.Euler(wheelRightAngle, 0f, 0f);
    }

    Vector3 OnSurface(Vector3 world)
    {
        Vector3 local = track.transform.InverseTransformPoint(world);
        local.y = track.SurfaceHeight;
        return track.transform.TransformPoint(local);
    }

    static Transform FindDeep(Transform parent, string name)
    {
        foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
        {
            if (child.name == name) return child;
        }
        return null;
    }

    #endregion

    #region Camera

    void SwitchCamera(bool toRun)
    {
        if (toRun)
        {
            playerCamera = Camera.main;
            if (runCamera == null)
            {
                var go = new GameObject("Line Follower Camera");
                go.transform.SetParent(transform, false);
                runCamera = go.AddComponent<Camera>();
                if (playerCamera != null)
                {
                    runCamera.CopyFrom(playerCamera);
                    UniversalAdditionalCameraData from = playerCamera.GetUniversalAdditionalCameraData();
                    UniversalAdditionalCameraData to = runCamera.GetUniversalAdditionalCameraData();
                    to.renderPostProcessing = from.renderPostProcessing;
                    to.antialiasing = from.antialiasing;
                    to.renderShadows = from.renderShadows;
                }
            }
            runCamera.enabled = true;
            if (playerCamera != null) playerCamera.enabled = false;
            UpdateCamera(true);
        }
        else
        {
            if (runCamera != null) runCamera.enabled = false;
            if (playerCamera != null) playerCamera.enabled = true;
        }
    }

    void UpdateCamera(bool snap)
    {
        if (runCamera == null) return;
        Vector3 targetPosition;
        Quaternion targetRotation;
        CameraPose(runCamera.aspect, out targetPosition, out targetRotation);
        runCamera.fieldOfView = cameraFieldOfView;
        float blend = snap || cameraSmoothing <= 0f ? 1f : 1f - Mathf.Exp(-cameraSmoothing * Time.deltaTime);
        runCamera.transform.SetPositionAndRotation(
            Vector3.Lerp(runCamera.transform.position, targetPosition, blend),
            Quaternion.Slerp(runCamera.transform.rotation, targetRotation, blend));
    }

    void CameraPose(float aspect, out Vector3 cameraPosition, out Quaternion rotation)
    {
        Vector3 target = cameraFollowRobot && robot != null
            ? position
            : track.transform.TransformPoint(track.EditAreaCentre);
        target += cameraTargetOffset;

        float height = cameraHeight;
        if (height <= 0f)
        {
            // Fit the area: its depth against the vertical view, its width against the horizontal view.
            Vector2 size = track.EditAreaSize;
            float halfTan = Mathf.Tan(cameraFieldOfView * 0.5f * Mathf.Deg2Rad);
            height = Mathf.Max(size.y * 0.5f / halfTan, size.x * 0.5f / (halfTan * Mathf.Max(0.1f, aspect)));
            height *= cameraFitMargin;
        }

        rotation = Quaternion.Euler(cameraPitch, cameraYaw, 0f);
        float distance = height / Mathf.Max(0.05f, Mathf.Sin(cameraPitch * Mathf.Deg2Rad));
        cameraPosition = target - rotation * Vector3.forward * distance;
    }

    // Shows where the run camera will be, so it can be tuned without starting a run.
    void OnDrawGizmosSelected()
    {
        if (track == null) track = GetComponent<LineTrack>();
        if (track == null) return;
        Vector3 cameraPosition;
        Quaternion rotation;
        CameraPose(16f / 9f, out cameraPosition, out rotation);
        Gizmos.color = new Color(0.3f, 1f, 0.5f, 0.9f);
        Gizmos.matrix = Matrix4x4.TRS(cameraPosition, rotation, Vector3.one);
        Gizmos.DrawFrustum(Vector3.zero, cameraFieldOfView, 0.4f, 0.05f, 16f / 9f);
        Gizmos.matrix = Matrix4x4.identity;
        Gizmos.DrawLine(cameraPosition, cameraPosition + rotation * Vector3.forward * 0.4f);

        if (!Running) return;
        Quaternion robotRotation = Quaternion.Euler(0f, yaw, 0f);
        Vector3 front = position + robotRotation * Vector3.forward * lookahead;
        for (int i = 0; i < SensorCount; i++)
        {
            Gizmos.color = sensors[i] ? Color.green : Color.red;
            Gizmos.DrawSphere(front + robotRotation * Vector3.right * ((i - (SensorCount - 1) * 0.5f) * sensorSpacing), 0.006f);
        }
    }

    #endregion
}
