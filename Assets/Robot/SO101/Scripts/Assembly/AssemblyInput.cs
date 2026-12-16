using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

// Thin input adapter so the assembly code never talks to a specific input API. The project is set to
// Active Input Handling = Input System Package, so the new Input System branch is the one in use, and it
// works in a browser through the WebGL backend. The legacy branch exists only so the code still compiles
// if someone switches the project setting back.
public interface IInputBackend
{
    bool Available { get; }
    Vector2 Pointer { get; }
    Vector2 PointerDelta { get; }
    float Scroll { get; }
    bool PrimaryPressed { get; }
    bool PrimaryHeld { get; }
    bool PrimaryReleased { get; }
    bool SecondaryHeld { get; }
    bool MiddleHeld { get; }
    int RotateSteps { get; }
    Vector2 Move { get; }
    bool Run { get; }
    bool ToggleCursorPressed { get; }
    bool InteractPressed { get; }
    bool UndoPressed { get; }
    bool FocusPartsPressed { get; }
    bool FocusAssemblyPressed { get; }
    bool PausePressed { get; }
    bool BlueprintPressed { get; }
    bool HintPressed { get; }
    bool GuidePressed { get; }
    bool PagePrevPressed { get; }
    bool PageNextPressed { get; }
    bool SubmitPressed { get; }
    bool JumpPressed { get; }
    bool CrouchPressed { get; }
    // -1 for minus, +1 for plus (= / numpad +), this frame.
    int SpeedSteps { get; }
    bool ResetPressed { get; }
    bool FullscreenPressed { get; }
}

#if ENABLE_INPUT_SYSTEM

public class DefaultInputBackend : IInputBackend
{
    public bool Available { get { return Mouse.current != null || Keyboard.current != null; } }

    public Vector2 Pointer
    {
        get { return Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero; }
    }

    public Vector2 PointerDelta
    {
        get { return Mouse.current != null ? Mouse.current.delta.ReadValue() : Vector2.zero; }
    }

    public float Scroll
    {
        get { return Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f; }
    }

    public bool PrimaryPressed
    {
        get { return Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame; }
    }

    public bool PrimaryHeld
    {
        get { return Mouse.current != null && Mouse.current.leftButton.isPressed; }
    }

    public bool PrimaryReleased
    {
        get { return Mouse.current != null && Mouse.current.leftButton.wasReleasedThisFrame; }
    }

    public bool SecondaryHeld
    {
        get { return Mouse.current != null && Mouse.current.rightButton.isPressed; }
    }

    public bool MiddleHeld
    {
        get { return Mouse.current != null && Mouse.current.middleButton.isPressed; }
    }

    public int RotateSteps
    {
        get
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return 0;
            int steps = 0;
            if (keyboard.qKey.wasPressedThisFrame) steps -= 1;
            if (keyboard.eKey.wasPressedThisFrame) steps += 1;
            return steps;
        }
    }

    public Vector2 Move
    {
        get
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return Vector2.zero;
            float x = (keyboard.dKey.isPressed ? 1f : 0f) - (keyboard.aKey.isPressed ? 1f : 0f);
            float y = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
            var move = new Vector2(x, y);
            return move.sqrMagnitude > 1f ? move.normalized : move;
        }
    }

    public bool Run
    {
        get
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return false;
            return keyboard.leftShiftKey.isPressed || keyboard.rightShiftKey.isPressed;
        }
    }

    public bool ToggleCursorPressed
    {
        get { return Keyboard.current != null && Keyboard.current.tabKey.wasPressedThisFrame; }
    }

    public bool InteractPressed
    {
        get { return Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame; }
    }

    public bool UndoPressed
    {
        get
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || !keyboard.zKey.wasPressedThisFrame) return false;
            return keyboard.ctrlKey.isPressed || keyboard.leftCtrlKey.isPressed;
        }
    }

    public bool FocusPartsPressed
    {
        get { return Keyboard.current != null && Keyboard.current.digit1Key.wasPressedThisFrame; }
    }

    public bool FocusAssemblyPressed
    {
        get { return Keyboard.current != null && Keyboard.current.digit2Key.wasPressedThisFrame; }
    }

    public bool PausePressed
    {
        get { return Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame; }
    }

    public bool BlueprintPressed
    {
        get { return Keyboard.current != null && Keyboard.current.bKey.wasPressedThisFrame; }
    }

    public bool HintPressed
    {
        get { return Keyboard.current != null && Keyboard.current.hKey.wasPressedThisFrame; }
    }

    public bool GuidePressed
    {
        get { return Keyboard.current != null && Keyboard.current.gKey.wasPressedThisFrame; }
    }

    public bool PagePrevPressed
    {
        get { return Keyboard.current != null && (Keyboard.current.leftArrowKey.wasPressedThisFrame || Keyboard.current.pageUpKey.wasPressedThisFrame); }
    }

    public bool PageNextPressed
    {
        get { return Keyboard.current != null && (Keyboard.current.rightArrowKey.wasPressedThisFrame || Keyboard.current.pageDownKey.wasPressedThisFrame); }
    }

    public bool SubmitPressed
    {
        get
        {            Keyboard kb = Keyboard.current;
            return kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame);
        }
    }

    public bool JumpPressed
    {
        get { return Keyboard.current != null && Keyboard.current.spaceKey.wasPressedThisFrame; }
    }

    public bool CrouchPressed
    {
        get { return Keyboard.current != null && Keyboard.current.cKey.wasPressedThisFrame; }
    }

    public int SpeedSteps
    {
        get
        {
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null) return 0;
            int steps = 0;
            if (keyboard.minusKey.wasPressedThisFrame || keyboard.numpadMinusKey.wasPressedThisFrame) steps -= 1;
            if (keyboard.equalsKey.wasPressedThisFrame || keyboard.numpadPlusKey.wasPressedThisFrame) steps += 1;
            return steps;
        }
    }

    public bool ResetPressed
    {
        get { return Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame; }
    }

    public bool FullscreenPressed
    {
        get { return Keyboard.current != null && Keyboard.current.f11Key.wasPressedThisFrame; }
    }
}

#elif ENABLE_LEGACY_INPUT_MANAGER

public class DefaultInputBackend : IInputBackend
{
    public bool Available { get { return true; } }
    public Vector2 Pointer { get { return Input.mousePosition; } }
    public Vector2 PointerDelta { get { return new Vector2(Input.GetAxis("Mouse X"), Input.GetAxis("Mouse Y")) * 10f; } }
    public float Scroll { get { return Input.mouseScrollDelta.y * 20f; } }
    public bool PrimaryPressed { get { return Input.GetMouseButtonDown(0); } }
    public bool PrimaryHeld { get { return Input.GetMouseButton(0); } }
    public bool PrimaryReleased { get { return Input.GetMouseButtonUp(0); } }
    public bool SecondaryHeld { get { return Input.GetMouseButton(1); } }
    public bool MiddleHeld { get { return Input.GetMouseButton(2); } }

    public int RotateSteps
    {
        get
        {
            int steps = 0;
            if (Input.GetKeyDown(KeyCode.Q)) steps -= 1;
            if (Input.GetKeyDown(KeyCode.E)) steps += 1;
            return steps;
        }
    }

    public Vector2 Move { get { return new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical")); } }
    public bool Run { get { return Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift); } }
    public bool ToggleCursorPressed { get { return Input.GetKeyDown(KeyCode.Tab); } }
    public bool InteractPressed { get { return Input.GetKeyDown(KeyCode.F); } }

    public bool UndoPressed
    {
        get { return (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) && Input.GetKeyDown(KeyCode.Z); }
    }

    public bool FocusPartsPressed { get { return Input.GetKeyDown(KeyCode.Alpha1); } }
    public bool FocusAssemblyPressed { get { return Input.GetKeyDown(KeyCode.Alpha2); } }
    public bool PausePressed { get { return Input.GetKeyDown(KeyCode.Escape); } }
    public bool BlueprintPressed { get { return Input.GetKeyDown(KeyCode.B); } }
    public bool HintPressed { get { return Input.GetKeyDown(KeyCode.H); } }
    public bool GuidePressed { get { return Input.GetKeyDown(KeyCode.G); } }
    public bool PagePrevPressed { get { return Input.GetKeyDown(KeyCode.LeftArrow) || Input.GetKeyDown(KeyCode.PageUp); } }
    public bool PageNextPressed { get { return Input.GetKeyDown(KeyCode.RightArrow) || Input.GetKeyDown(KeyCode.PageDown); } }
    public bool SubmitPressed { get { return Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.Space); } }
    public bool JumpPressed { get { return Input.GetKeyDown(KeyCode.Space); } }
    public bool CrouchPressed { get { return Input.GetKeyDown(KeyCode.C); } }

    public int SpeedSteps
    {
        get
        {
            int steps = 0;
            if (Input.GetKeyDown(KeyCode.Minus) || Input.GetKeyDown(KeyCode.KeypadMinus)) steps -= 1;
            if (Input.GetKeyDown(KeyCode.Equals) || Input.GetKeyDown(KeyCode.KeypadPlus)) steps += 1;
            return steps;
        }
    }

    public bool ResetPressed { get { return Input.GetKeyDown(KeyCode.R); } }
    public bool FullscreenPressed { get { return Input.GetKeyDown(KeyCode.F11); } }
}

#else

// No input backend at all: everything reports idle so the scene still runs.
public class DefaultInputBackend : IInputBackend
{
    public bool Available { get { return false; } }
    public Vector2 Pointer { get { return Vector2.zero; } }
    public Vector2 PointerDelta { get { return Vector2.zero; } }
    public float Scroll { get { return 0f; } }
    public bool PrimaryPressed { get { return false; } }
    public bool PrimaryHeld { get { return false; } }
    public bool PrimaryReleased { get { return false; } }
    public bool SecondaryHeld { get { return false; } }
    public bool MiddleHeld { get { return false; } }
    public int RotateSteps { get { return 0; } }
    public Vector2 Move { get { return Vector2.zero; } }
    public bool Run { get { return false; } }
    public bool ToggleCursorPressed { get { return false; } }
    public bool InteractPressed { get { return false; } }
    public bool UndoPressed { get { return false; } }
    public bool FocusPartsPressed { get { return false; } }
    public bool FocusAssemblyPressed { get { return false; } }
    public bool PausePressed { get { return false; } }
    public bool BlueprintPressed { get { return false; } }
    public bool HintPressed { get { return false; } }
    public bool GuidePressed { get { return false; } }
    public bool PagePrevPressed { get { return false; } }
    public bool PageNextPressed { get { return false; } }
    public bool SubmitPressed { get { return false; } }
    public bool JumpPressed { get { return false; } }
    public bool CrouchPressed { get { return false; } }
    public int SpeedSteps { get { return 0; } }
    public bool ResetPressed { get { return false; } }
    public bool FullscreenPressed { get { return false; } }
}

#endif
