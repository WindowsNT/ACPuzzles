using AC;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// SwapManager
/// X slots (hotspots). Each slot holds zero or one object (sprite).
/// The player drags & drops an object onto ANY EMPTY slot.
/// (Dropping onto an occupied slot is not allowed: the object returns to where it came from.
///  So the more empty slots there are, the easier the puzzle is.)
///
/// Solution string (AC global string variable), 1-based slot numbers, format "from-to,from-to,...":
///   "2-1,3-2,1-3"  =>  the object that STARTS in slot 2 must END in slot 1,
///                      the object that starts in slot 3 must end in slot 2,
///                      the object that starts in slot 1 must end in slot 3.
/// Slots that do not appear in any "from" start empty.
///
/// Slots can be:
///   a) your own AC Hotspots (fill the 'hotspots' list, in order: first = slot 1), or
///   b) created automatically by the script in a grid inside a spawn rectangle (leave 'hotspots' empty).
///
/// On win: sound + integer global variable set + optional ActionList.
/// </summary>
public class SwapManager : MonoBehaviour
{
    [Serializable]
    public class HotspotRestriction
    {
        public Hotspot ForWhat = null;
        public List<Hotspot> NotAllowed = new List<Hotspot>();
    }


    // ------------------------------------------------------------------ Variables
    public AC.GameCamera25D MustActiveCamera;
    [Header("Solution / variables (AC global variables)")]
    [Tooltip("ID of the global STRING variable that contains the solution, e.g. 2-1,3-2,1-3")]
    public int solutionVarID = 0;

    [Tooltip("ID of the global INTEGER variable that is set when the puzzle is solved (-1 = none)")]
    public int solvedVarID = -1;
    [Tooltip("If the puzzle is solved and the integer variable is set back to 'unsolvedValue' (e.g. by an ActionList), the puzzle is rebuilt and can be played again")]
    public bool rebuildWhenSolvedVarCleared = true;

    [Header("On win")]
    public AudioClip winSound;
    [Tooltip("Optional AC ActionList that is run on win")]
    public ActionList onSolvedActionList;

    [Header("Other sounds (optional)")]
    public AudioClip pickSound;
    public AudioClip dropSound;
    public AudioClip invalidDropSound;
    [Range(0f, 1f)] public float volume = 1f;
    public int ShuffleBackwardMoves = 0;

    // ------------------------------------------------------------------ Slots
    [Header("Slots: option A - your own AC hotspots (slot 1 = first in the list)")]
    public List<Hotspot> hotspots = new List<Hotspot>();
    public List<HotspotRestriction> hotspotRestrictions = new List<HotspotRestriction>();

    [Header("Slots: option B - created by the script (used only when 'hotspots' is empty)")]
    [Min(1)] public int slotCount = 6;
    [Tooltip("Spawn rectangle. If empty, this object's transform is used")]
    public Transform spawnArea;
    [Tooltip("Size of the spawn rectangle, in local units of the spawn area")]
    public Vector2 areaSize = new Vector2(6f, 3f);
    [Tooltip("Number of columns of the grid (0 = all slots in one row)")]
    public int columns = 0;
    public bool showSlots = true;
    [Tooltip("Optional sprite for the slot background (if empty a plain square is used)")]
    public Sprite slotSprite;
    public Color slotColor = new Color(1f, 1f, 1f, 0.25f);
    [Range(0.1f, 1f)] public float slotFill = 0.9f;

    // ------------------------------------------------------------------ Objects
    [Header("Objects")]
    [Tooltip("Sprite of each object, in the order of the pairs of the solution string. If fewer sprites than objects, they are reused")]
    public List<Sprite> objectSprites = new List<Sprite>();
    [Tooltip("Scale the sprite so it fits inside the slot")]
    public bool autoFit = true;
    [Range(0.1f, 1f)] public float fitFill = 0.85f;
    [Tooltip("Used when autoFit is off")]
    public float objectScale = 1f;
    [Tooltip("Offset of the objects along the slot's forward axis (negative = towards the camera)")]
    public float objectZOffset = -0.05f;
    public string sortingLayerName = "";
    public int baseSortingOrder = 10;
    [Tooltip("Duration of the snap / return animation")]
    public float moveTime = 0.15f;

    // ------------------------------------------------------------------ Misc
    [Header("Misc")]
    [Tooltip("Camera used for picking. Empty = Camera.main")]
    public Camera cam;
    [Tooltip("If set, the puzzle works only while this camera is active (useful with AC's multiple cameras)")]
    public Camera requiredCamera;

    // ------------------------------------------------------------------ Internals
    class Slot
    {
        public Transform t;
        public Collider c3;
        public Collider2D c2;
        public Vector2 worldSize = Vector2.one;
        public int occupant = -1;   // index in pieces, -1 = empty
    }

    class Piece
    {
        public Transform t;
        public SpriteRenderer sr;
        public int slot;
        public int target;
        public bool moving;
    }

    readonly List<Slot> slots = new List<Slot>();
    readonly List<Piece> pieces = new List<Piece>();
    bool slotsBuilt;
    AudioSource audioSource;
    Sprite fallbackSquare;

    // drag state
    Piece dragging;
    int dragOrigin = -1;
    Plane dragPlane;
    Vector3 dragOffset;

    // ------------------------------------------------------------------ Unity
    void Awake()
    {
        audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
    }

    void Start()
    {
        ResetPuzzle();
    }

    void Update()
    {
        if (MustActiveCamera == null || KickStarter.mainCamera.attachedCamera != MustActiveCamera) return;
        if (requiredCamera != null && !requiredCamera.isActiveAndEnabled)
        {
            if (dragging != null) CancelDrag();
            return;
        }

        CheckExternalReset();
        if (solvedVarID > 0)
        {
            if (AC.GlobalVariables.GetIntegerValue(solvedVarID) > 0) return;
        }
        MouseOrTouch  mouse = MouseOrTouch.current;
        if (mouse == null) return;
        if (cam == null) cam = Camera.main;
        if (cam == null) return;

        Ray ray = cam.ScreenPointToRay(mouse.position.ReadValue());

        if (dragging == null)
        {
            if (mouse.leftButton.wasPressedThisFrame) TryBeginDrag(ray);
        }
        else
        {
            if (mouse.leftButton.isPressed) FollowPointer(ray);
            if (mouse.leftButton.wasReleasedThisFrame) EndDrag(ray);
        }
    }


    /// <summary>True if the player may move an object from slot 'from' to slot 'to' (respects hotspotRestrictions).</summary>
    bool IsMoveAllowed(int from, int to)
    {
        if (from < 0 || to < 0) return false;
        if (from >= hotspotRestrictions.Count || to >= hotspots.Count) return true;

        HotspotRestriction restriction = hotspotRestrictions[from];
        if (restriction == null || restriction.ForWhat == null || restriction.NotAllowed == null) return true;

        return !restriction.NotAllowed.Exists(h => h == hotspots[to]);
    }

    private void ShuffleBackwards()
    {
        // 1. Put gems into their "correct" (target) slots
        // 2. Shuffle them backwards by making random moves that the player could undo
        //    (a reverse move X -> Y is valid only if the forward move Y -> X is allowed)
        foreach (Slot s in slots) s.occupant = -1;

        for (int i = 0; i < pieces.Count; i++)
        {
            pieces[i].slot = pieces[i].target;
            slots[pieces[i].slot].occupant = i;
        }

        System.Random rand = new System.Random();
        List<KeyValuePair<int, int>> validMoves = new List<KeyValuePair<int, int>>();

        for (int i = 0; i < ShuffleBackwardMoves; i++)
        {
            // collect every (fromSlot, toSlot) pair that is valid
            validMoves.Clear();
            for (int from = 0; from < slots.Count; from++)
            {
                if (slots[from].occupant < 0) continue;
                for (int to = 0; to < slots.Count; to++)
                {
                    if (slots[to].occupant >= 0) continue;
                    if (!IsMoveAllowed(to, from)) continue; // the player must be able to move it back
                    validMoves.Add(new KeyValuePair<int, int>(from, to));
                }
            }
            if (validMoves.Count == 0) break; // nothing can move

            KeyValuePair<int, int> move = validMoves[rand.Next(validMoves.Count)];
            int pieceIndex = slots[move.Key].occupant;
            slots[move.Key].occupant = -1;
            slots[move.Value].occupant = pieceIndex;
            pieces[pieceIndex].slot = move.Value;
        }

        // 3. Move the visuals to the final (shuffled) slots
        foreach (Piece p in pieces)
        {
            ApplyScale(p, slots[p.slot]);
            p.t.rotation = slots[p.slot].t.rotation;
            p.t.position = SlotPos(p.slot);
        }
    }


    // ------------------------------------------------------------------ Public API
    /// <summary>Rebuilds the puzzle from the solution variable and sets the integer variable to 'unsolvedValue'.</summary>
    [ContextMenu("Reset puzzle")]
    public void ResetPuzzle()
    {
        if (AC.GlobalVariables.GetIntegerValue(solvedVarID) > 0)
            return;

        int difficulty = AC.GlobalVariables.GetIntegerValue(2);
        if (ShuffleBackwardMoves == 0)
        {
            if (difficulty == 0) ShuffleBackwardMoves = 5;
            else if (difficulty == 1) ShuffleBackwardMoves = 10;
            else if (difficulty == 2) ShuffleBackwardMoves = 15;
        }


        StopAllCoroutines();
        dragging = null;
        dragOrigin = -1;
        AC.GlobalVariables.SetIntegerValue(solvedVarID, 0);

        if (!slotsBuilt)
        {
            if (!BuildSlots()) return;
            slotsBuilt = true;
        }

        foreach (Piece p in pieces)
        {
            if (p.t != null) Destroy(p.t.gameObject);
        }
        pieces.Clear();
        foreach (Slot s in slots) s.occupant = -1;

        SetSolvedVar(0);

        List<int[]> pairs;
        if (!ParseSolution(GetSolutionString(), out pairs)) return;

        for (int i = 0; i < pairs.Count; i++)
        {
            int from = pairs[i][0];
            int to = pairs[i][1];

            Piece p = new Piece();
            p.slot = from;
            p.target = to;

            GameObject go = new GameObject("Object_" + (i + 1));
            go.transform.SetParent(transform, false);
            p.t = go.transform;

            p.sr = go.AddComponent<SpriteRenderer>();
            if (objectSprites != null && objectSprites.Count > 0 && objectSprites[i % objectSprites.Count] != null)
            {
                p.sr.sprite = objectSprites[i % objectSprites.Count];
            }
            else
            {
                p.sr.sprite = GetFallbackSquare();
                p.sr.color = Color.HSVToRGB((i * 0.17f) % 1f, 0.6f, 1f);
            }
            if (!string.IsNullOrEmpty(sortingLayerName)) p.sr.sortingLayerName = sortingLayerName;
            p.sr.sortingOrder = baseSortingOrder;

            ApplyScale(p, slots[from]);
            p.t.rotation = slots[from].t.rotation;
            p.t.position = SlotPos(from);

            slots[from].occupant = pieces.Count;
            pieces.Add(p);
        }

        ShuffleBackwards();

    }

    // ------------------------------------------------------------------ Setup
    bool BuildSlots()
    {
        slots.Clear();

        // Option A: user hotspots
        if (hotspots != null && hotspots.Count > 0)
        {
            for (int i = 0; i < hotspots.Count; i++)
            {
                if (hotspots[i] == null)
                {
                    Debug.LogWarning("SwapManager: hotspot #" + (i + 1) + " in the list is empty.", this);
                    slots.Clear();
                    return false;
                }

                Slot s = new Slot();
                s.t = hotspots[i].transform;
                s.c3 = hotspots[i].GetComponent<Collider>();
                s.c2 = hotspots[i].GetComponent<Collider2D>();
                if (s.c3 == null && s.c2 == null)
                {
                    s.c3 = hotspots[i].GetComponentInChildren<Collider>();
                    if (s.c3 == null) s.c2 = hotspots[i].GetComponentInChildren<Collider2D>();
                }

                if (s.c3 != null) s.worldSize = new Vector2(s.c3.bounds.size.x, s.c3.bounds.size.y);
                else if (s.c2 != null) s.worldSize = new Vector2(s.c2.bounds.size.x, s.c2.bounds.size.y);

                if (s.c3 == null && s.c2 == null)
                {
                    Debug.LogWarning("SwapManager: hotspot '" + hotspots[i].name + "' has no collider, it cannot be picked.", this);
                }
                slots.Add(s);
            }
            return true;
        }

        // Option B: automatic grid
        int n = Mathf.Max(1, slotCount);
        int cols = columns > 0 ? Mathf.Min(columns, n) : n;
        int rows = Mathf.CeilToInt(n / (float)cols);
        Transform root = spawnArea != null ? spawnArea : transform;
        Vector2 cell = new Vector2(areaSize.x / cols, areaSize.y / rows);
        Vector3 rootScale = root.lossyScale;

        for (int i = 0; i < n; i++)
        {
            int r = i / cols;
            int c = i % cols;

            GameObject go = new GameObject("Slot_" + (i + 1));
            go.transform.SetParent(root, false);
            go.transform.localPosition = new Vector3(
                (c + 0.5f) * cell.x - areaSize.x * 0.5f,
                areaSize.y * 0.5f - (r + 0.5f) * cell.y,
                0f);

            Vector2 inner = cell * slotFill;

            BoxCollider bc = go.AddComponent<BoxCollider>();
            bc.size = new Vector3(inner.x, inner.y, 0.1f);

            if (showSlots)
            {
                SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
                sr.sprite = slotSprite != null ? slotSprite : GetFallbackSquare();
                sr.color = slotColor;
                if (!string.IsNullOrEmpty(sortingLayerName)) sr.sortingLayerName = sortingLayerName;
                sr.sortingOrder = baseSortingOrder - 1;

                Vector3 sz = sr.sprite.bounds.size;
                float k = Mathf.Min(inner.x / Mathf.Max(0.0001f, sz.x), inner.y / Mathf.Max(0.0001f, sz.y));
                go.transform.localScale = new Vector3(k, k, 1f);
                // the collider must stay at the cell size, not scaled by k
                bc.size = new Vector3(inner.x / k, inner.y / k, 0.1f);
            }

            Slot s = new Slot();
            s.t = go.transform;
            s.c3 = bc;
            s.worldSize = new Vector2(inner.x * Mathf.Abs(rootScale.x), inner.y * Mathf.Abs(rootScale.y));
            slots.Add(s);
        }
        return true;
    }

    bool ParseSolution(string text, out List<int[]> pairs)
    {
        pairs = new List<int[]>();
        if (string.IsNullOrWhiteSpace(text))
        {
            Debug.LogWarning("SwapManager: the solution string variable (ID " + solutionVarID + ") is empty.", this);
            return false;
        }

        HashSet<int> froms = new HashSet<int>();
        HashSet<int> tos = new HashSet<int>();
        string[] tokens = text.Split(',');

        foreach (string raw in tokens)
        {
            string tok = raw.Trim();
            if (tok.Length == 0) continue;

            string[] parts = tok.Split('-');
            int a, b;
            if (parts.Length != 2 || !int.TryParse(parts[0].Trim(), out a) || !int.TryParse(parts[1].Trim(), out b))
            {
                Debug.LogError("SwapManager: cannot parse '" + tok + "' in the solution string. Expected format: 2-1,3-2,1-3", this);
                return false;
            }

            if (a < 1 || a > slots.Count || b < 1 || b > slots.Count)
            {
                Debug.LogError("SwapManager: '" + tok + "' refers to a slot outside 1.." + slots.Count + ".", this);
                return false;
            }

            if (!froms.Add(a - 1))
            {
                Debug.LogError("SwapManager: slot " + a + " appears twice as a start slot.", this);
                return false;
            }
            if (!tos.Add(b - 1))
            {
                Debug.LogError("SwapManager: slot " + b + " appears twice as a target slot.", this);
                return false;
            }

            pairs.Add(new int[] { a - 1, b - 1 });
        }

        if (pairs.Count == 0)
        {
            Debug.LogError("SwapManager: the solution string contains no pairs.", this);
            return false;
        }
        return true;
    }

    // ------------------------------------------------------------------ Input / drag & drop
    void TryBeginDrag(Ray ray)
    {
        int s = SlotAt(ray);
        if (s < 0) return;

        int occ = slots[s].occupant;
        if (occ < 0) return;

        Piece p = pieces[occ];
        if (p.moving) return;

        dragging = p;
        dragOrigin = s;
        p.sr.sortingOrder = baseSortingOrder + 100;

        Transform st = slots[s].t;
        dragPlane = new Plane(st.forward, SlotPos(s));

        float d;
        if (dragPlane.Raycast(ray, out d)) dragOffset = p.t.position - ray.GetPoint(d);
        else dragOffset = Vector3.zero;

        Play(pickSound);
    }

    void FollowPointer(Ray ray)
    {
        float d;
        if (dragPlane.Raycast(ray, out d))
        {
            dragging.t.position = ray.GetPoint(d) + dragOffset;
        }
    }

    void EndDrag(Ray ray)
    {
        Piece p = dragging;
        int origin = dragOrigin;
        dragging = null;
        dragOrigin = -1;

        int target = SlotAt(ray);

        if (target >= 0 && !IsMoveAllowed(origin, target))
        {
            target = -1; // invalid drop
        }

        if (target >= 0 && target != origin && slots[target].occupant < 0)
        {
            // valid move
            int idx = slots[origin].occupant;
            slots[origin].occupant = -1;
            slots[target].occupant = idx;
            p.slot = target;

            Play(dropSound);
            StartCoroutine(MoveTo(p, SlotPos(target), true));
        }
        else
        {
            if (target >= 0 && target != origin) Play(invalidDropSound);
            StartCoroutine(MoveTo(p, SlotPos(origin), false));
        }
    }

    void CancelDrag()
    {
        if (dragging == null) return;
        Piece p = dragging;
        int origin = dragOrigin;
        dragging = null;
        dragOrigin = -1;
        StartCoroutine(MoveTo(p, SlotPos(origin), false));
    }

    IEnumerator MoveTo(Piece p, Vector3 to, bool checkWin)
    {
        p.moving = true;
        Vector3 from = p.t.position;
        float t = 0f;
        while (t < moveTime)
        {
            t += Time.deltaTime;
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t / moveTime));
            p.t.position = Vector3.Lerp(from, to, k);
            yield return null;
        }
        p.t.position = to;
        p.sr.sortingOrder = baseSortingOrder;
        p.moving = false;

        if (checkWin) CheckWin();
    }

    // ------------------------------------------------------------------ Picking
    int SlotAt(Ray ray)
    {
        int best = -1;
        float bestDist = float.MaxValue;

        for (int i = 0; i < slots.Count; i++)
        {
            Slot s = slots[i];
            if (s.t == null) continue;

            if (s.c3 != null)
            {
                RaycastHit hit;
                if (s.c3.Raycast(ray, out hit, 10000f) && hit.distance < bestDist)
                {
                    bestDist = hit.distance;
                    best = i;
                }
            }
            else if (s.c2 != null)
            {
                Plane pl = new Plane(s.t.forward, s.t.position);
                float d;
                if (pl.Raycast(ray, out d))
                {
                    Vector3 pt = ray.GetPoint(d);
                    if (s.c2.OverlapPoint(new Vector2(pt.x, pt.y)) && d < bestDist)
                    {
                        bestDist = d;
                        best = i;
                    }
                }
            }
        }
        return best;
    }

    // ------------------------------------------------------------------ Win
    void CheckWin()
    {
        if (AC.GlobalVariables.GetIntegerValue(solvedVarID) > 0) return;
        foreach (Piece p in pieces)
        {
            if (p.slot != p.target) return;
        }
        Solve();
    }

    void Solve()
    {
        SetSolvedVar(AC.GlobalVariables.GetIntegerValue(2) + 1); // Difficulty Level
        Play(winSound);
        if (onSolvedActionList != null) onSolvedActionList.Interact();
    }

    void CheckExternalReset()
    {
        if (solvedVarID < 0 || AC.GlobalVariables.GetIntegerValue(solvedVarID) == 0 || !rebuildWhenSolvedVarCleared) return;
        GVar v = GlobalVariables.GetVariable(solvedVarID);
        if (v != null && v.IntegerValue == 0)
        {
            ResetPuzzle();
        }
    }

    // ------------------------------------------------------------------ Helpers
    Vector3 SlotPos(int slot)
    {
        Transform t = slots[slot].t;
        return t.position + t.forward * objectZOffset;
    }

    void ApplyScale(Piece p, Slot s)
    {
        float worldScale;
        if (autoFit && p.sr.sprite != null)
        {
            Vector3 sz = p.sr.sprite.bounds.size;
            float kx = s.worldSize.x / Mathf.Max(0.0001f, sz.x);
            float ky = s.worldSize.y / Mathf.Max(0.0001f, sz.y);
            worldScale = Mathf.Min(kx, ky) * fitFill;
        }
        else
        {
            worldScale = objectScale;
        }

        float parentScale = Mathf.Max(0.0001f, Mathf.Abs(transform.lossyScale.x));
        p.t.localScale = Vector3.one * (worldScale / parentScale);
    }

    string GetSolutionString()
    {
        GVar v = GlobalVariables.GetVariable(solutionVarID);
        if (v == null)
        {
            Debug.LogError("SwapManager: global variable with ID " + solutionVarID + " was not found.", this);
            return "";
        }
        return v.TextValue;
    }

    void SetSolvedVar(int value)
    {
        if (solvedVarID < 0) return;
        GVar v = GlobalVariables.GetVariable(solvedVarID);
        if (v == null)
        {
            Debug.LogError("SwapManager: global variable with ID " + solvedVarID + " was not found.", this);
            return;
        }
        v.IntegerValue = value;
    }

    void Play(AudioClip clip)
    {
        if (clip != null && audioSource != null) audioSource.PlayOneShot(clip, volume);
    }

    Sprite GetFallbackSquare()
    {
        if (fallbackSquare == null)
        {
            Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            Color32[] px = new Color32[16];
            for (int i = 0; i < px.Length; i++) px[i] = new Color32(255, 255, 255, 255);
            tex.SetPixels32(px);
            tex.Apply();
            tex.filterMode = FilterMode.Point;
            fallbackSquare = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f), 4f); // exactly 1x1 unit
        }
        return fallbackSquare;
    }

    void OnDrawGizmosSelected()
    {
        if (hotspots != null && hotspots.Count > 0) return;
        Transform root = spawnArea != null ? spawnArea : transform;
        Gizmos.color = Color.cyan;
        Gizmos.matrix = root.localToWorldMatrix;
        Gizmos.DrawWireCube(Vector3.zero, new Vector3(areaSize.x, areaSize.y, 0.01f));
    }
}
