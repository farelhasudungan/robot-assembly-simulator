using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// The in-game track editor: a flat top-down picture of the track's edit area divided into its grid, like
// the Scene view, with the tile choices on the right and a banner with the controls on top.
// Left click places the selected tile, and holding it while dragging keeps placing. Right click turns
// the tile under the pointer, or the tile about to be placed when the cell is empty. Shift + left drag
// erases. Up on the screen is +Z of the track and right is +X. "Finish and Play" raises FinishAndPlayClicked.
public class LineTrackEditorView
{
    static readonly Color Scrim = TrackUiKit.Scrim;
    static readonly Color Paper = TrackUiKit.Paper;
    static readonly Color Ink = TrackUiKit.Ink;
    static readonly Color InkSoft = TrackUiKit.InkSoft;
    static readonly Color Amber = TrackUiKit.Amber;
    static readonly Color Blue = TrackUiKit.Blue;
    static readonly Color BlueSoft = TrackUiKit.BlueSoft;
    static readonly Color Board = new Color32(247, 246, 242, 255);
    static readonly Color GridLine = new Color(0.1f, 0.6f, 1f, 0.55f);
    static readonly Color Erase = TrackUiKit.Danger;
    static readonly Color Sage = TrackUiKit.Sage;
    static readonly Color SageHover = TrackUiKit.SageHover;

    const float MaxBoardWidth = 1180f;
    const float MaxBoardHeight = 740f;
    const float OptionSize = 108f;

    readonly LineTrack track;
    readonly VisualElement overlay;
    readonly VisualElement board;
    readonly VisualElement hover;
    readonly VisualElement hoverImage;
    readonly Label rotationLabel;
    readonly List<int> types;
    readonly List<VisualElement> options = new List<VisualElement>();
    readonly List<VisualElement> optionImages = new List<VisualElement>();
    readonly List<Label> optionLabels = new List<Label>();

    RectInt area;
    float cellSize;
    VisualElement[,] cellImages;
    int selected;
    int brushTurns;

    readonly VisualElement confirm;
    Label confirmText;
    Label confirmYes;
    Label confirmNo;
    Action confirmYesAction;
    Action confirmNoAction;
    bool visible;
    bool painting;
    bool erasing;
    Vector2Int lastCell;
    Vector2Int? hoveredCell;

    public bool Visible { get { return visible; } }

    public event Action FinishAndPlayClicked;

    public bool ConfirmOpen { get { return confirm.style.display == DisplayStyle.Flex; } }

    public LineTrackEditorView(LineTrack track, VisualElement root)
    {
        this.track = track;
        types = track.AvailableTypes();

        overlay = new VisualElement { name = "track-editor" };
        overlay.style.position = Position.Absolute;
        overlay.style.left = 0;
        overlay.style.top = 0;
        overlay.style.right = 0;
        overlay.style.bottom = 0;
        overlay.style.backgroundColor = Scrim;
        overlay.style.paddingLeft = 40;
        overlay.style.paddingRight = 40;
        overlay.style.paddingTop = 28;
        overlay.style.paddingBottom = 28;
        overlay.style.display = DisplayStyle.None;
        // Keep right clicks from opening anything underneath.
        overlay.RegisterCallback<ContextClickEvent>(evt => evt.StopPropagation());
        root.Add(overlay);

        overlay.Add(BuildBanner());

        var body = new VisualElement();
        body.style.flexGrow = 1;
        body.style.flexDirection = FlexDirection.Row;
        body.style.alignItems = Align.Center;
        overlay.Add(body);

        var boardHolder = new VisualElement();
        boardHolder.style.flexGrow = 1;
        boardHolder.style.alignItems = Align.Center;
        boardHolder.style.justifyContent = Justify.Center;
        body.Add(boardHolder);

        board = new VisualElement { name = "track-editor-board" };
        board.style.backgroundColor = Board;
        TrackUiKit.SetBorder(board, 3f, Ink);
        boardHolder.Add(board);

        hover = new VisualElement { pickingMode = PickingMode.Ignore };
        hover.style.position = Position.Absolute;
        TrackUiKit.SetBorder(hover, 3f, Blue);
        hoverImage = new VisualElement { pickingMode = PickingMode.Ignore };
        Fill(hoverImage);
        hoverImage.style.opacity = 0.55f;
        hover.Add(hoverImage);

        board.RegisterCallback<PointerDownEvent>(OnPointerDown);
        board.RegisterCallback<PointerMoveEvent>(OnPointerMove);
        board.RegisterCallback<PointerUpEvent>(OnPointerUp);
        board.RegisterCallback<PointerLeaveEvent>(evt => SetHovered(null));
        board.RegisterCallback<PointerCaptureOutEvent>(evt => painting = false);

        body.Add(BuildPalette(out rotationLabel));

        confirm = BuildConfirm();
        overlay.Add(confirm);
    }

    #region Layout

    VisualElement BuildBanner()
    {
        var banner = new VisualElement();
        banner.style.alignItems = Align.Center;
        banner.style.marginBottom = 18;

        var title = new Label("TRACK EDITOR");
        title.style.color = Amber;
        title.style.fontSize = 22;
        title.style.unityFontStyleAndWeight = FontStyle.Bold;
        title.style.letterSpacing = 4;
        title.style.marginBottom = 10;
        banner.Add(title);

        var keys = new VisualElement();
        keys.style.flexDirection = FlexDirection.Row;
        keys.style.flexWrap = Wrap.Wrap;
        keys.style.justifyContent = Justify.Center;
        keys.Add(KeyHint("LEFT CLICK", "Place"));
        keys.Add(KeyHint("RIGHT CLICK", "Rotate"));
        keys.Add(KeyHint("HOLD + DRAG", "Paint tiles"));
        keys.Add(KeyHint("F / ESC", "Done"));
        banner.Add(keys);
        return banner;
    }

    static VisualElement KeyHint(string key, string action)
    {
        var row = new VisualElement();
        row.style.flexDirection = FlexDirection.Row;
        row.style.alignItems = Align.Center;
        row.style.marginLeft = 18;
        row.style.marginRight = 18;

        var cap = new Label(key);
        cap.style.backgroundColor = Amber;
        cap.style.color = Ink;
        cap.style.fontSize = 26;
        cap.style.unityFontStyleAndWeight = FontStyle.Bold;
        cap.style.paddingLeft = 14;
        cap.style.paddingRight = 14;
        cap.style.paddingTop = 6;
        cap.style.paddingBottom = 6;
        TrackUiKit.SetRadius(cap, 10f);
        row.Add(cap);

        var text = new Label(action);
        text.style.color = Paper;
        text.style.fontSize = 30;
        text.style.unityFontStyleAndWeight = FontStyle.Bold;
        text.style.marginLeft = 12;
        row.Add(text);
        return row;
    }

    VisualElement BuildPalette(out Label rotation)
    {
        var panel = new VisualElement();
        panel.style.width = 236f;
        panel.style.marginLeft = 32;
        panel.style.backgroundColor = Paper;
        panel.style.paddingLeft = 22;
        panel.style.paddingRight = 22;
        panel.style.paddingTop = 18;
        panel.style.paddingBottom = 18;
        panel.style.alignItems = Align.Center;
        TrackUiKit.SetRadius(panel, 18f);

        var heading = new Label("TILES");
        heading.style.color = InkSoft;
        heading.style.fontSize = 18;
        heading.style.unityFontStyleAndWeight = FontStyle.Bold;
        heading.style.letterSpacing = 3;
        heading.style.marginBottom = 12;
        panel.Add(heading);

        for (int i = 0; i < types.Count; i++)
        {
            int index = i;
            var option = new VisualElement();
            option.style.alignItems = Align.Center;
            option.style.paddingLeft = 6;
            option.style.paddingRight = 6;
            option.style.paddingTop = 6;
            option.style.paddingBottom = 6;
            option.style.marginBottom = 8;
            TrackUiKit.SetRadius(option, 12f);
            option.RegisterCallback<PointerDownEvent>(evt =>
            {
                if (evt.button != 0) return;
                Select(index);
                evt.StopPropagation();
            });

            var frame = new VisualElement { pickingMode = PickingMode.Ignore };
            frame.style.width = OptionSize;
            frame.style.height = OptionSize;
            frame.style.backgroundColor = Board;
            TrackUiKit.SetBorder(frame, 1f, GridLine);
            var image = new VisualElement { pickingMode = PickingMode.Ignore };
            Fill(image);
            SetImage(image, track.TextureFor(types[i]), 0);
            frame.Add(image);
            option.Add(frame);

            var label = new Label(TypeName(types[i])) { pickingMode = PickingMode.Ignore };
            label.style.fontSize = 18;
            label.style.unityFontStyleAndWeight = FontStyle.Bold;
            label.style.marginTop = 6;
            option.Add(label);

            panel.Add(option);
            options.Add(option);
            optionImages.Add(image);
            optionLabels.Add(label);
        }

        rotation = new Label();
        rotation.style.color = Ink;
        rotation.style.fontSize = 18;
        rotation.style.unityFontStyleAndWeight = FontStyle.Bold;
        rotation.style.marginTop = 4;
        panel.Add(rotation);

        var tips = new Label("Q / E also rotate\nShift + drag erases");
        tips.style.color = InkSoft;
        tips.style.fontSize = 14;
        tips.style.unityTextAlign = TextAnchor.MiddleCenter;
        tips.style.marginTop = 6;
        panel.Add(tips);

        panel.Add(BuildPlayButton());
        return panel;
    }

    VisualElement BuildPlayButton()
    {
        Label button = TrackUiKit.Button("FINISH AND PLAY", Sage, SageHover, Color.white, 20,
            () => FinishAndPlayClicked?.Invoke());
        button.style.marginTop = 16;
        button.style.alignSelf = Align.Stretch;
        button.style.paddingLeft = 8;
        button.style.paddingRight = 8;
        button.style.paddingTop = 14;
        button.style.paddingBottom = 14;
        return button;
    }

    // A question over the whole editor, which blocks the board until one of its buttons is clicked.
    VisualElement BuildConfirm()
    {
        var scrim = new VisualElement();
        TrackUiKit.Fill(scrim);
        scrim.style.backgroundColor = new Color(0f, 0f, 0f, 0.45f);
        scrim.style.alignItems = Align.Center;
        scrim.style.justifyContent = Justify.Center;
        scrim.style.display = DisplayStyle.None;
        scrim.RegisterCallback<PointerDownEvent>(evt => evt.StopPropagation());

        var card = new VisualElement();
        card.style.backgroundColor = Paper;
        card.style.maxWidth = 760;
        card.style.alignItems = Align.Center;
        TrackUiKit.SetPadding(card, 40, 30);
        TrackUiKit.SetRadius(card, 18f);
        TrackUiKit.SetBorder(card, 3f, Amber);
        scrim.Add(card);

        confirmText = TrackUiKit.Text("", 28, Ink);
        confirmText.style.whiteSpace = WhiteSpace.Normal;
        confirmText.style.unityTextAlign = TextAnchor.MiddleCenter;
        confirmText.style.marginBottom = 26;
        card.Add(confirmText);

        var buttons = new VisualElement();
        buttons.style.flexDirection = FlexDirection.Row;
        buttons.style.justifyContent = Justify.Center;
        card.Add(buttons);

        confirmYes = TrackUiKit.Button("", Sage, SageHover, Color.white, 22, () => AnswerConfirm(true));
        confirmYes.style.marginRight = 16;
        buttons.Add(confirmYes);
        confirmNo = TrackUiKit.Button("", TrackUiKit.PaperHover, TrackUiKit.Paper, Ink, 22, () => AnswerConfirm(false));
        TrackUiKit.SetBorder(confirmNo, 2f, Ink);
        buttons.Add(confirmNo);

        var hint = TrackUiKit.Text("ESC to go back", 14, InkSoft);
        hint.style.marginTop = 16;
        card.Add(hint);
        return scrim;
    }

    void AnswerConfirm(bool yes)
    {
        Action answer = yes ? confirmYesAction : confirmNoAction;
        HideConfirm();
        if (answer != null) answer();
    }

    // Lays out one cell per grid square of the edit area. Rebuilt on open in case the area changed.
    void BuildBoard()
    {
        area = track.EditArea;
        int columns = Mathf.Max(1, area.width);
        int rows = Mathf.Max(1, area.height);
        cellSize = Mathf.Clamp(Mathf.Floor(Mathf.Min(MaxBoardWidth / columns, MaxBoardHeight / rows)), 16f, 120f);

        board.Clear();
        board.style.width = columns * cellSize + 6f;
        board.style.height = rows * cellSize + 6f;
        cellImages = new VisualElement[columns, rows];
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                var cell = new VisualElement { pickingMode = PickingMode.Ignore };
                cell.style.position = Position.Absolute;
                cell.style.left = column * cellSize;
                cell.style.top = row * cellSize;
                cell.style.width = cellSize;
                cell.style.height = cellSize;
                if (column < columns - 1)
                {
                    cell.style.borderRightWidth = 1f;
                    cell.style.borderRightColor = GridLine;
                }
                if (row < rows - 1)
                {
                    cell.style.borderBottomWidth = 1f;
                    cell.style.borderBottomColor = GridLine;
                }
                var image = new VisualElement { pickingMode = PickingMode.Ignore };
                Fill(image);
                cell.Add(image);
                board.Add(cell);
                cellImages[column, row] = image;
            }
        }
        hover.style.width = cellSize;
        hover.style.height = cellSize;
        board.Add(hover);
        SetHovered(null);
    }

    #endregion

    #region Public

    public void Show(bool show)
    {
        if (show == visible) return;
        visible = show;
        painting = false;
        HideConfirm();
        overlay.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        if (!show) return;

        overlay.BringToFront();
        BuildBoard();
        for (int row = 0; row < area.height; row++)
        {
            for (int column = 0; column < area.width; column++) RefreshCell(column, row);
        }
        Select(Mathf.Clamp(selected, 0, Mathf.Max(0, types.Count - 1)));
    }

    public void ShowConfirm(string message, string yesText, string noText, Action onYes, Action onNo)
    {
        confirmText.text = message;
        confirmYes.text = yesText;
        confirmNo.text = noText ?? string.Empty;
        // Without a second answer the card is just a message with one button.
        confirmNo.style.display = string.IsNullOrEmpty(noText) ? DisplayStyle.None : DisplayStyle.Flex;
        confirmYes.style.marginRight = string.IsNullOrEmpty(noText) ? 0 : 16;
        confirmYesAction = onYes;
        confirmNoAction = onNo;
        painting = false;
        confirm.style.display = DisplayStyle.Flex;
        confirm.BringToFront();
    }

    public void HideConfirm()
    {
        confirm.style.display = DisplayStyle.None;
        confirmYesAction = null;
        confirmNoAction = null;
    }

    // Keyboard shortcuts, called every frame while the editor is open.
    public void Tick(IInputBackend input)
    {
        if (ConfirmOpen) return;
        int steps = input.RotateSteps;
        if (steps != 0) SetBrushTurns(brushTurns + steps);
    }

    #endregion

    #region Editing

    void OnPointerDown(PointerDownEvent evt)
    {
        Vector2Int? cell = CellAt(evt.localPosition);
        if (evt.button == 0)
        {
            painting = true;
            erasing = evt.shiftKey;
            board.CapturePointer(evt.pointerId);
            if (cell.HasValue) Paint(cell.Value);
            lastCell = cell ?? new Vector2Int(int.MinValue, int.MinValue);
        }
        else if (evt.button == 1 && cell.HasValue)
        {
            RotateAt(cell.Value);
        }
        SetHovered(cell);
        evt.StopPropagation();
    }

    void OnPointerMove(PointerMoveEvent evt)
    {
        Vector2Int? cell = CellAt(evt.localPosition);
        SetHovered(cell);
        if (!painting || !cell.HasValue || cell.Value == lastCell) return;

        // A quick drag skips cells between two events: fill the line between them.
        Vector2Int from = lastCell.x == int.MinValue ? cell.Value : lastCell;
        Vector2Int to = cell.Value;
        int steps = Mathf.Max(Mathf.Abs(to.x - from.x), Mathf.Abs(to.y - from.y));
        for (int i = 1; i <= steps; i++)
        {
            float t = i / (float)steps;
            Paint(new Vector2Int(Mathf.RoundToInt(Mathf.Lerp(from.x, to.x, t)),
                Mathf.RoundToInt(Mathf.Lerp(from.y, to.y, t))));
        }
        if (steps == 0) Paint(to);
        lastCell = to;
    }

    void OnPointerUp(PointerUpEvent evt)
    {
        if (evt.button != 0) return;
        painting = false;
        if (board.HasPointerCapture(evt.pointerId)) board.ReleasePointer(evt.pointerId);
    }

    void Paint(Vector2Int cell)
    {
        if (types.Count == 0) return;
        if (erasing)
        {
            track.RemoveTile(cell);
        }
        else
        {
            int type = types[selected];
            LineTrackTile tile = track.TileAt(cell);
            if (tile != null && tile.Type == type && tile.Turns == brushTurns) return;
            track.SetTile(cell, type, brushTurns);
        }
        RefreshCell(cell);
    }

    // Turns the tile in the cell clockwise; the next tiles placed take the same turn. An empty cell turns
    // the tile about to be placed.
    void RotateAt(Vector2Int cell)
    {
        LineTrackTile tile = track.TileAt(cell);
        if (tile == null)
        {
            SetBrushTurns(brushTurns + 1);
            return;
        }
        int turns = (tile.Turns + 1) & 3;
        track.SetTile(cell, tile.Type, turns);
        RefreshCell(cell);
        SetBrushTurns(turns);
    }

    void Select(int index)
    {
        if (types.Count == 0) return;
        selected = Mathf.Clamp(index, 0, types.Count - 1);
        for (int i = 0; i < options.Count; i++)
        {
            bool on = i == selected;
            options[i].style.backgroundColor = on ? BlueSoft : Color.clear;
            TrackUiKit.SetBorder(options[i], 4f, on ? Blue : Color.clear);
            optionLabels[i].style.color = on ? Blue : Ink;
        }
        RefreshBrush();
    }

    void SetBrushTurns(int turns)
    {
        brushTurns = turns & 3;
        RefreshBrush();
    }

    #endregion

    #region Drawing

    void RefreshBrush()
    {
        for (int i = 0; i < optionImages.Count; i++) SetImage(optionImages[i], track.TextureFor(types[i]), brushTurns);
        rotationLabel.text = "Rotation: " + brushTurns * 90 + "°";
        SetHovered(hoveredCell);
    }

    void RefreshCell(Vector2Int cell)
    {
        RefreshCell(cell.x - area.xMin, area.yMax - 1 - cell.y);
    }

    void RefreshCell(int column, int row)
    {
        if (cellImages == null || column < 0 || row < 0 || column >= area.width || row >= area.height) return;
        LineTrackTile tile = track.TileAt(new Vector2Int(area.xMin + column, area.yMax - 1 - row));
        if (tile == null) SetImage(cellImages[column, row], null, 0);
        else SetImage(cellImages[column, row], track.TextureFor(tile.Type), tile.Turns);
    }

    // Outlines the cell under the pointer and shows the tile that a left click would place there. Over a
    // placed tile only the outline shows, so the tile stays readable while it is turned.
    void SetHovered(Vector2Int? cell)
    {
        hoveredCell = cell;
        if (!cell.HasValue || types.Count == 0)
        {
            hover.style.display = DisplayStyle.None;
            return;
        }
        int column = cell.Value.x - area.xMin;
        int row = area.yMax - 1 - cell.Value.y;
        hover.style.display = DisplayStyle.Flex;
        hover.style.left = column * cellSize;
        hover.style.top = row * cellSize;

        bool showBrush = !erasing && !painting && track.TileAt(cell.Value) == null;
        TrackUiKit.SetBorder(hover, 3f, painting && erasing ? Erase : Blue);
        SetImage(hoverImage, showBrush ? track.TextureFor(types[selected]) : null, brushTurns);
    }

    // Cell of the track under a point of the board, or null outside the edit area.
    Vector2Int? CellAt(Vector3 boardPosition)
    {
        if (cellSize <= 0f) return null;
        // The board's 3 px border sits around the cells.
        int column = Mathf.FloorToInt((boardPosition.x - 3f) / cellSize);
        int row = Mathf.FloorToInt((boardPosition.y - 3f) / cellSize);
        if (column < 0 || row < 0 || column >= area.width || row >= area.height) return null;
        return new Vector2Int(area.xMin + column, area.yMax - 1 - row);
    }

    static string TypeName(int type)
    {
        switch (type)
        {
            case 2: return "Straight";
            case 3: return "Curve";
            case 11: return "Blank";
            case 14: return "Corner";
            default: return "Tile #" + type;
        }
    }

    static void SetImage(VisualElement element, Texture texture, int turns)
    {
        var image = texture as Texture2D;
        element.style.display = image != null ? DisplayStyle.Flex : DisplayStyle.None;
        if (image == null) return;
        element.style.backgroundImage = new StyleBackground(image);
        // Turns are clockwise seen from above, and up on the screen is +Z, so they map to a UI rotation.
        element.style.rotate = new StyleRotate(new Rotate(new Angle((turns & 3) * 90f, AngleUnit.Degree)));
    }

    static void Fill(VisualElement element)
    {
        element.style.position = Position.Absolute;
        element.style.left = 0;
        element.style.top = 0;
        element.style.right = 0;
        element.style.bottom = 0;
        element.style.backgroundSize = new StyleBackgroundSize(
            new BackgroundSize(Length.Percent(100), Length.Percent(100)));
    }



    #endregion
}
