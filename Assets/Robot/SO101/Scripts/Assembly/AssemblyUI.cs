using UnityEngine;
using UnityEngine.UI;

// Assembly UI. Three parts:
//  - the start panel, opened by the station, that lets the player choose which robot to assemble,
//  - the assembly panel, hidden until a session starts, with the checklist and the controls,
//  - the test mode panel with the six joint sliders, shown once the arm is complete.
// Everything is event driven, the only Update work is a cached message timer.
public class AssemblyUI : MonoBehaviour
{
    public AssemblyController controller;
    public AssemblyStation station;

    [Header("Assembly panel")]
    public GameObject assemblyPanel;
    public Text progressText;
    public Text messageText;
    public Text[] stepTexts = new Text[0];
    public Button hintButton;
    public Button undoButton;
    public Button resetButton;
    public Toggle assistToggle;
    public Toggle guidedToggle;

    [Header("Test mode")]
    public GameObject jointPanel;
    public Text completeText;
    public Slider[] jointSliders = new Slider[0];
    public Text[] jointValueTexts = new Text[0];
    public Button zeroPoseButton;

    [Header("Start panel")]
    public GameObject startPanel;
    public Text startTitle;
    public RectTransform robotList;
    public Button cancelButton;
    public Button stopButton;

    [Header("HUD")]
    public GameObject promptPanel;
    public Text promptText;
    public Material highlightMaterial;

    // Order matches the generated sliders, see Build Assembly Table.
    public static readonly string[] JointNames =
    {
        "shoulder_pan", "shoulder_lift", "elbow_flex", "wrist_flex", "wrist_roll", "gripper"
    };

    static readonly Color PendingColor = new Color(0.70f, 0.72f, 0.76f);
    static readonly Color AvailableColor = new Color(1f, 0.87f, 0.35f);
    static readonly Color DoneColor = new Color(0.45f, 0.92f, 0.55f);

    float messageTimer;
    bool wired;

    void Start()
    {
        if (controller == null)
        {
            Debug.LogError("[SO101] AssemblyUI has no controller.", this);
            enabled = false;
            return;
        }
        controller.StateChanged += Refresh;
        controller.MessageShown += OnMessage;

        if (hintButton != null) hintButton.onClick.AddListener(OnHint);
        if (undoButton != null) undoButton.onClick.AddListener(OnUndo);
        if (resetButton != null) resetButton.onClick.AddListener(OnReset);
        if (zeroPoseButton != null) zeroPoseButton.onClick.AddListener(OnZeroPose);
        if (assistToggle != null) assistToggle.onValueChanged.AddListener(OnAssist);
        if (guidedToggle != null) guidedToggle.onValueChanged.AddListener(OnGuided);
        if (cancelButton != null) cancelButton.onClick.AddListener(OnCancel);
        if (stopButton != null) stopButton.onClick.AddListener(OnStop);

        for (int i = 0; i < jointSliders.Length && i < JointNames.Length; i++)
        {
            int index = i;
            jointSliders[i].onValueChanged.AddListener(value => OnJointChanged(index, value));
        }

        if (assistToggle != null) assistToggle.SetIsOnWithoutNotify(controller.Assist);
        if (guidedToggle != null) guidedToggle.SetIsOnWithoutNotify(controller.Guided);
        BuildRobotButtons();
        ShowStartPanel(false, false);
        SetPrompt(null);
        wired = true;
        Refresh();
    }

    void OnDestroy()
    {
        if (!wired || controller == null) return;
        controller.StateChanged -= Refresh;
        controller.MessageShown -= OnMessage;
    }

    void Update()
    {
        if (messageTimer <= 0f) return;
        messageTimer -= Time.deltaTime;
        if (messageTimer <= 0f && messageText != null) messageText.text = string.Empty;
    }

    #region Panels

    public void ShowStartPanel(bool open, bool assemblyActive)
    {
        if (startPanel != null && startPanel.activeSelf != open) startPanel.SetActive(open);
        if (startTitle != null) startTitle.text = assemblyActive ? "Assemble another robot" : "Start an assembly";
        if (stopButton != null) stopButton.gameObject.SetActive(assemblyActive);
        if (open) Refresh();
    }

    public void SetPrompt(string text)
    {
        bool show = !string.IsNullOrEmpty(text);
        if (promptPanel != null && promptPanel.activeSelf != show) promptPanel.SetActive(show);
        if (show && promptText != null) promptText.text = text;
    }

    void BuildRobotButtons()
    {
        if (robotList == null || station == null || station.catalog == null) return;
        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        float y = 0f;
        for (int i = 0; i < station.catalog.Count; i++)
        {
            int index = i;
            RobotAssemblyEntry entry = station.catalog.Get(i);
            var go = new GameObject("Robot" + i, typeof(RectTransform), typeof(Image), typeof(Button));
            go.layer = 5;
            var rect = (RectTransform)go.transform;
            rect.SetParent(robotList, false);
            rect.anchorMin = new Vector2(0f, 1f);
            rect.anchorMax = new Vector2(1f, 1f);
            rect.pivot = new Vector2(0.5f, 1f);
            rect.anchoredPosition = new Vector2(0f, y);
            rect.sizeDelta = new Vector2(0f, 50f);
            var image = go.GetComponent<Image>();
            image.color = new Color(0.19f, 0.21f, 0.26f, 1f);
            var button = go.GetComponent<Button>();
            button.targetGraphic = image;
            ColorBlock colors = button.colors;
            colors.highlightedColor = new Color(0.32f, 0.36f, 0.44f, 1f);
            colors.pressedColor = new Color(0.50f, 0.55f, 0.65f, 1f);
            button.colors = colors;
            button.onClick.AddListener(() => OnRobotSelected(index));

            var labelGo = new GameObject("Label", typeof(RectTransform), typeof(Text));
            labelGo.layer = 5;
            var labelRect = (RectTransform)labelGo.transform;
            labelRect.SetParent(rect, false);
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(12f, 4f);
            labelRect.offsetMax = new Vector2(-12f, -4f);
            var label = labelGo.GetComponent<Text>();
            label.font = font;
            label.fontSize = 15;
            label.color = Color.white;
            label.alignment = TextAnchor.MiddleLeft;
            label.horizontalOverflow = HorizontalWrapMode.Wrap;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.raycastTarget = false;
            label.text = string.IsNullOrEmpty(entry.description)
                ? entry.displayName
                : entry.displayName + "  (" + entry.description + ")";
            y -= 58f;
        }
    }

    void OnRobotSelected(int index)
    {
        if (station != null) station.StartAssembly(index);
    }

    void OnCancel()
    {
        if (station != null) station.ClosePanel();
    }

    void OnStop()
    {
        if (station == null) return;
        station.EndAssembly();
        station.ClosePanel();
    }

    #endregion

    void Refresh()
    {
        if (controller == null) return;
        bool active = controller.Active;
        if (assemblyPanel != null && assemblyPanel.activeSelf != active) assemblyPanel.SetActive(active);
        if (!active)
        {
            if (jointPanel != null && jointPanel.activeSelf) jointPanel.SetActive(false);
            return;
        }

        if (progressText != null) progressText.text = controller.PlacedCount + " / " + controller.TotalCount;

        string hintId = controller.NextHintPartId();
        AssemblyStepDef[] steps = controller.steps != null ? controller.steps.steps : null;
        if (steps != null && stepTexts != null)
        {
            for (int i = 0; i < steps.Length && i < stepTexts.Length; i++)
            {
                Text row = stepTexts[i];
                if (row == null) continue;
                bool placed = controller.IsPlaced(steps[i].partId);
                bool available = !placed && steps[i].partId == hintId;
                row.text = (placed ? "[x] " : "[ ] ") + steps[i].displayName;
                row.color = placed ? DoneColor : (available ? AvailableColor : PendingColor);
            }
        }

        if (undoButton != null) undoButton.interactable = controller.PlacedCount > 0;
        if (hintButton != null) hintButton.interactable = !controller.IsComplete;
        if (completeText != null) completeText.enabled = controller.IsComplete;
        if (jointPanel != null && jointPanel.activeSelf != controller.IsComplete) jointPanel.SetActive(controller.IsComplete);
        if (controller.IsComplete) SyncJointSliders();
    }

    void SyncJointSliders()
    {
        for (int i = 0; i < jointSliders.Length && i < JointNames.Length; i++)
        {
            JointInfo joint = controller.GetJoint(JointNames[i]);
            if (joint == null || jointSliders[i] == null) continue;
            jointSliders[i].minValue = joint.minAngle;
            jointSliders[i].maxValue = joint.maxAngle;
            if (!Mathf.Approximately(jointSliders[i].value, joint.currentAngle))
                jointSliders[i].SetValueWithoutNotify(joint.currentAngle);
            if (jointValueTexts != null && i < jointValueTexts.Length && jointValueTexts[i] != null)
                jointValueTexts[i].text = joint.currentAngle.ToString("F0") + " deg";
        }
    }

    void OnMessage(string text)
    {
        if (messageText == null) return;
        messageText.text = text;
        messageTimer = 4f;
    }

    void OnHint()
    {
        controller.ShowHint(highlightMaterial);
    }

    void OnUndo()
    {
        controller.Undo(out string _);
    }

    void OnReset()
    {
        controller.ResetAssembly();
        SyncJointSliders();
    }

    void OnAssist(bool value)
    {
        controller.SetAssist(value);
    }

    void OnGuided(bool value)
    {
        controller.SetGuided(value);
    }

    void OnZeroPose()
    {
        controller.ZeroPose();
        SyncJointSliders();
    }

    void OnJointChanged(int index, float value)
    {
        if (index < 0 || index >= JointNames.Length) return;
        controller.SetJointAngle(JointNames[index], value);
        if (jointValueTexts != null && index < jointValueTexts.Length && jointValueTexts[index] != null)
            jointValueTexts[index].text = value.ToString("F0") + " deg";
    }
}
