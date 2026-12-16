using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using AC;


/// <summary>
/// Clock puzzle manager για Unity + Adventure Creator (New Input System).
///
/// - Η λύση διαβάζεται από AC global STRING variable ("08:05" ή "08:05:00").
///   Αν έχει δευτερόλεπτα -> 3 δείκτες, αλλιώς 2.
/// - Η αρχική ώρα έρχεται από το setting "initialTime".
/// - Το solved/unsolved state είναι AC global BOOL variable (ID). Αν γίνει true απ' έξω
///   (π.χ. load game) κλειδώνει και δείχνει τη λύση. Αν γίνει false, ξαναρχίζει από την αρχική ώρα.
/// - Οι δείκτες ζωγραφίζονται μόνοι τους (χρώματα) ή με δικά σου sprites.
///   Sprites: πρέπει να "κοιτάνε" προς τα πάνω (12:00) και το pivot να είναι στο σημείο περιστροφής.
/// - Σε επιτυχία: sound, bool = true, ActionListAsset / scene ActionList / UnityEvent.
/// - Υποστήριξη mouse ΚΑΙ touch: διαβάζονται ρητά Touchscreen.primaryTouch / Mouse, και κατά τη
///   διάρκεια ενός drag χρησιμοποιείται πάντα η ίδια πηγή (αποφεύγονται τα προσομοιωμένα mouse events).
/// - Σε κάθε πάτημα πιάνεται ΠΑΝΤΑ ο κοντινότερος δείκτης στο σημείο αφής.
/// - Κάθε ρολόι αντιδρά ΜΟΝΟ σε πατήματα μέσα στο δικό του ορθογώνιο (grab rectangle), ώστε να
///   μπορούν να υπάρχουν πολλά ρολόγια μαζί χωρίς να πιάνει το ένα τους δείκτες του άλλου.
///
/// Τοποθέτηση: άδειο GameObject (π.χ. "ClockManager") με αυτό το script.
/// Το clockCenter είναι ένα Transform στο κέντρο του καντράν (οι δείκτες γίνονται παιδιά του).
/// </summary>
public class ClockManager : MonoBehaviour
{
    public enum ColliderType { Collider2D, Collider3D }

    // ------------------------------------------------------------------ Clock
    [Header("Clock")]
    public Transform clockCenter;
    public float clockRadius = 1f;
    public Camera targetCamera;
    public string sortingLayerName = "Default";
    public int baseSortingOrder = 10;
    private bool Solved = false;

    // ------------------------------------------------------------------ Grab rectangle
    [Header("Grab rectangle")]
    public bool restrictToRect = true;
    public Vector2 grabRectCenter = Vector2.zero;
    public Vector2 grabRectSize = Vector2.zero;

    // ------------------------------------------------------------------ Time / AC variables
    [Header("Time & AC variables")]
    public string initialTime = "03:00:00";
    public int solutionStringVariableID = 0;
    public int solvedBoolVariableID = -1;
    public int toleranceSeconds = 0;

    // ------------------------------------------------------------------ Behaviour
    [Header("Behaviour")]
    public bool snapToWholeUnits = true;
    public bool hourHandSnapsToHour = true;
    public bool minuteHandMovesHour = true;
    public bool ignoreWhenOverMenu = true;
    [Range(0.05f, 0.5f)] public float grabWidthFraction = 0.14f;

    [Header("Touch")]
    [Range(0.05f, 0.8f)] public float touchGrabWidthFraction = 0.30f;
    [Range(0f, 0.5f)] public float touchGrabPadFraction = 0.12f;
    [Range(0f, 0.5f)] public float touchMinCenterFraction = 0.08f;

    public AC.GameCamera25D MustActiveCamera;

    // ------------------------------------------------------------------ Hands look
    [Header("Hour hand")]
    public Sprite hourSprite;
    public Color hourColor = new Color(0.1f, 0.1f, 0.1f, 1f);
    [Range(0.1f, 1f)] public float hourLength = 0.5f;
    [Range(0.01f, 0.3f)] public float hourWidth = 0.09f;

    [Header("Minute hand")]
    public Sprite minuteSprite;
    public Color minuteColor = new Color(0.1f, 0.1f, 0.1f, 1f);
    [Range(0.1f, 1f)] public float minuteLength = 0.8f;
    [Range(0.01f, 0.3f)] public float minuteWidth = 0.06f;

    [Header("Second hand")]
    public Sprite secondSprite;
    public Color secondColor = new Color(0.8f, 0.1f, 0.1f, 1f);
    [Range(0.1f, 1f)] public float secondLength = 0.9f;
    [Range(0.005f, 0.2f)] public float secondWidth = 0.025f;

    // ------------------------------------------------------------------ Hotspots
    [Header("Hotspots")]
    public bool createACHotspots = true;
    public ColliderType colliderType = ColliderType.Collider2D;
    [Tooltip("Label του hotspot. Κενό = χωρίς label.")]
    public string hotspotLabel = "";

    // ------------------------------------------------------------------ Sounds
    [Header("Sounds")]
    public AudioClip pickSound;
    public AudioClip rotateSound;
    public AudioClip placeSound;
    public AudioClip winSound;
    [Range(0f, 1f)] public float soundVolume = 1f;
    public float minTickInterval = 0.04f;

    // ------------------------------------------------------------------ Success
    [Header("On success")]
    public ActionListAsset onSuccessActionList;
    public ActionList onSuccessSceneActionList;
    public UnityEvent onSolved;

    // ================================================================== internals
    enum HandKind { Hour, Minute, Second }

    class Hand
    {
        public HandKind kind;
        public Transform pivot;
        public GameObject grab;
        public float length;
        public float grabHalfWidth;
        public float angle; // degrees clockwise from 12 o'clock
    }

    const float DayHalf = 43200f; // 12h in seconds
    const int GenW = 16, GenH = 128;
    const float GenPPU = 128f;                 // sprite height = 1 unit
    const float GenWidthUnits = GenW / GenPPU; // 0.125

    static Sprite generatedHandSprite;

    readonly System.Collections.Generic.List<Hand> hands = new System.Collections.Generic.List<Hand>();
    AudioSource audioSrc;

    bool initialised;
    bool ready;
    bool hasSeconds;
    string lastSolution;
    float solutionSeconds;
    float initialSeconds;
    float t; // current time in seconds, 0..43200

    Hand dragging;
    bool dragIsTouch;
    float grabOffset;
    float lastTickTime;

    // ------------------------------------------------------------------ Unity
    void Awake()
    {
        audioSrc = gameObject.AddComponent<AudioSource>();
        audioSrc.playOnAwake = false;
        audioSrc.spatialBlend = 0f;
    }

    void OnDestroy()
    {
        DestroyHands();
    }

    bool VarOver0()
    {
        if (solvedBoolVariableID < 0) return false;
        if (AC.GlobalVariables.GetIntegerValue(solvedBoolVariableID) > 0)
            return true;
        return false;
    }

    void Update()
    {
        if (clockCenter == null) return;
        PollState();
        if (!ready || VarOver0()) { dragging = null; return; }
        if (Solved)
            return;

        // Camera must be MustActiveCamera
        if (MustActiveCamera == null || KickStarter.mainCamera.attachedCamera != MustActiveCamera) return;

        if (dragging != null)
        {
            Vector2 pos;
            bool pressed;
            // Κατά τη διάρκεια του drag διαβάζουμε ΜΟΝΟ την πηγή που το ξεκίνησε
            if (ReadSource(dragIsTouch, out pos, out pressed) && pressed)
            {
                UpdateDrag(pos);
            }
            else
            {
                EndDrag();
            }
        }
        else
        {
            Vector2 pos;
            bool isTouch;
            if (PressedThisFrame(out pos, out isTouch))
            {
                TryBeginDrag(pos, isTouch);
            }
        }
    }

    // ------------------------------------------------------------------ Input sources
    static bool HasTouchscreen()
    {
        return Touchscreen.current != null;
    }

    /// <summary>Ξεκίνησε πάτημα αυτό το frame; Το touch έχει προτεραιότητα (τα προσομοιωμένα mouse events αγνοούνται).</summary>
    static bool PressedThisFrame(out Vector2 pos, out bool isTouch)
    {
        pos = Vector2.zero;
        isTouch = false;

        Touchscreen ts = Touchscreen.current;
        if (ts != null)
        {
            var touch = ts.primaryTouch;
            if (touch.press.wasPressedThisFrame)
            {
                pos = touch.position.ReadValue();
                isTouch = true;
                return true;
            }
            // Αν υπάρχει ενεργό touch αυτό το frame, αγνοούμε το mouse (πιθανό προσομοιωμένο)
            if (touch.press.isPressed) return false;
        }

        Mouse ms = Mouse.current;
        if (ms != null && ms.leftButton.wasPressedThisFrame)
        {
            pos = ms.position.ReadValue();
            isTouch = false;
            return true;
        }
        return false;
    }

    /// <summary>Διαβάζει θέση + αν είναι πατημένο, από συγκεκριμένη πηγή.</summary>
    static bool ReadSource(bool touch, out Vector2 pos, out bool pressed)
    {
        pos = Vector2.zero;
        pressed = false;

        if (touch)
        {
            Touchscreen ts = Touchscreen.current;
            if (ts == null) return false;
            var t0 = ts.primaryTouch;
            pressed = t0.press.isPressed;
            pos = t0.position.ReadValue();
            return true;
        }
        else
        {
            Mouse ms = Mouse.current;
            if (ms == null) return false;
            pressed = ms.leftButton.isPressed;
            pos = ms.position.ReadValue();
            return true;
        }
    }

    // ------------------------------------------------------------------ State / AC variables
    void PollState()
    {
        if (KickStarter.runtimeVariables == null) return; // AC δεν είναι έτοιμο ακόμα

        string sol = GlobalVariables.GetStringValue(solutionStringVariableID);
        if (!initialised || sol != lastSolution)
        {
            initialised = true;
            lastSolution = sol;
            SetupSolution(sol);
        }
        if (!ready) return;

        if (solvedBoolVariableID >= 0)
        {
            int varSolved = GlobalVariables.GetIntegerValue(solvedBoolVariableID);
            if (varSolved > 0)
            {
                bool solved = varSolved > 0;
                dragging = null;
                t = solved ? solutionSeconds : initialSeconds;
                ApplyHands();
                SetGrabsActive(!solved);
            }
        }
    }

    void SetupSolution(string sol)
    {
        DestroyHands();
        ready = false;

        if (!TryParseTime(sol, out solutionSeconds, out hasSeconds))
        {
            Debug.LogWarning("ClockManager: η global string variable (ID " + solutionStringVariableID +
                             ") δεν περιέχει έγκυρη ώρα (HH:MM ή HH:MM:SS). Τιμή: '" + sol + "'", this);
            return;
        }

        bool dummy;
        if (!TryParseTime(initialTime, out initialSeconds, out dummy))
        {
            Debug.LogWarning("ClockManager: μη έγκυρο initialTime '" + initialTime + "'", this);
            return;
        }
        if (!hasSeconds) initialSeconds = Mathf.Floor(initialSeconds / 60f) * 60f;

        if (IsTimeSolved(initialSeconds))
            Debug.LogWarning("ClockManager: η αρχική ώρα είναι ίδια με τη λύση!", this);

        BuildHands();

        bool solved = GlobalVariables.GetIntegerValue(solvedBoolVariableID) > 0;
        t = solved ? solutionSeconds : initialSeconds;
        ready = true;
        ApplyHands();
        SetGrabsActive(!solved);
    }

    static bool TryParseTime(string s, out float seconds, out bool withSeconds)
    {
        seconds = 0f;
        withSeconds = false;
        if (string.IsNullOrWhiteSpace(s)) return false;

        string[] p = s.Trim().Split(':');
        if (p.Length < 2 || p.Length > 3) return false;

        int h, m, sec = 0;
        if (!int.TryParse(p[0].Trim(), out h)) return false;
        if (!int.TryParse(p[1].Trim(), out m)) return false;
        if (p.Length == 3)
        {
            if (!int.TryParse(p[2].Trim(), out sec)) return false;
            withSeconds = true;
        }
        if (h < 0 || h > 23 || m < 0 || m > 59 || sec < 0 || sec > 59) return false;

        seconds = (h % 12) * 3600f + m * 60f + sec;
        return true;
    }

    bool IsTimeSolved(float seconds)
    {
        float tol = toleranceSeconds;
        if (!snapToWholeUnits) tol = Mathf.Max(tol, hasSeconds ? 1f : 30f);
        float d = Mathf.Abs(seconds - solutionSeconds);
        d = Mathf.Min(d, DayHalf - d);
        return d <= tol + 0.01f;
    }

    // ------------------------------------------------------------------ Building hands
    void BuildHands()
    {
        hands.Add(CreateHand(HandKind.Hour, hourSprite, hourColor, hourLength, hourWidth, 0));
        hands.Add(CreateHand(HandKind.Minute, minuteSprite, minuteColor, minuteLength, minuteWidth, 1));
        if (hasSeconds)
            hands.Add(CreateHand(HandKind.Second, secondSprite, secondColor, secondLength, secondWidth, 2));
    }

    float EffectiveGrabWidthFraction(bool touch)
    {
        return touch ? Mathf.Max(grabWidthFraction, touchGrabWidthFraction) : grabWidthFraction;
    }

    Hand CreateHand(HandKind kind, Sprite sprite, Color color, float lenFrac, float widthFrac, int order)
    {
        GameObject pivot = new GameObject("Clock_" + kind + "Hand");
        pivot.transform.SetParent(clockCenter, false);

        GameObject visual = new GameObject("Visual");
        visual.transform.SetParent(pivot.transform, false);
        SpriteRenderer sr = visual.AddComponent<SpriteRenderer>();
        sr.sortingLayerName = sortingLayerName;
        sr.sortingOrder = baseSortingOrder + order;

        float length, width;
        if (sprite != null)
        {
            sr.sprite = sprite;
            sr.color = Color.white;
            length = Mathf.Max(sprite.bounds.max.y, 0.01f);
            width = sprite.bounds.size.x;
        }
        else
        {
            sr.sprite = GetGeneratedSprite();
            sr.color = color;
            length = Mathf.Max(lenFrac * clockRadius, 0.01f);
            width = Mathf.Max(widthFrac * clockRadius, 0.001f);
            visual.transform.localScale = new Vector3(width / GenWidthUnits, length, 1f);
        }

        Hand h = new Hand();
        h.kind = kind;
        h.pivot = pivot.transform;
        h.length = length;
        // Αν υπάρχει touchscreen, το collider/hotspot είναι μεγαλύτερο (κρατάει τα κλικ από τη σκηνή)
        float frac = EffectiveGrabWidthFraction(HasTouchscreen());
        h.grabHalfWidth = Mathf.Max(width * 0.5f, frac * clockRadius * 0.5f);

        // Grab object (collider + AC Hotspot) - περιστρέφεται μαζί με τον δείκτη
        GameObject grab = new GameObject("Grab");
        grab.transform.SetParent(pivot.transform, false);
        float boxW = h.grabHalfWidth * 2f;

        // Στο touch το collider επεκτείνεται και λίγο πέρα από τα άκρα του δείκτη
        float padLen = HasTouchscreen() ? touchGrabPadFraction * clockRadius : 0f;
        float colLen = length + padLen * 2f;
        float colCenterY = length * 0.5f;

        if (colliderType == ColliderType.Collider2D)
        {
            BoxCollider2D c = grab.AddComponent<BoxCollider2D>();
            c.size = new Vector2(boxW, colLen);
            c.offset = new Vector2(0f, colCenterY);
            c.isTrigger = true;
        }
        else
        {
            BoxCollider c = grab.AddComponent<BoxCollider>();
            c.size = new Vector3(boxW, colLen, 0.1f);
            c.center = new Vector3(0f, colCenterY, 0f);
            c.isTrigger = true;
        }

        if (createACHotspots)
        {
            if (KickStarter.settingsManager != null)
            {
                int layer = LayerMask.NameToLayer(KickStarter.settingsManager.hotspotLayer);
                if (layer >= 0) grab.layer = layer;
            }
            Hotspot hs = grab.AddComponent<Hotspot>();
            // Το AC χρησιμοποιεί το όνομα του GameObject αν το label είναι κενό, γι' αυτό βάζουμε κενό διάστημα.
            hs.hotspotName = string.IsNullOrEmpty(hotspotLabel) ? " " : hotspotLabel;
            hs.interactionSource = InteractionSource.CustomScript;
            hs.provideUseInteraction = false;
        }

        h.grab = grab;
        return h;
    }

    static Sprite GetGeneratedSprite()
    {
        if (generatedHandSprite != null) return generatedHandSprite;

        Texture2D tex = new Texture2D(GenW, GenH, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;
        Color32[] px = new Color32[GenW * GenH];
        for (int y = 0; y < GenH; y++)
        {
            float k = y / (float)(GenH - 1);
            float half = Mathf.Lerp(1f, 0.3f, k) * (GenW * 0.5f); // κωνικός δείκτης
            for (int x = 0; x < GenW; x++)
            {
                float dx = Mathf.Abs(x + 0.5f - GenW * 0.5f);
                float a = Mathf.Clamp01(half - dx + 0.5f);
                px[y * GenW + x] = new Color32(255, 255, 255, (byte)(a * 255f));
            }
        }
        tex.SetPixels32(px);
        tex.Apply();

        generatedHandSprite = Sprite.Create(tex, new Rect(0, 0, GenW, GenH), new Vector2(0.5f, 0f), GenPPU);
        generatedHandSprite.name = "ClockGeneratedHand";
        return generatedHandSprite;
    }

    void DestroyHands()
    {
        for (int i = 0; i < hands.Count; i++)
            if (hands[i].pivot != null) Destroy(hands[i].pivot.gameObject);
        hands.Clear();
        dragging = null;
    }

    void SetGrabsActive(bool active)
    {
        for (int i = 0; i < hands.Count; i++)
            if (hands[i].grab != null) hands[i].grab.SetActive(active);
    }

    // ------------------------------------------------------------------ Drawing
    void ApplyHands()
    {
        float hourAngle = t / DayHalf * 360f;
        float minuteAngle = Mathf.Repeat(t, 3600f) / 3600f * 360f;
        float secondAngle = Mathf.Repeat(t, 60f) / 60f * 360f;

        for (int i = 0; i < hands.Count; i++)
        {
            Hand h = hands[i];
            switch (h.kind)
            {
                case HandKind.Hour: h.angle = hourAngle; break;
                case HandKind.Minute: h.angle = minuteAngle; break;
                default: h.angle = secondAngle; break;
            }
            h.pivot.localRotation = Quaternion.Euler(0f, 0f, -h.angle);
        }
    }

    // ------------------------------------------------------------------ Input
    bool PointerToLocal(Vector2 screenPos, out Vector2 local)
    {
        local = Vector2.zero;
        Camera cam = targetCamera;
        if (cam == null && KickStarter.CameraMain != null) cam = KickStarter.CameraMain;
        if (cam == null) cam = Camera.main;
        if (cam == null) return false;

        Ray ray = cam.ScreenPointToRay(screenPos);
        Plane plane = new Plane(clockCenter.forward, clockCenter.position);
        float enter;
        if (!plane.Raycast(ray, out enter)) return false;

        Vector3 lp = clockCenter.InverseTransformPoint(ray.GetPoint(enter));
        local = new Vector2(lp.x, lp.y);
        return true;
    }

    /// <summary>Το πραγματικό μέγεθος του ορθογωνίου (0,0 = τετράγωνο 2 x clockRadius).</summary>
    Vector2 EffectiveRectSize()
    {
        if (grabRectSize.x > 0.0001f && grabRectSize.y > 0.0001f) return grabRectSize;
        return new Vector2(clockRadius * 2f, clockRadius * 2f);
    }

    /// <summary>Είναι το σημείο (local συντεταγμένες του clockCenter) μέσα στο ορθογώνιο του ρολογιού;</summary>
    bool IsInsideGrabRect(Vector2 lp)
    {
        if (!restrictToRect) return true;
        Vector2 size = EffectiveRectSize();
        Vector2 d = lp - grabRectCenter;
        return Mathf.Abs(d.x) <= size.x * 0.5f && Mathf.Abs(d.y) <= size.y * 0.5f;
    }

    /// <summary>Απόσταση σημείου p από το ευθύγραμμο τμήμα (0,0) -> (dir * length).</summary>
    static float DistanceToHand(Vector2 p, Vector2 dir, float length)
    {
        float along = Mathf.Clamp(p.x * dir.x + p.y * dir.y, 0f, length);
        Vector2 closest = dir * along;
        return (p - closest).magnitude;
    }

    void TryBeginDrag(Vector2 screenPos, bool isTouch)
    {
        // Το IsMouseOverMenu βασίζεται στο ποντίκι, οπότε στο touch δεν το καλούμε
        if (!isTouch && ignoreWhenOverMenu && KickStarter.playerMenus != null && KickStarter.playerMenus.IsMouseOverMenu())
            return;

        Vector2 lp;
        if (!PointerToLocal(screenPos, out lp)) return;

        // Μόνο πατήματα μέσα στο δικό μας ορθογώνιο (για πολλά ρολόγια μαζί)
        if (!IsInsideGrabRect(lp)) return;

        // Πιάνουμε ΠΑΝΤΑ τον κοντινότερο δείκτη (απόσταση από το τμήμα κέντρο -> άκρη).
        // Αν δύο δείκτες είναι εξίσου κοντά (π.χ. επικαλύπτονται), κερδίζει αυτός με την κοντινότερη άκρη.
        const float eps = 0.0001f;
        Hand best = null;
        float bestSeg = float.MaxValue;
        float bestTip = float.MaxValue;

        for (int i = 0; i < hands.Count; i++)
        {
            Hand h = hands[i];
            float a = h.angle * Mathf.Deg2Rad;
            Vector2 dir = new Vector2(Mathf.Sin(a), Mathf.Cos(a));

            float seg = DistanceToHand(lp, dir, h.length);
            float tip = (lp - dir * h.length).magnitude;

            bool better = false;
            if (best == null) better = true;
            else if (seg < bestSeg - eps) better = true;
            else if (Mathf.Abs(seg - bestSeg) <= eps && tip < bestTip) better = true;

            if (better) { best = h; bestSeg = seg; bestTip = tip; }
        }
        if (best == null) return;

        dragging = best;
        dragIsTouch = isTouch;

        // Κοντά στο κέντρο η γωνία είναι ασταθής -> χωρίς offset
        float minCenter = (isTouch ? touchMinCenterFraction : 0.05f) * clockRadius;
        grabOffset = lp.magnitude < minCenter ? 0f : Mathf.DeltaAngle(PointerAngle(lp), best.angle);

        lastTickTime = Time.unscaledTime;
        Play(pickSound);
    }

    void UpdateDrag(Vector2 screenPos)
    {
        Vector2 lp;
        if (!PointerToLocal(screenPos, out lp)) return;
        float minCenter = (dragIsTouch ? touchMinCenterFraction : 0.05f) * clockRadius;
        if (lp.magnitude < minCenter) return; // πολύ κοντά στο κέντρο: ασταθής γωνία

        float target = PointerAngle(lp) + grabOffset;
        float f = Mathf.Repeat(target, 360f) / 360f;
        float before = t;
        float newT = t;

        switch (dragging.kind)
        {
            case HandKind.Minute:
                {
                    float sec = hasSeconds ? Mathf.Repeat(t, 60f) : 0f;
                    if (minuteHandMovesHour)
                    {
                        float cur = Mathf.Repeat(t, 3600f) / 3600f;
                        newT = t + FracDelta(f - cur) * 3600f;
                    }
                    else
                    {
                        newT = Mathf.Floor(t / 3600f) * 3600f + f * 3600f;
                    }
                    if (snapToWholeUnits)
                        newT = Mathf.Round((newT - sec) / 60f) * 60f + sec;
                    break;
                }
            case HandKind.Second:
                {
                    // Ο δείκτης δευτερολέπτων δεν "κουβαλάει" λεπτά
                    float s = f * 60f;
                    if (snapToWholeUnits) s = Mathf.Round(s);
                    newT = Mathf.Floor(t / 60f) * 60f + Mathf.Min(s, 59f);
                    break;
                }
            default: // Hour
                {
                    float minutePart = Mathf.Repeat(t, 3600f);
                    if (hourHandSnapsToHour)
                    {
                        float hr = Mathf.Round(f * 12f - minutePart / 3600f);
                        newT = Mathf.Repeat(hr, 12f) * 3600f + minutePart;
                    }
                    else
                    {
                        newT = f * DayHalf;
                        if (snapToWholeUnits)
                        {
                            float sec = hasSeconds ? Mathf.Repeat(t, 60f) : 0f;
                            newT = Mathf.Round((newT - sec) / 60f) * 60f + sec;
                        }
                    }
                    break;
                }
        }

        t = Mathf.Repeat(newT, DayHalf);
        ApplyHands();

        if (!Mathf.Approximately(before, t) && Time.unscaledTime - lastTickTime >= minTickInterval)
        {
            lastTickTime = Time.unscaledTime;
            Play(rotateSound);
        }
    }

    void EndDrag()
    {
        dragging = null;
        Play(placeSound);
        if (IsTimeSolved(t)) Solve();
    }

    static float PointerAngle(Vector2 lp)
    {
        return Mathf.Atan2(lp.x, lp.y) * Mathf.Rad2Deg; // 0 = 12:00, clockwise
    }

    static float FracDelta(float d)
    {
        if (d > 0.5f) d -= 1f;
        else if (d < -0.5f) d += 1f;
        return d;
    }

    // ------------------------------------------------------------------ Success
    void Solve()
    {
        t = solutionSeconds; // ακριβής λύση (χρήσιμο όταν υπάρχει ανοχή)
        ApplyHands();
        SetGrabsActive(false);

        GlobalVariables.SetIntegerValue(solvedBoolVariableID, GlobalVariables.GetIntegerValue(2) + 1); // Difficulty level
        Play(winSound);

        if (onSolved != null) onSolved.Invoke();
        if (onSuccessActionList != null) onSuccessActionList.Interact();
        if (onSuccessSceneActionList != null) onSuccessSceneActionList.Interact();
        Solved = true;
    }

    // ------------------------------------------------------------------ Public API
    /// <summary>Γυρίζει στην αρχική ώρα και ξεκλειδώνει (bool = false).</summary>
    [ContextMenu("Reset Puzzle")]
    public void ResetPuzzle()
    {
        GlobalVariables.SetIntegerValue(solvedBoolVariableID, 0);
        dragging = null;
        if (ready)
        {
            Solved = false;
            t = initialSeconds;
            ApplyHands();
            SetGrabsActive(true);
        }
    }

    // ------------------------------------------------------------------ Helpers
    void Play(AudioClip clip)
    {
        if (clip != null && audioSrc != null) audioSrc.PlayOneShot(clip, soundVolume);
    }

    void OnDrawGizmosSelected()
    {
        if (clockCenter == null) return;
        Gizmos.matrix = clockCenter.localToWorldMatrix;

        // Κύκλος καντράν
        Gizmos.color = Color.cyan;
        Vector3 prev = new Vector3(0f, clockRadius, 0f);
        for (int i = 1; i <= 48; i++)
        {
            float a = i / 48f * Mathf.PI * 2f;
            Vector3 p = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f) * clockRadius;
            Gizmos.DrawLine(prev, p);
            prev = p;
        }

        // Ορθογώνιο πιασίματος
        if (restrictToRect)
        {
            Gizmos.color = Color.yellow;
            Vector2 size = EffectiveRectSize();
            Gizmos.DrawWireCube(new Vector3(grabRectCenter.x, grabRectCenter.y, 0f), new Vector3(size.x, size.y, 0f));
        }
    }
}