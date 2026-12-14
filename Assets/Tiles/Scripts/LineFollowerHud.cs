using UnityEngine;
using UnityEngine.UIElements;

// On-screen controls of a line follower run: time, distance and the five sensors top left, the keys top
// right, a speed slider at the bottom, and an "Off track!" card with a Pick Up button in the middle.
public class LineFollowerHud
{
    readonly LineFollowerRun run;
    readonly VisualElement layer;
    readonly Label timeLabel;
    readonly Label distanceLabel;
    readonly VisualElement[] sensorDots = new VisualElement[5];
    readonly Slider speedSlider;
    readonly Label speedLabel;
    readonly VisualElement offTrackCard;

    public LineFollowerHud(LineFollowerRun run, VisualElement root)
    {
        this.run = run;

        layer = new VisualElement { name = "line-follower-hud", pickingMode = PickingMode.Ignore };
        TrackUiKit.Fill(layer);
        layer.style.display = DisplayStyle.None;
        root.Add(layer);

        // Top left: stats and sensors.
        VisualElement stats = Card();
        stats.style.position = Position.Absolute;
        stats.style.left = 32;
        stats.style.top = 28;
        stats.style.minWidth = 260;
        layer.Add(stats);
        Label title = TrackUiKit.Text("LINE FOLLOWER", 16, TrackUiKit.Amber);
        title.style.letterSpacing = 3;
        title.style.marginBottom = 8;
        stats.Add(title);
        timeLabel = TrackUiKit.Text("", 26, TrackUiKit.Paper);
        stats.Add(timeLabel);
        distanceLabel = TrackUiKit.Text("", 20, TrackUiKit.Paper, false);
        distanceLabel.style.marginBottom = 10;
        stats.Add(distanceLabel);
        stats.Add(TrackUiKit.Text("SENSORS", 13, TrackUiKit.PaperHover));
        var dots = new VisualElement();
        dots.style.flexDirection = FlexDirection.Row;
        dots.style.marginTop = 6;
        stats.Add(dots);
        for (int i = 0; i < sensorDots.Length; i++)
        {
            var dot = new VisualElement();
            dot.style.width = 22;
            dot.style.height = 22;
            dot.style.marginRight = 8;
            TrackUiKit.SetRadius(dot, 11f);
            TrackUiKit.SetBorder(dot, 2f, TrackUiKit.Paper);
            dots.Add(dot);
            sensorDots[i] = dot;
        }

        // Top right: keys.
        VisualElement keys = Card();
        keys.style.position = Position.Absolute;
        keys.style.right = 32;
        keys.style.top = 28;
        keys.Add(KeyRow("R", "Pick up robot"));
        keys.Add(KeyRow("- / +", "Speed"));
        keys.Add(KeyRow("F / ESC", "End run"));
        layer.Add(keys);

        // Bottom: speed slider. It takes clicks, the rest of the layer doesn't.
        var bottom = new VisualElement { pickingMode = PickingMode.Ignore };
        bottom.style.position = Position.Absolute;
        bottom.style.left = 0;
        bottom.style.right = 0;
        bottom.style.bottom = 32;
        bottom.style.alignItems = Align.Center;
        layer.Add(bottom);
        VisualElement speedCard = Card();
        speedCard.style.flexDirection = FlexDirection.Row;
        speedCard.style.alignItems = Align.Center;
        speedCard.pickingMode = PickingMode.Position;
        bottom.Add(speedCard);
        Label speedTitle = TrackUiKit.Text("SPEED", 16, TrackUiKit.Amber);
        speedTitle.style.letterSpacing = 3;
        speedTitle.style.marginRight = 16;
        speedCard.Add(speedTitle);
        speedSlider = new Slider(run.minSpeed, run.maxSpeed);
        speedSlider.style.width = 360;
        speedSlider.RegisterValueChangedCallback(evt => run.SetSpeed(evt.newValue));
        speedCard.Add(speedSlider);
        speedLabel = TrackUiKit.Text("", 22, TrackUiKit.Paper);
        speedLabel.style.marginLeft = 16;
        speedLabel.style.minWidth = 110;
        speedCard.Add(speedLabel);

        // Middle: off track.
        var middle = new VisualElement { pickingMode = PickingMode.Ignore };
        TrackUiKit.Fill(middle);
        middle.style.alignItems = Align.Center;
        middle.style.justifyContent = Justify.Center;
        layer.Add(middle);
        offTrackCard = new VisualElement();
        offTrackCard.style.backgroundColor = TrackUiKit.Paper;
        offTrackCard.style.alignItems = Align.Center;
        TrackUiKit.SetPadding(offTrackCard, 44, 28);
        TrackUiKit.SetRadius(offTrackCard, 18f);
        TrackUiKit.SetBorder(offTrackCard, 3f, TrackUiKit.Danger);
        offTrackCard.style.display = DisplayStyle.None;
        middle.Add(offTrackCard);
        offTrackCard.Add(TrackUiKit.Text("Off track!", 40, TrackUiKit.Danger));
        Label reason = TrackUiKit.Text("The robot lost the line.", 20, TrackUiKit.InkSoft, false);
        reason.style.marginTop = 4;
        reason.style.marginBottom = 20;
        offTrackCard.Add(reason);
        Label pickUp = TrackUiKit.Button("PICK UP", TrackUiKit.Amber, TrackUiKit.AmberHover, TrackUiKit.Ink, 24, run.PickUp);
        pickUp.style.minWidth = 220;
        offTrackCard.Add(pickUp);
        Label pickUpHint = TrackUiKit.Text("Puts the robot back at the start   [R]", 14, TrackUiKit.InkSoft, false);
        pickUpHint.style.marginTop = 10;
        offTrackCard.Add(pickUpHint);
    }

    public void Show(bool show)
    {
        layer.style.display = show ? DisplayStyle.Flex : DisplayStyle.None;
        if (!show) return;
        layer.BringToFront();
        speedSlider.lowValue = run.minSpeed;
        speedSlider.highValue = run.maxSpeed;
        RefreshSpeed();
        Refresh();
    }

    public void RefreshSpeed()
    {
        speedSlider.SetValueWithoutNotify(run.Speed);
        speedLabel.text = run.Speed.ToString("0.00") + " m/s";
    }

    public void Refresh()
    {
        float time = run.RunTime;
        timeLabel.text = Mathf.FloorToInt(time / 60f).ToString("00") + ":" + (time % 60f).ToString("00.0");
        distanceLabel.text = run.Distance.ToString("0.00") + " m";
        bool[] sensors = run.Sensors;
        for (int i = 0; i < sensorDots.Length && i < sensors.Length; i++)
            sensorDots[i].style.backgroundColor = sensors[i] ? TrackUiKit.Sage : Color.clear;
        offTrackCard.style.display = run.OffTrack ? DisplayStyle.Flex : DisplayStyle.None;
    }

    static VisualElement Card()
    {
        var card = new VisualElement { pickingMode = PickingMode.Ignore };
        card.style.backgroundColor = TrackUiKit.Panel;
        TrackUiKit.SetPadding(card, 22, 16);
        TrackUiKit.SetRadius(card, 16f);
        return card;
    }

    static VisualElement KeyRow(string key, string action)
    {
        var row = new VisualElement { pickingMode = PickingMode.Ignore };
        row.style.flexDirection = FlexDirection.Row;
        row.style.alignItems = Align.Center;
        row.style.marginTop = 3;
        row.style.marginBottom = 3;
        Label cap = TrackUiKit.Text(key, 16, TrackUiKit.Ink);
        cap.style.backgroundColor = TrackUiKit.Amber;
        cap.style.minWidth = 72;
        cap.style.unityTextAlign = TextAnchor.MiddleCenter;
        TrackUiKit.SetPadding(cap, 8, 3);
        TrackUiKit.SetRadius(cap, 6f);
        row.Add(cap);
        Label text = TrackUiKit.Text(action, 18, TrackUiKit.Paper);
        text.style.marginLeft = 12;
        row.Add(text);
        return row;
    }
}
