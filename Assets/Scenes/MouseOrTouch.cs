// Touch only on Android / iOS devices, mouse only everywhere else (Windows, Mac, Linux, WebGL, Editor...).
// The Editor always uses the mouse, even if the build target is Android/iOS.
// To test the touch code inside the Editor, remove "&& !UNITY_EDITOR" from the next line
// (and enable "Simulate Touch Input From Mouse or Pen" in the Input System settings).
#if (UNITY_ANDROID || UNITY_IOS) && !UNITY_EDITOR
#define MOT_TOUCH
#endif

using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

/// <summary>
/// Drop-in replacement for "Mouse.current" that also works with touch screens.
///
/// Supported members (same names as Mouse, plus wasDoubleClickedThisFrame):
///   MouseOrTouch.current                      (null if the device of this platform does not exist)
///   MouseOrTouch.current.position.ReadValue() (screen position)
///   MouseOrTouch.current.delta.ReadValue()    (Vector2, pointer movement of this frame, in pixels)
///   MouseOrTouch.current.scroll.ReadValue()   (Vector2, wheel delta of this frame, platform units)
///   MouseOrTouch.current.scroll.ReadNotches() (Vector2, wheel delta of this frame, in notches)
///   MouseOrTouch.current.leftButton.wasPressedThisFrame / isPressed / wasReleasedThisFrame / wasDoubleClickedThisFrame
///   MouseOrTouch.current.rightButton.(same)
///
/// SOURCE SELECTION (compile time):
///   Android / iOS (not in the Editor) -> ONLY the touch screen is used (MOT_TOUCH is defined)
///   every other platform              -> ONLY the mouse is used
///   The code of the other source is not even compiled.
///
/// DELTA:
///   Mouse builds: Mouse.current.delta (pixels moved since the previous frame, also without pressing).
///   Touch builds: movement of the primary touch since the previous frame while the finger is down,
///                 zero while the finger is up (touch has no hover).
///
/// SCROLL (all values are the movement of THIS frame, not accumulated):
///   ReadValue()   -> in the units of the platform (mouse: Mouse.current.scroll, on Windows 120 per notch;
///                    touch: pinch converted to the same units).
///   ReadNotches() -> ReadValue() / wheelUnitsPerNotch, so one mouse wheel notch = 1.
///
/// TOUCH BUILDS ONLY:
///   RIGHT BUTTON = LONG PRESS
///     Keep the finger down, without moving more than longPressMoveTolerance pixels,
///     for longPressSeconds. Then:
///       rightButton.wasPressedThisFrame  -> true on the frame the long press is recognized
///       rightButton.isPressed            -> true from that moment until the finger is lifted
///       rightButton.wasReleasedThisFrame -> true on the frame the finger is lifted
///     The left button is pressed as soon as the finger touches the screen (as usual),
///     the long press only adds the right button on top of that.
///   SCROLL = PINCH
///     Two fingers moving apart -> positive Y (like wheel up = zoom in), closer -> negative Y.
///     pinchPixelsPerNotch pixels of finger distance change = one notch.
///     While two fingers are down, the long press is cancelled.
///
/// MOUSE BUILDS ONLY:
///   Right button and wheel are the real ones of the mouse.
///
/// DOUBLE CLICK (both, same behaviour):
///   wasDoubleClickedThisFrame is true on the frame of the SECOND press, if it comes within
///   doubleClickSeconds of the first one and within doubleClickMoveTolerance pixels of it.
///   On that frame wasPressedThisFrame is also true (the second press is still a press).
///   A third quick press starts a new sequence (it is not reported as another double click).
///
/// Settings (static, change them from any script, e.g. in Awake; they exist on all platforms,
/// the touch ones simply have no effect in mouse builds):
///   MouseOrTouch.longPressSeconds = 1f;
///   MouseOrTouch.longPressMoveTolerance = 20f;
///   MouseOrTouch.longPressAsRightButton = true;
///   MouseOrTouch.doubleClickSeconds = 0.3f;
///   MouseOrTouch.doubleClickMoveTolerance = 30f;
///   MouseOrTouch.pinchAsScroll = true;
///   MouseOrTouch.pinchPixelsPerNotch = 60f;
///   MouseOrTouch.wheelUnitsPerNotch = 120f;
/// </summary>
public sealed class MouseOrTouch
{
    // ---------------------------------------------------------------------------------------
    // Settings
    /// <summary>(touch) Time the finger must stay down to count as a right click.</summary>
    public static float longPressSeconds = 1f;

    /// <summary>(touch) Max finger movement (in pixels) allowed during the long press.</summary>
    public static float longPressMoveTolerance = 20f;

    /// <summary>(touch) If false, touch has no right button (always false).</summary>
    public static bool longPressAsRightButton = true;

    /// <summary>Max time between two presses to count as a double click.</summary>
    public static float doubleClickSeconds = 0.3f;

    /// <summary>Max distance (in pixels) between the two presses of a double click.</summary>
    public static float doubleClickMoveTolerance = 30f;

    /// <summary>(touch) If true, a two-finger pinch produces scroll Y.</summary>
    public static bool pinchAsScroll = true;

    /// <summary>(touch) Change of the distance between the two fingers (pixels) that counts as one wheel notch.</summary>
    public static float pinchPixelsPerNotch = 60f;

    /// <summary>Scroll units of one wheel notch (Windows value). Used by ReadNotches() and by the pinch conversion.</summary>
    public static float wheelUnitsPerNotch = 120f;

    // ---------------------------------------------------------------------------------------
    static readonly MouseOrTouch instance = new MouseOrTouch();

    /// <summary>True in builds where the touch screen is the input source (Android / iOS device).</summary>
    public static bool IsTouchActive
    {
        get
        {
#if MOT_TOUCH
            return true;
#else
            return false;
#endif
        }
    }

    /// <summary>Null if the input device of this platform (touch screen or mouse) does not exist.</summary>
    public static MouseOrTouch current
    {
        get
        {
#if MOT_TOUCH
            return Touchscreen.current != null ? instance : null;
#else
            return Mouse.current != null ? instance : null;
#endif
        }
    }

    // ---------------------------------------------------------------------------------------
    // Per-frame state (computed at most once per frame, the first time anything is read)
    sealed class ButtonState
    {
        public bool pressedThisFrame;
        public bool releasedThisFrame;
        public bool isPressed;
        public bool doubleClickedThisFrame;

        // double click tracking
        public bool hasLastPress;
        public float lastPressTime;
        public Vector2 lastPressPos;

        public void Reset()
        {
            pressedThisFrame = releasedThisFrame = isPressed = doubleClickedThisFrame = false;
            hasLastPress = false;
            lastPressTime = 0f;
            lastPressPos = Vector2.zero;
        }

        public void Set(bool pressed, bool released, bool down, Vector2 pos, float now)
        {
            pressedThisFrame = pressed;
            releasedThisFrame = released;
            isPressed = down;
            doubleClickedThisFrame = false;

            if (!pressed) return;

            if (hasLastPress &&
                now - lastPressTime <= doubleClickSeconds &&
                (pos - lastPressPos).magnitude <= doubleClickMoveTolerance)
            {
                doubleClickedThisFrame = true;
                hasLastPress = false; // a third press starts a new sequence
            }
            else
            {
                hasLastPress = true;
                lastPressTime = now;
                lastPressPos = pos;
            }
        }
    }

    static readonly ButtonState leftState = new ButtonState();
    static readonly ButtonState rightState = new ButtonState();

    static int lastTickFrame = -1;
    static Vector2 lastPosition;
    static Vector2 deltaValue;
    static Vector2 scrollValue;

#if MOT_TOUCH
    // long press tracking
    static bool tracking;
    static bool cancelled;
    static bool longFired;
    static float pressStartTime;
    static Vector2 pressStartPos;

    // pinch tracking
    static bool wasPinching;
    static float lastPinchDistance;
#endif

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        lastTickFrame = -1;
        lastPosition = Vector2.zero;
        deltaValue = Vector2.zero;
        scrollValue = Vector2.zero;
#if MOT_TOUCH
        tracking = cancelled = longFired = false;
        wasPinching = false;
        lastPinchDistance = 0f;
#endif
        leftState.Reset();
        rightState.Reset();
    }

    static void Tick()
    {
        int frame = Time.frameCount;
        if (frame == lastTickFrame) return;
        lastTickFrame = frame;

        float now = Time.unscaledTime;

#if MOT_TOUCH
        TickTouch(now);
#else
        TickMouse(now);
#endif
    }

    // =======================================================================================
#if MOT_TOUCH

    /// <summary>Reads the first two pressed touches. Returns how many were found (max 2).</summary>
    static int ReadTwoTouches(Touchscreen ts, out Vector2 p0, out Vector2 p1)
    {
        p0 = Vector2.zero;
        p1 = Vector2.zero;
        if (ts == null) return 0;

        var touches = ts.touches;
        int n = 0;
        for (int i = 0; i < touches.Count && n < 2; i++)
        {
            if (!touches[i].press.isPressed) continue;
            if (n == 0) p0 = touches[i].position.ReadValue();
            else p1 = touches[i].position.ReadValue();
            n++;
        }
        return n;
    }

    static void TickTouch(float now)
    {
        Touchscreen ts = Touchscreen.current;

        if (ts == null)
        {
            tracking = cancelled = longFired = false;
            wasPinching = false;
            deltaValue = Vector2.zero;
            scrollValue = Vector2.zero;
            leftState.Set(false, false, false, lastPosition, now);
            rightState.Set(false, false, false, lastPosition, now);
            return;
        }

        // ----- pinch (two fingers) -> scroll Y -----
        float pinchScroll = 0f;
        bool pinching = false;

        if (pinchAsScroll)
        {
            int n = ReadTwoTouches(ts, out Vector2 a, out Vector2 b);
            pinching = n >= 2;
            if (pinching)
            {
                float dist = (a - b).magnitude;
                if (wasPinching && pinchPixelsPerNotch > 0.01f)
                    pinchScroll = (dist - lastPinchDistance) / pinchPixelsPerNotch * wheelUnitsPerNotch;
                lastPinchDistance = dist;
            }
        }
        wasPinching = pinching;

        // ----- left = the primary touch -----
        ButtonControl press = ts.primaryTouch.press;
        bool down = press.isPressed;
        Vector2 pos = ts.primaryTouch.position.ReadValue();

        // while the finger is up keep the last known position (no jump to 0,0)
        if (down || press.wasPressedThisFrame || press.wasReleasedThisFrame) lastPosition = pos;
        else pos = lastPosition;

        // delta: only while the finger is down (touch has no hover)
        deltaValue = down ? ts.primaryTouch.delta.ReadValue() : Vector2.zero;

        leftState.Set(press.wasPressedThisFrame, press.wasReleasedThisFrame, down, lastPosition, now);

        // ----- right = long press -----
        bool lpPressed = false, lpReleased = false;

        if (down)
        {
            if (!tracking)
            {
                tracking = true;
                cancelled = false;
                longFired = false;
                pressStartTime = now;
                pressStartPos = pos;
            }
            else if (!longFired && !cancelled)
            {
                if (pinching || (pos - pressStartPos).magnitude > longPressMoveTolerance)
                {
                    cancelled = true; // second finger or finger moved: not a long press
                }
                else if (longPressAsRightButton && now - pressStartTime >= longPressSeconds)
                {
                    longFired = true;
                    lpPressed = true;
                }
            }
        }
        else if (tracking)
        {
            if (longFired) lpReleased = true;
            tracking = false;
            cancelled = false;
            longFired = false;
        }

        rightState.Set(lpPressed, lpReleased, down && longFired, lastPosition, now);

        // ----- scroll: pinch only -----
        scrollValue = new Vector2(0f, pinchScroll);
    }

#else

    static void TickMouse(float now)
    {
        Mouse m = Mouse.current;

        if (m == null)
        {
            deltaValue = Vector2.zero;
            scrollValue = Vector2.zero;
            leftState.Set(false, false, false, lastPosition, now);
            rightState.Set(false, false, false, lastPosition, now);
            return;
        }

        lastPosition = m.position.ReadValue();
        deltaValue = m.delta.ReadValue();

        leftState.Set(m.leftButton.wasPressedThisFrame, m.leftButton.wasReleasedThisFrame,
                      m.leftButton.isPressed, lastPosition, now);
        rightState.Set(m.rightButton.wasPressedThisFrame, m.rightButton.wasReleasedThisFrame,
                       m.rightButton.isPressed, lastPosition, now);

        scrollValue = m.scroll.ReadValue();
    }

#endif
    // =======================================================================================

    public readonly PositionProxy position;
    public readonly DeltaProxy delta;
    public readonly ScrollProxy scroll;
    public readonly ButtonProxy leftButton;
    public readonly ButtonProxy rightButton;

    MouseOrTouch()
    {
        position = new PositionProxy();
        delta = new DeltaProxy();
        scroll = new ScrollProxy();
        leftButton = new ButtonProxy(false);
        rightButton = new ButtonProxy(true);
    }

    // ---------------------------------------------------------------------------------------
    public sealed class PositionProxy
    {
        public Vector2 ReadValue()
        {
            Tick();
            return lastPosition;
        }
    }

    // ---------------------------------------------------------------------------------------
    public sealed class DeltaProxy
    {
        /// <summary>Pointer movement of this frame, in pixels (mouse: always; touch: only while the finger is down).</summary>
        public Vector2 ReadValue()
        {
            Tick();
            return deltaValue;
        }
    }

    // ---------------------------------------------------------------------------------------
    public sealed class ScrollProxy
    {
        /// <summary>Wheel (mouse builds) or pinch (touch builds) movement of this frame, in platform units. Positive Y = wheel up / fingers apart.</summary>
        public Vector2 ReadValue()
        {
            Tick();
            return scrollValue;
        }

        /// <summary>Same as ReadValue(), but in wheel notches (ReadValue / wheelUnitsPerNotch).</summary>
        public Vector2 ReadNotches()
        {
            Tick();
            float u = wheelUnitsPerNotch > 0.0001f ? wheelUnitsPerNotch : 120f;
            return scrollValue / u;
        }
    }

    // ---------------------------------------------------------------------------------------
    public sealed class ButtonProxy
    {
        readonly bool isRight;

        public ButtonProxy(bool isRight)
        {
            this.isRight = isRight;
        }

        ButtonState State
        {
            get
            {
                Tick();
                return isRight ? rightState : leftState;
            }
        }

        public bool wasPressedThisFrame { get { return State.pressedThisFrame; } }

        public bool wasReleasedThisFrame { get { return State.releasedThisFrame; } }

        public bool isPressed { get { return State.isPressed; } }

        /// <summary>True on the frame of the second press of a double click.</summary>
        public bool wasDoubleClickedThisFrame { get { return State.doubleClickedThisFrame; } }
    }
}