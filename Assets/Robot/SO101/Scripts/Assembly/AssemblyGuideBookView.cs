using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UIElements;

// Fills and drives the Guide Book modal declared in WorkshopUI.uxml. Owned by AssemblyUI, which decides
// when the book opens and closes; this class only knows about pages.
//
// Page layout of every book: 0 = Overview, 1..N = one page per assembly step (same order as the robot's
// AssemblySteps asset), N + 1 = final "Test & Learn" page. The text comes from the robot's
// AssemblyGuideBook; step order, prerequisites and joints come from the steps asset, so the book always
// matches the real build. When the open book belongs to the robot on the workbench, pages also show the
// player's progress (placed, next up, locked).
public class AssemblyGuideBookView
{
    readonly AssemblyStation station;
    readonly AssemblyController controller;
    readonly Action<string> playSound;

    VisualElement robotTabs;
    ScrollView toc;
    ScrollView body;
    Label bookTitle;
    Label bookSubtitle;
    Label progressLabel;
    Label kicker;
    Label statusPill;
    Label pageTitle;
    Label pageNumber;
    Button btnPrev;
    Button btnNext;
    Button btnCurrent;

    readonly List<VisualElement> tocRows = new List<VisualElement>();
    readonly List<VisualElement> tocBadges = new List<VisualElement>();

    int robotIndex;
    int pageIndex;

    static readonly AssemblyStepDef[] NoSteps = new AssemblyStepDef[0];

    public Button CloseButton { get; private set; }
    public int RobotIndex { get { return robotIndex; } }
    public int PageIndex { get { return pageIndex; } }
    public int PageCount { get { return Steps.Length + 2; } }

    public AssemblyGuideBookView(AssemblyStation station, AssemblyController controller, Action<string> playSound)
    {
        this.station = station;
        this.controller = controller;
        this.playSound = playSound;
    }

    public bool Bind(VisualElement root)
    {
        if (root == null) return false;
        robotTabs = root.Q<VisualElement>("guide-robot-tabs");
        toc = root.Q<ScrollView>("guide-toc");
        body = root.Q<ScrollView>("guide-page-body");
        bookTitle = root.Q<Label>("guide-book-title");
        bookSubtitle = root.Q<Label>("guide-book-subtitle");
        progressLabel = root.Q<Label>("guide-progress");
        kicker = root.Q<Label>("guide-page-kicker");
        statusPill = root.Q<Label>("guide-page-status");
        pageTitle = root.Q<Label>("guide-page-title");
        pageNumber = root.Q<Label>("guide-page-number");
        btnPrev = root.Q<Button>("btn-guide-prev");
        btnNext = root.Q<Button>("btn-guide-next");
        btnCurrent = root.Q<Button>("btn-guide-current");
        CloseButton = root.Q<Button>("btn-guide-close");

        if (btnPrev != null) btnPrev.clicked += Prev;
        if (btnNext != null) btnNext.clicked += Next;
        if (btnCurrent != null) btnCurrent.clicked += () => GoTo(CurrentProgressPage());
        return toc != null && body != null;
    }

    #region Navigation

    // Opens the book of one robot. jumpToProgress opens the page of the player's next step when this
    // robot is on the workbench, otherwise the overview.
    public void Open(int robot, bool jumpToProgress)
    {
        int count = station != null && station.catalog != null ? station.catalog.Count : 0;
        robotIndex = count > 0 ? Mathf.Clamp(robot, 0, count - 1) : 0;
        pageIndex = jumpToProgress ? CurrentProgressPage() : 0;
        BuildTabs();
        BuildToc();
        Refresh();
    }

    public void Next() { GoTo(pageIndex + 1); }
    public void Prev() { GoTo(pageIndex - 1); }

    public void GoTo(int page)
    {
        int clamped = Mathf.Clamp(page, 0, PageCount - 1);
        if (clamped == pageIndex) return;
        pageIndex = clamped;
        playSound?.Invoke("page");
        Refresh();
    }

    // Page of the step the player should build next, the final page when the robot is complete, or the
    // overview when this robot is not the one on the workbench.
    public int CurrentProgressPage()
    {
        if (!IsActiveRobot) return 0;
        if (controller.IsComplete) return PageCount - 1;
        int index = StepIndex(controller.NextHintPartId());
        return index >= 0 ? index + 1 : 0;
    }

    #endregion

    #region Data helpers

    RobotAssemblyEntry Entry
    {
        get { return station != null && station.catalog != null ? station.catalog.Get(robotIndex) : null; }
    }

    AssemblyGuideBook Book { get { return Entry != null ? Entry.guideBook : null; } }

    AssemblyStepDef[] Steps
    {
        get
        {
            RobotAssemblyEntry entry = Entry;
            return entry != null && entry.steps != null && entry.steps.steps != null ? entry.steps.steps : NoSteps;
        }
    }

    bool IsActiveRobot
    {
        get
        {
            RobotAssemblyEntry entry = Entry;
            return entry != null && station != null && controller != null && controller.Active && station.ActiveEntry == entry;
        }
    }

    int StepIndex(string partId)
    {
        if (string.IsNullOrEmpty(partId)) return -1;
        AssemblyStepDef[] steps = Steps;
        for (int i = 0; i < steps.Length; i++)
        {
            if (steps[i].partId == partId) return i;
        }
        return -1;
    }

    string PartName(string partId)
    {
        int index = StepIndex(partId);
        if (index < 0) return partId;
        string name = Steps[index].displayName;
        return string.IsNullOrEmpty(name) ? partId : name;
    }

    string RobotTitle()
    {
        AssemblyGuideBook book = Book;
        if (book != null && !string.IsNullOrEmpty(book.bookTitle)) return book.bookTitle;
        RobotAssemblyEntry entry = Entry;
        return entry != null && !string.IsNullOrEmpty(entry.displayName) ? entry.displayName : "Robot";
    }

    enum StepState { Unknown, Placed, NextUp, Ready, Locked }

    StepState StateOf(AssemblyStepDef step)
    {
        if (!IsActiveRobot || step == null) return StepState.Unknown;
        if (controller.IsPlaced(step.partId)) return StepState.Placed;
        if (controller.CanPlaceNow(controller.GetStep(step.partId)))
            return step.partId == controller.NextHintPartId() ? StepState.NextUp : StepState.Ready;
        return StepState.Locked;
    }

    #endregion

    #region Builders

    void BuildTabs()
    {
        if (robotTabs == null) return;
        robotTabs.Clear();
        if (station == null || station.catalog == null) return;

        for (int i = 0; i < station.catalog.Count; i++)
        {
            RobotAssemblyEntry entry = station.catalog.Get(i);
            if (entry == null) continue;
            int index = i;
            bool onBench = controller != null && controller.Active && station.ActiveEntry == entry;
            var tab = new Button(() =>
            {
                if (index == robotIndex) return;
                playSound?.Invoke("page");
                Open(index, true);
            });
            tab.text = onBench ? entry.displayName + "  (on bench)" : entry.displayName;
            tab.AddToClassList("guide-robot-tab");
            tab.EnableInClassList("guide-robot-tab-active", i == robotIndex);
            robotTabs.Add(tab);
        }
    }

    void BuildToc()
    {
        if (toc == null) return;
        toc.Clear();
        tocRows.Clear();
        tocBadges.Clear();

        AssemblyStepDef[] steps = Steps;
        AddTocRow(0, "i", "Overview", true);
        for (int i = 0; i < steps.Length; i++)
        {
            AddTocRow(i + 1, (i + 1).ToString(), steps[i].displayName, false);
        }
        AssemblyGuideBook book = Book;
        string finalTitle = book != null && !string.IsNullOrEmpty(book.finalTitle) ? book.finalTitle : "Test & Learn";
        AddTocRow(steps.Length + 1, "*", finalTitle, true);
    }

    void AddTocRow(int page, string badgeText, string label, bool chapter)
    {
        var row = new VisualElement();
        row.AddToClassList("guide-toc-row");
        if (chapter) row.AddToClassList("guide-toc-chapter");

        var badge = new VisualElement();
        badge.AddToClassList("guide-toc-badge");
        if (chapter) badge.AddToClassList("guide-toc-badge-chapter");
        var num = new Label(badgeText);
        num.AddToClassList("guide-toc-badge-num");
        badge.Add(num);
        row.Add(badge);

        var text = new Label(label);
        text.AddToClassList("guide-toc-label");
        row.Add(text);

        row.RegisterCallback<ClickEvent>(evt => GoTo(page));
        toc.Add(row);
        tocRows.Add(row);
        tocBadges.Add(badge);
    }

    #endregion

    #region Rendering

    // Re-reads progress and redraws the open page. Called on page turns and whenever the assembly changes.
    public void Refresh()
    {
        if (body == null) return;
        if (pageIndex >= PageCount) pageIndex = PageCount - 1;

        AssemblyGuideBook book = Book;
        AssemblyStepDef[] steps = Steps;
        bool active = IsActiveRobot;

        if (bookTitle != null) bookTitle.text = RobotTitle();
        if (bookSubtitle != null)
        {
            string sub = book != null && !string.IsNullOrEmpty(book.subtitle) ? book.subtitle : (Entry != null ? Entry.description : string.Empty);
            bookSubtitle.text = sub ?? string.Empty;
        }
        if (progressLabel != null)
        {
            progressLabel.text = active
                ? "Your progress: " + controller.PlacedCount + " / " + controller.TotalCount + " parts placed."
                : "This kit is not on the workbench. Press F at the workbench to start building it.";
        }

        RefreshTocStates(steps);

        body.Clear();
        if (pageIndex == 0) RenderOverview(book, steps);
        else if (pageIndex == PageCount - 1) RenderFinal(book, steps.Length);
        else RenderStep(book, steps, pageIndex - 1);

        if (pageNumber != null) pageNumber.text = "Page " + (pageIndex + 1) + " / " + PageCount;
        if (btnPrev != null) btnPrev.SetEnabled(pageIndex > 0);
        if (btnNext != null) btnNext.SetEnabled(pageIndex < PageCount - 1);
        if (btnCurrent != null)
        {
            btnCurrent.EnableInClassList("hidden", !active);
            btnCurrent.SetEnabled(active && CurrentProgressPage() != pageIndex);
        }

        body.scrollOffset = Vector2.zero;
        if (pageIndex < tocRows.Count)
        {
            VisualElement selected = tocRows[pageIndex];
            toc.schedule.Execute(() => { if (selected.panel != null) toc.ScrollTo(selected); });
        }
    }

    void RefreshTocStates(AssemblyStepDef[] steps)
    {
        for (int i = 0; i < tocRows.Count; i++)
        {
            tocRows[i].EnableInClassList("guide-toc-row-selected", i == pageIndex);
            bool isStep = i >= 1 && i <= steps.Length;
            StepState state = isStep ? StateOf(steps[i - 1]) : StepState.Unknown;
            tocRows[i].EnableInClassList("guide-toc-row-done", state == StepState.Placed);
            tocBadges[i].EnableInClassList("guide-toc-badge-done", state == StepState.Placed);
            tocBadges[i].EnableInClassList("guide-toc-badge-current", state == StepState.NextUp);
        }
    }

    void RenderOverview(AssemblyGuideBook book, AssemblyStepDef[] steps)
    {
        SetHeader("OVERVIEW", RobotTitle());
        SetStatus(null, null);

        string intro = book != null && !string.IsNullOrEmpty(book.introduction)
            ? book.introduction
            : (Entry != null ? Entry.description : string.Empty);
        VisualElement introColumn = BeginImageRow(book != null ? book.coverImage : null, RobotTitle());
        AddParagraph(null, intro, introColumn);
        if (book != null) AddBullets("WHAT YOU WILL LEARN", book.learningGoals, introColumn);

        // Parts list straight from the steps asset, green when already placed.
        var chips = new VisualElement();
        chips.AddToClassList("guide-chip-row");
        for (int i = 0; i < steps.Length; i++)
        {
            var chip = new Label(steps[i].displayName);
            chip.AddToClassList("guide-chip");
            chip.EnableInClassList("guide-chip-done", StateOf(steps[i]) == StepState.Placed);
            chips.Add(chip);
        }
        AddSection("PARTS IN THIS KIT (" + steps.Length + ")", chips);

        if (book != null) AddBullets("BEFORE YOU START", book.beforeYouStart);
        AddTip("Use the contents on the left, or the arrow keys, to read the book step by step while you build.");
    }

    void RenderStep(AssemblyGuideBook book, AssemblyStepDef[] steps, int stepIndex)
    {
        AssemblyStepDef step = steps[stepIndex];
        GuidePage page = book != null ? book.FindPage(step.partId) : null;
        SetHeader("STEP " + (stepIndex + 1) + " OF " + steps.Length, step.displayName);

        switch (StateOf(step))
        {
            case StepState.Placed: SetStatus("Placed", "guide-status-done"); break;
            case StepState.NextUp: SetStatus("Build this next", "guide-status-current"); break;
            case StepState.Ready: SetStatus("Ready to place", "guide-status-current"); break;
            case StepState.Locked: SetStatus("Locked", "guide-status-locked"); break;
            default: SetStatus(null, null); break;
        }

        string[] prereqs = step.prerequisitePartIds ?? new string[0];
        string parent = prereqs.Length > 0 ? PartName(prereqs[0]) : null;

        VisualElement textColumn = BeginImageRow(page != null ? page.image : null, step.displayName);
        if (page != null && !string.IsNullOrEmpty(page.whatItIs)) AddParagraph("WHAT IT IS", page.whatItIs, textColumn);

        string how = page != null && !string.IsNullOrEmpty(page.howToAttach)
            ? page.howToAttach
            : (parent != null
                ? "Pick up the " + step.displayName + " from the Parts Bench and attach it to the " + parent + "."
                : "Pick up the " + step.displayName + " from the Parts Bench and place it on the assembly mat.");
        AddParagraph("HOW TO ATTACH", how, textColumn);

        if (page != null && !string.IsNullOrEmpty(page.whyItMatters)) AddParagraph("WHY IT MATTERS", page.whyItMatters);

        if (!string.IsNullOrEmpty(step.jointName))
        {
            AddParagraph("JOINT", "This part moves with the " + PrettyJoint(step.jointName) + " joint, from "
                + Mathf.RoundToInt(step.jointMinAngle) + " to " + Mathf.RoundToInt(step.jointMaxAngle) + " degrees.");
        }

        // Every ancestor must be placed first, nearest first. Green chips are already on the robot.
        var chips = new VisualElement();
        chips.AddToClassList("guide-chip-row");
        if (prereqs.Length == 0)
        {
            var none = new Label("Nothing - this is the first part");
            none.AddToClassList("guide-chip");
            chips.Add(none);
        }
        for (int i = 0; i < prereqs.Length; i++)
        {
            var chip = new Label(PartName(prereqs[i]));
            chip.AddToClassList("guide-chip");
            chip.EnableInClassList("guide-chip-done", IsActiveRobot && controller.IsPlaced(prereqs[i]));
            chips.Add(chip);
        }
        AddSection("BUILD THESE FIRST", chips);

        if (page != null && !string.IsNullOrEmpty(page.tip)) AddTip(page.tip);
    }

    void RenderFinal(AssemblyGuideBook book, int stepCount)
    {
        string title = book != null && !string.IsNullOrEmpty(book.finalTitle) ? book.finalTitle : "Test & Learn";
        SetHeader("FINISH", title);

        if (IsActiveRobot)
        {
            if (controller.IsComplete) SetStatus("Robot complete", "guide-status-done");
            else SetStatus((stepCount - controller.PlacedCount) + " parts to go", "guide-status-locked");
        }
        else SetStatus(null, null);

        string text = book != null && !string.IsNullOrEmpty(book.finalText)
            ? book.finalText
            : "All " + stepCount + " parts are in place. Look at your robot and name each part you added.";
        VisualElement finalColumn = BeginImageRow(book != null ? book.coverImage : null, RobotTitle());
        AddParagraph(null, text, finalColumn);
        if (book != null) AddBullets("TRY THIS", book.finalChecklist, finalColumn);
    }

    #endregion

    #region Small element helpers

    void SetHeader(string kickerText, string title)
    {
        if (kicker != null) kicker.text = kickerText;
        if (pageTitle != null) pageTitle.text = title;
    }

    void SetStatus(string text, string cssClass)
    {
        if (statusPill == null) return;
        statusPill.RemoveFromClassList("guide-status-done");
        statusPill.RemoveFromClassList("guide-status-current");
        statusPill.RemoveFromClassList("guide-status-locked");
        statusPill.EnableInClassList("hidden", string.IsNullOrEmpty(text));
        statusPill.text = text ?? string.Empty;
        if (!string.IsNullOrEmpty(cssClass)) statusPill.AddToClassList(cssClass);
    }

    // Starts a row with a picture on the left and a text column on the right and returns the column.
    // Without a picture there is no row: the returned element is the page body itself.
    VisualElement BeginImageRow(Texture2D image, string caption)
    {
        if (image == null) return body;

        var row = new VisualElement();
        row.AddToClassList("guide-image-row");

        var frame = new VisualElement();
        frame.AddToClassList("guide-image-frame");
        var picture = new VisualElement();
        picture.AddToClassList("guide-image");
        picture.style.backgroundImage = new StyleBackground(image);
        frame.Add(picture);
        var label = new Label(caption);
        label.AddToClassList("guide-image-caption");
        frame.Add(label);
        row.Add(frame);

        var column = new VisualElement();
        column.AddToClassList("guide-image-column");
        row.Add(column);

        body.Add(row);
        return column;
    }

    void AddSection(string title, VisualElement content, VisualElement parent = null)
    {
        var section = new VisualElement();
        section.AddToClassList("guide-section");
        if (!string.IsNullOrEmpty(title))
        {
            var heading = new Label(title);
            heading.AddToClassList("guide-section-title");
            section.Add(heading);
        }
        section.Add(content);
        (parent ?? body).Add(section);
    }

    void AddParagraph(string title, string text, VisualElement parent = null)
    {
        if (string.IsNullOrEmpty(text)) return;
        var label = new Label(text);
        label.AddToClassList("guide-text");
        AddSection(title, label, parent);
    }

    void AddBullets(string title, string[] items, VisualElement parent = null)
    {
        if (items == null || items.Length == 0) return;
        var list = new VisualElement();
        for (int i = 0; i < items.Length; i++)
        {
            if (string.IsNullOrEmpty(items[i])) continue;
            var bullet = new Label("•  " + items[i]);
            bullet.AddToClassList("guide-bullet");
            list.Add(bullet);
        }
        AddSection(title, list, parent);
    }

    void AddTip(string text)
    {
        var box = new VisualElement();
        box.AddToClassList("guide-tip-box");
        var icon = new VisualElement();
        icon.AddToClassList("icon");
        icon.AddToClassList("icon-lightbulb");
        box.Add(icon);
        var label = new Label(text);
        label.AddToClassList("guide-tip-text");
        box.Add(label);
        body.Add(box);
    }

    static string PrettyJoint(string jointName)
    {
        switch (jointName)
        {
            case "shoulder_pan": return "Shoulder Pan";
            case "shoulder_lift": return "Shoulder Lift";
            case "elbow_flex": return "Elbow Flex";
            case "wrist_flex": return "Wrist Flex";
            case "wrist_roll": return "Wrist Roll";
            case "gripper": return "Gripper";
            default: return jointName;
        }
    }

    #endregion
}
