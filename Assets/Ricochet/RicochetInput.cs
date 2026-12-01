using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.EnhancedTouch;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using TouchPhase = UnityEngine.InputSystem.TouchPhase;

internal sealed class RicochetInput
{
    private const float MouseDelayAfterTouch = 0.45f;

    internal struct Sample
    {
        public Vector2 Move;
        public Vector2 Flick;
        public bool Confirm;
        public bool Retry;
    }

    private readonly InputActionMap controls;
    private readonly InputAction move;
    private readonly InputAction retry;
    private readonly RicochetBalance balance;
    private int? touchId;
    private bool mouseDragging;
    private bool buttonPress;
    private bool blocked = true;
    private float mouseQuietUntil;
    private Vector2 anchor;

    public RicochetInput(InputActionAsset asset, RicochetBalance balance)
    {
        this.balance = balance;
        controls = asset.FindActionMap("Ricochet", true).Clone();
        move = controls.FindAction("Move", true);
        retry = controls.FindAction("Retry", true);
    }

    public void Enable()
    {
        EnhancedTouchSupport.Enable();
        controls.Enable();
    }

    public void Disable()
    {
        controls.Disable();
        EnhancedTouchSupport.Disable();
        BlockUntilReleased();
    }

    public void Dispose() => controls.Dispose();

    public void BlockUntilReleased()
    {
        blocked = true;
        CancelPointer();
    }

    public Sample Read(bool playing, bool allowRetry, Rect? button, float now)
    {
        var touches = Touch.activeTouches;
        Mouse mouse = Mouse.current;
        Keyboard keyboard = Keyboard.current;
        bool touchHeld = false;
        foreach (Touch touch in touches)
        {
            if (touch.phase != TouchPhase.Ended && touch.phase != TouchPhase.Canceled)
                touchHeld = true;
        }
        if (touches.Count > 0)
            mouseQuietUntil = now + MouseDelayAfterTouch;

        if (blocked)
        {
            if (!touchHeld && (mouse == null || !mouse.leftButton.isPressed) && !KeyboardHeld(keyboard))
                blocked = false;
            return default;
        }

        Sample sample = new Sample();
        if (keyboard != null && button.HasValue)
            sample.Confirm = keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame;
        sample.Retry = allowRetry && retry.WasPressedThisFrame();

        if (touches.Count > 0 || touchId.HasValue)
        {
            mouseDragging = false;
            ReadTouch(button, ref sample);
        }
        else if (mouse != null && now >= mouseQuietUntil)
        {
            ReadMouse(mouse, button, ref sample);
        }
        else
        {
            CancelPointer();
        }

        if (playing)
        {
            Vector2 keyboardMove = move.ReadValue<Vector2>();
            if (keyboardMove != Vector2.zero)
            {
                sample.Move = keyboardMove;
                sample.Flick = Vector2.zero;
            }
        }
        return sample;
    }

    private bool KeyboardHeld(Keyboard keyboard)
    {
        if (keyboard == null)
            return false;
        foreach (InputControl control in move.controls)
        {
            if (control is ButtonControl button && button.isPressed)
                return true;
        }
        return keyboard.rKey.isPressed || keyboard.enterKey.isPressed || keyboard.numpadEnterKey.isPressed;
    }

    private void ReadTouch(Rect? button, ref Sample sample)
    {
        foreach (Touch touch in Touch.activeTouches)
        {
            if (!touchId.HasValue && touch.phase == TouchPhase.Began)
            {
                touchId = touch.touchId;
                BeginPointer(touch.startScreenPosition, button);
            }
            if (touchId != touch.touchId)
                continue;

            if (touch.phase == TouchPhase.Canceled)
                CancelPointer();
            else
                UpdatePointer(touch.screenPosition, button, touch.phase == TouchPhase.Ended, true,
                    (float)(touch.time - touch.startTime), ref sample);
            return;
        }
        CancelPointer();
    }

    private void ReadMouse(Mouse mouse, Rect? button, ref Sample sample)
    {
        Vector2 position = mouse.position.ReadValue();
        if (mouse.leftButton.wasPressedThisFrame)
        {
            mouseDragging = true;
            BeginPointer(position, button);
        }
        if (!mouseDragging)
            return;
        if (!mouse.leftButton.isPressed && !mouse.leftButton.wasReleasedThisFrame)
        {
            CancelPointer();
            return;
        }
        UpdatePointer(position, button, mouse.leftButton.wasReleasedThisFrame, false, 0f, ref sample);
    }

    private void BeginPointer(Vector2 position, Rect? button)
    {
        anchor = position;
        buttonPress = button.HasValue && button.Value.Contains(position);
    }

    private void UpdatePointer(Vector2 position, Rect? button, bool released, bool canFlick, float duration, ref Sample sample)
    {
        Vector2 offset = position - anchor;
        float distance = offset.magnitude / Mathf.Max(1, Mathf.Min(Screen.width, Screen.height));
        if (button.HasValue)
        {
            if (released && buttonPress && distance < 0.08f && button.Value.Contains(position))
                sample.Confirm = true;
        }
        else if (released)
        {
            if (canFlick && duration <= balance.flickDuration && distance >= balance.flickTravel)
                sample.Flick = offset.normalized;
        }
        else if (distance >= balance.dragDeadZone)
        {
            sample.Move = offset.normalized;
        }
        if (released)
            CancelPointer();
    }

    private void CancelPointer()
    {
        touchId = null;
        mouseDragging = false;
        buttonPress = false;
    }
}
