using UnityEngine;

// The assembly table station. Walk up to it, press F, pick which robot to assemble from the catalog, and
// the skeleton for that robot is spawned on the table and the assembly UI opens. Servos and parts are then
// picked from the bin by the player, so nothing is placed automatically.
public class AssemblyStation : MonoBehaviour
{
    public AssemblyCatalog catalog;
    public AssemblyController controller;
    public AssemblyUI ui;
    public FirstPersonController player;
    public GameStateManager gameState;
    [Tooltip("Where the robot skeleton is spawned, normally the centre of the table top.")]
    public Transform spawnPoint;
    public float interactDistance = 3f;

    IInputBackend input;
    bool near;
    bool panelOpen;
    GameObject liveRoot;
    int promptState = -1;

    public bool Active { get { return controller != null && controller.Active; } }
    public bool PanelOpen { get { return panelOpen; } }
    // The robot being assembled, null between sessions.
    public RobotAssemblyEntry ActiveEntry { get; private set; }

    void Awake()
    {
        input = new DefaultInputBackend();
        if (gameState == null) gameState = FindAnyObjectByType<GameStateManager>();
    }

    void Start()
    {
        RefreshPrompt();
    }

    void Update()
    {
        if (input == null || !input.Available || controller == null) return;

        if (gameState != null && !gameState.CanControlPlayer)
        {
            if (promptState != 0)
            {
                promptState = 0;
                if (ui != null) ui.SetPrompt(null);
            }
            return;
        }

        float distance = player != null
            ? Vector3.Distance(player.transform.position, transform.position)
            : interactDistance;
        bool nowNear = distance <= interactDistance;
        if (nowNear != near || promptState == 0)
        {
            near = nowNear;
            RefreshPrompt();
        }

        if (near && !panelOpen && input.InteractPressed && !controller.IsHolding) OpenPanel();
    }

    void RefreshPrompt()
    {
        int state = panelOpen || !near ? 0 : (Active ? 1 : 2);
        if (state == promptState) return;
        promptState = state;
        if (ui == null) return;
        if (state == 2) ui.SetPrompt("Start Assembly");
        else if (state == 1) ui.SetPrompt("Switch Robot Kit");
        else ui.SetPrompt(null);
    }

    public void OpenPanel()
    {
        if (ui == null || catalog == null) return;
        panelOpen = true;
        if (gameState != null) gameState.OpenModal(WorkshopModal.Catalog);
        else if (player != null) player.SetLookActive(false);
        ui.ShowStartPanel(true, Active);
        RefreshPrompt();
    }

    public void ClosePanel()
    {
        panelOpen = false;
        if (ui != null) ui.ShowStartPanel(false, Active);
        if (gameState != null && gameState.ActiveModal == WorkshopModal.Catalog) gameState.CloseModal();
        else if (player != null) player.SetLookActive(true);
        RefreshPrompt();
    }

    // Called by GameStateManager when the Catalog modal is dismissed via Escape.
    public void NotifyPanelClosedExternally()
    {
        panelOpen = false;
        if (ui != null) ui.ShowStartPanel(false, Active);
        RefreshPrompt();
    }

    // Spawns the selected robot skeleton and starts a new assembly session.
    public bool StartAssembly(int catalogIndex)
    {
        RobotAssemblyEntry entry = catalog != null ? catalog.Get(catalogIndex) : null;
        if (entry == null || entry.steps == null || entry.skeletonPrefab == null)
        {
            Debug.LogError("[SO101] Catalog entry " + catalogIndex + " is incomplete.", this);
            return false;
        }
        EndAssembly();
        Transform origin = spawnPoint != null ? spawnPoint : transform;
        Vector3 position = origin.position + Vector3.up * entry.spawnHeightOffset;
        liveRoot = Instantiate(entry.skeletonPrefab, position, origin.rotation);
        liveRoot.name = entry.displayName + "_Assembly";
        // Kept under the station so clearing the table also clears a spawned robot.
        liveRoot.transform.SetParent(transform, true);
        ActiveEntry = entry;
        controller.Begin(entry.steps, liveRoot.transform);
        panelOpen = false;
        if (ui != null) ui.ShowStartPanel(false, true);
        if (gameState != null && gameState.ActiveModal == WorkshopModal.Catalog) gameState.CloseModal();
        else if (player != null) player.SetLookActive(true);
        RefreshPrompt();
        return true;
    }

    // Clears the session and removes the spawned skeleton.
    public void EndAssembly()
    {
        if (controller != null && controller.Active) controller.End();
        if (liveRoot != null) DestroyObject(liveRoot);
        liveRoot = null;
        ActiveEntry = null;
        if (ui != null) ui.ShowStartPanel(false, false);
        promptState = -1;
        RefreshPrompt();
    }

    // Destroy behaves differently in the editor: it is deferred and refused in edit mode, so tools that
    // start and stop sessions (the test runner) need DestroyImmediate instead.
    static void DestroyObject(GameObject go)
    {
        if (go == null) return;
        if (Application.isPlaying) Destroy(go);
        else DestroyImmediate(go);
    }

    public void RestartAssembly(int catalogIndex)
    {
        EndAssembly();
        StartAssembly(catalogIndex);
    }
}
