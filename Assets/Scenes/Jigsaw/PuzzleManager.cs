using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using AC;

/*

    Generic Jigsaw
    Specify size e.g. 4x4
    Specify source image
    Shuffle/Rotation options
    Music/ACs
    Auto create HS, Limit to Camera
    Highlight Colors

  
*/

/// <summary>
/// Generic A x B tile / jigsaw puzzle for Unity + Adventure Creator, rendered with
/// real quads in world space (MeshRenderer per piece).
///
/// Interaction: turn on autoCreateHotspots to generate one fixed AC Hotspot per grid
/// cell. Each hotspot gets a "Use" interaction wired (via Custom Script) to a relay that
/// calls SelectPiece(index); optionally its "Examine" interaction calls RotatePiece.
/// Or leave it off and call the public methods yourself.
///
/// Moves (single int each):
/// - SelectPiece(slot)   MAIN: 1st call selects; next call on a different piece swaps the
///                       two automatically (animated + swap SFX); on the same piece it
///                       deselects (or rotates, if clickSameToRotate).
/// - RotatePiece(slot)   rotate one piece by +90 degrees (animated + rotate SFX).
/// - SwapPieces(a, b)    direct swap from code.
///
/// Highlight (independent from selection):
/// - ToggleRowHighlight(row) / ToggleColumnHighlight(col) / ToggleSlotHighlight(slot)
/// - SetRowHighlight / SetColumnHighlight / SetSlotHighlight(index, on)
/// - ClearHighlights(), IsHighlighted(slot)
///
/// Numbering is row-major: pieceId 0 = top-left, slot 0 = top-left. Solved => every
/// slot i has slotPiece[i]==i and rotation 0, then the AC ActionList runs once.
/// </summary>
public class QuadPuzzleManager : MonoBehaviour
{
    public AC.GameCamera25D MustActiveCamera;
  
    [Header("Puzzle size (A x B)")]
    public int columns = 4;                 // A
    public int rows = 4;                    // B

    [Header("Source image")]
    [Tooltip("The full image to slice. Assign it here directly...")]
    public Texture sourceImage;
    [Tooltip("...or, if empty, load from a Resources folder by name (no extension), e.g. \"Puzzle/photo\".")]
    public string resourcesPath = "";

    [Header("Material")]
    [Tooltip("Template material for the pieces. Recommended: an UNLIT material that supports texture tiling/offset AND a tint color (e.g. URP/Unlit), ideally Cull Off. One instance is cloned per piece. If empty, a fallback unlit shader is used (slicing works; color tint may not).")]
    public Material pieceMaterial;

    [Header("Layout (root's local space)")]
    [Tooltip("Size of one piece in local units. Keep it square for correct 90/270 rotation.")]
    public Vector2 pieceSize = new Vector2(1f, 1f);
    [Tooltip("Gap between pieces in local units.")]
    public Vector2 spacing = new Vector2(0.05f, 0.05f);
    [Tooltip("Extra size added to every piece (local units) so neighbouring pieces overlap very slightly and no hairline gap shows between them. Useful when spacing is 0. 0 = off.")]
    public float seamOverlap = 0.004f;
    [Tooltip("Shrinks each piece's UV rectangle by half a texel so neighbouring tiles' pixels (or the opposite edge of the image, with Repeat wrap) don't bleed into the piece edges.")]
    public bool insetUVHalfTexel = true;

    [Header("Shuffle & rotation")]
    public bool shuffleOnStart = true;
    [Tooltip("If on, pieces get a random 90/180/270 rotation at start and rotation counts toward solving.")]
    public bool allowRotation = true;
    public bool allowMovement = true;

    [Header("Animation")]
    [Tooltip("Seconds for a 90-degree rotation. 0 = instant.")]
    public float rotateDuration = 0.18f;
    [Tooltip("Seconds for a piece to travel to its new slot. 0 = instant.")]
    public float moveDuration = 0.22f;

    [Header("Audio SFX")]
    [Tooltip("AudioSource used to play the SFX. If empty, one is added automatically to this object.")]
    public AudioSource audioSource;
    [Tooltip("Played when a piece rotates.")]
    public AudioClip rotateSfx;
    [Tooltip("Played when two pieces swap.")]
    public AudioClip swapSfx;
    [Range(0f, 1f)] public float sfxVolume = 1f;

    [Header("Auto Hotspots (Adventure Creator)")]
    [Tooltip("If on, one fixed AC Hotspot is created per grid cell, wired to call SelectPiece on Use.")]
    public bool autoCreateHotspots = false;
    [Tooltip("Optional template prefab with an AC Hotspot (+ collider). One is instantiated per cell; its Use/Examine buttons are re-wired to this puzzle. If empty, a bare Hotspot + BoxCollider is created.")]
    public Hotspot hotspotPrefab;
    [Tooltip("Depth (local Z) of the auto-created BoxCollider when no prefab is used.")]
    public float hotspotColliderDepth = 0.1f;
    [Tooltip("Hotspot display label. Leave empty for blank labels.")]
    public string hotspotLabel = "";
    [Tooltip("Restrict the hotspots to a specific AC camera (they are only active when this camera is live). Leave empty for no limit.")]
    public _Camera limitToCamera;
    [Tooltip("If on, a piece's Examine/Look interaction rotates it.")]
    public bool examineRotates = false;

    [Header("Highlight look")]
    public Color highlightColor = Color.white;
    public Color normalColor = Color.white;
    [Tooltip("When any piece is highlighted, non-highlighted pieces are dimmed to this tint so the highlighted ones pop.")]
    public bool dimNonHighlighted = true;
    public Color dimColor = new Color(0.35f, 0.35f, 0.35f, 1f);
    [Tooltip("Extra size multiplier for highlighted pieces (1 = no size change).")]
    public float highlightScale = 1.08f;

    [Header("Selection look (SelectPiece helper)")]
    [Tooltip("If on, calling SelectPiece on the already-selected piece rotates it instead of just deselecting.")]
    public bool clickSameToRotate = false;
    [Tooltip("Size multiplier for the currently selected piece.")]
    public float selectedScale = 1.06f;

    [Header("On solved")]
    public ActionList onSolvedActionList;
    public ActionListAsset onSolvedActionListAsset;
    public int GlobalVariableIndexOnSolved = -1;

    // ---------------- internal state ----------------
    int Count { get { return Mathf.Max(0, columns) * Mathf.Max(0, rows); } }
    int[] slotPiece;                 // slotPiece[slot]     = pieceId at that grid position
    int[] slotRotation;             // slotRotation[slot]  = 0..3
    bool[] highlighted;
    Transform[] slotTransforms;     // the quad currently occupying each grid position
    Renderer[] slotRenderers;       // its renderer (kept in sync with slotTransforms)
    Vector3[] slotPos;              // fixed local position of each grid position
    Hotspot[] slotHotspots;         // fixed hotspot per grid position (if auto-created)
    int selectedSlot = -1;
    bool busy = false;              // an animation is playing

    static readonly int ID_Color = Shader.PropertyToID("_Color");
    static readonly int ID_BaseColor = Shader.PropertyToID("_BaseColor");

    void Start()
    {
//        Build();
    }


    public void RebuildFor()
    {
//        columns = 0;
  //      rows = 0;
        Build();
    }
    

    /// <summary>Full (re)build: resolve image, create the quads (+ optional hotspots), shuffle, render.</summary>
    public void Build()
    {
        if (true) { 

//            int diff = AC.GlobalVariables.GetIntegerValue(2);
            if (columns == 4)
            {
                columns = 4;
                rows = 4;
                transform.localPosition = new Vector3(transform.localPosition.x, transform.localPosition.y, 4);
            }
            if (columns == 6)
            {
                columns = 6;
                rows = 6;
                transform.localPosition = new Vector3(transform.localPosition.x, transform.localPosition.y, 5.5f);
            }
            if (columns == 8)
            {
                columns = 8;
                rows = 8;
                transform.localPosition = new Vector3(transform.localPosition.x, transform.localPosition.y, 8);
            }
        }

        EnsureAudioSource();
        ResolveSourceImage();
        BuildQuads();
        BuildHotspots();

        slotPiece = new int[Count];
        slotRotation = new int[Count];
        highlighted = new bool[Count];
        busy = false;
        selectedSlot = -1;

        if (shuffleOnStart) Shuffle();
        else { for (int i = 0; i < Count; i++) { slotPiece[i] = i; slotRotation[i] = 0; } }

        RenderAll();
    }

    void EnsureAudioSource()
    {
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
            if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        }
        audioSource.playOnAwake = false;
    }

    void ResolveSourceImage()
    {
        if (sourceImage == null && !string.IsNullOrEmpty(resourcesPath))
        {
            sourceImage = Resources.Load<Texture>(resourcesPath.Trim());
            if (sourceImage == null) Debug.LogWarning("[QuadPuzzleManager] Could not load Resources texture: " + resourcesPath);
        }
        if (sourceImage == null) Debug.LogError("[QuadPuzzleManager] No source image assigned.");
    }

    Material CreatePieceMaterial()
    {
        Material mat;
        if (pieceMaterial != null)
        {
            mat = new Material(pieceMaterial);
        }
        else
        {
            Shader sh = Shader.Find("Unlit/Texture");
            if (sh == null) sh = Shader.Find("Universal Render Pipeline/Unlit");
            mat = new Material(sh != null ? sh : Shader.Find("Standard"));
        }
        mat.mainTexture = sourceImage;
        mat.mainTextureScale = ScaleForPiece();
        return mat;
    }

    void BuildQuads()
    {
        List<GameObject> old = new List<GameObject>();
        foreach (Transform child in transform)
            if (child.name.StartsWith("Piece_")) old.Add(child.gameObject);
        foreach (var go in old) Destroy(go);

        slotTransforms = new Transform[Count];
        slotRenderers = new Renderer[Count];
        slotPos = new Vector3[Count];

        float stepX = pieceSize.x + spacing.x;
        float stepY = pieceSize.y + spacing.y;
        float x0 = -(columns - 1) * 0.5f * stepX;
        float y0 = (rows - 1) * 0.5f * stepY;   // row 0 at the top

        for (int i = 0; i < Count; i++)
        {
            int col = i % columns;
            int row = i / columns;

            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "Piece_" + i;

            Collider auto = go.GetComponent<Collider>();
            if (auto != null) Destroy(auto);   // pure visual; hotspots handle picking

            Vector3 p = new Vector3(x0 + col * stepX, y0 - row * stepY, 0f);
            go.transform.SetParent(transform, false);
            go.transform.localPosition = p;
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = new Vector3(pieceSize.x + seamOverlap, pieceSize.y + seamOverlap, 1f);

            Renderer r = go.GetComponent<Renderer>();
            r.material = CreatePieceMaterial();

            slotPos[i] = p;
            slotRenderers[i] = r;
            slotTransforms[i] = go.transform;
        }
    }

    void BuildHotspots()
    {
        // clear previous auto hotspots
        List<GameObject> old = new List<GameObject>();
        foreach (Transform child in transform)
            if (child.name.StartsWith("Hotspot_")) old.Add(child.gameObject);
        foreach (var go in old) Destroy(go);

        slotHotspots = new Hotspot[Count];
        if (!autoCreateHotspots) return;

        for (int i = 0; i < Count; i++)
        {
            Hotspot hs;
            GameObject go;
            if (hotspotPrefab != null)
            {
                hs = Instantiate(hotspotPrefab);
                go = hs.gameObject;
            }
            else
            {
                go = new GameObject();
                hs = go.AddComponent<Hotspot>();
            }
            go.name = "Hotspot_" + i;
            go.transform.SetParent(transform, false);
            go.transform.localPosition = slotPos[i];
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;

            if (go.GetComponent<Collider>() == null)
            {
                BoxCollider bc = go.AddComponent<BoxCollider>();
                bc.size = new Vector3(pieceSize.x, pieceSize.y, Mathf.Max(0.001f, hotspotColliderDepth));
            }

            // blank (or custom) label + optional camera limit
            hs.hotspotName = string.IsNullOrEmpty(hotspotLabel) ? " " : hotspotLabel;
            hs.limitToCamera = limitToCamera;

            // relay that AC's Custom Script interactions call back into
            PuzzleHotspotRelay relay = go.GetComponent<PuzzleHotspotRelay>();
            if (relay == null) relay = go.AddComponent<PuzzleHotspotRelay>();
            relay.manager = this;
            relay.index = i;

            // interactions are handled by a custom script (this relay)
            hs.interactionSource = InteractionSource.CustomScript;

            // Use interaction -> relay.OnUse -> SelectPiece(index)
            hs.provideUseInteraction = true;
            AC.Button use = new AC.Button();
            use.customScriptObject = go;
            use.customScriptFunction = "OnUse";
            hs.useButtons = new List<AC.Button>() { use };

            // Examine interaction -> relay.OnExamine -> RotatePiece(index)
            if (examineRotates)
            {
                hs.provideLookInteraction = true;
                AC.Button look = new AC.Button();
                look.customScriptObject = go;
                look.customScriptFunction = "OnExamine";
                hs.lookButton = look;
            }

            slotHotspots[i] = hs;
        }
    }

    // ---------------- slicing ----------------

    Vector2 OffsetForPiece(int pieceId)
    {
        int col = pieceId % columns;
        int row = pieceId / columns;               // 0 = top row
        float w = 1f / columns;
        float h = 1f / rows;
        Vector2 inset = UVInset();
        return new Vector2(col * w + inset.x, 1f - (row + 1) * h + inset.y);   // UV origin bottom-left
    }

    Vector2 ScaleForPiece()
    {
        Vector2 inset = UVInset();
        return new Vector2(1f / columns - 2f * inset.x, 1f / rows - 2f * inset.y);
    }

    /// <summary>Half a texel in UV space (0 if disabled or no texture).</summary>
    Vector2 UVInset()
    {
        if (!insetUVHalfTexel || sourceImage == null || sourceImage.width <= 0 || sourceImage.height <= 0) return Vector2.zero;
        return new Vector2(0.5f / sourceImage.width, 0.5f / sourceImage.height);
    }

    // ---------------- shuffle ----------------

    public void Shuffle()
    {
        int n = Count; 
        for (int i = 0; i < n; i++) slotPiece[i] = i;

        ShuffleArrays();
        int guard = 0;
        while (n > 1 && IsSolvedState() && guard++ < 50) ShuffleArrays();

        selectedSlot = -1;
    }

    void ShuffleArrays()
    {
        int n = Count;
        if (allowMovement)
        {
            for (int i = n - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                int tmp = slotPiece[i]; slotPiece[i] = slotPiece[j]; slotPiece[j] = tmp;
            }
        }
        for (int i = 0; i < n; i++)
            slotRotation[i] = allowRotation ? Random.Range(0, 4) : 0;
    }

    // ---------------- public moves ----------------

    /// <summary>Rotate the piece in the given slot by +90 degrees (animated + SFX).</summary>
    public void RotatePiece(int slot)
    {
        if (busy || AC.GlobalVariables.GetIntegerValue(GlobalVariableIndexOnSolved) > 0 || !allowRotation) return;
        if (slotPiece == null || slot < 0 || slot >= slotPiece.Length) { Debug.LogWarning("[QuadPuzzleManager] RotatePiece: bad slot " + slot); return; }

        int old = slotRotation[slot];
        slotRotation[slot] = (old + 1) % 4;
        PlaySfx(rotateSfx);

        if (rotateDuration > 0f && CanAnimate())
            StartCoroutine(RotateRoutine(slot, -90f * old));
        else { RenderSlot(slot); CheckSolved(); }
    }

    /// <summary>Swap the two pieces between slots (animated travel + SFX).</summary>
    public void SwapPieces(int slotA, int slotB)
    {
        if (busy || AC.GlobalVariables.GetIntegerValue(GlobalVariableIndexOnSolved) > 0 || slotPiece == null || !allowMovement) return;
        if (slotA < 0 || slotA >= slotPiece.Length || slotB < 0 || slotB >= slotPiece.Length)
        { Debug.LogWarning("[QuadPuzzleManager] SwapPieces: bad slot(s)."); return; }
        if (slotA == slotB) return;

        // swap logical state AND the quad references (each quad carries its own image + rotation)
        int p = slotPiece[slotA]; slotPiece[slotA] = slotPiece[slotB]; slotPiece[slotB] = p;
        int r = slotRotation[slotA]; slotRotation[slotA] = slotRotation[slotB]; slotRotation[slotB] = r;
        Transform tt = slotTransforms[slotA]; slotTransforms[slotA] = slotTransforms[slotB]; slotTransforms[slotB] = tt;
        Renderer rn = slotRenderers[slotA]; slotRenderers[slotA] = slotRenderers[slotB]; slotRenderers[slotB] = rn;

        PlaySfx(swapSfx);

        if (moveDuration > 0f && CanAnimate())
            StartCoroutine(MoveRoutine(slotA, slotB));
        else
        {
            slotTransforms[slotA].localPosition = slotPos[slotA];
            slotTransforms[slotB].localPosition = slotPos[slotB];
            RenderSlot(slotA); RenderSlot(slotB);
            CheckSolved();
        }
    }

    // ---------------- select-then-swap helper (single int parameter) ----------------

    public void SelectPiece(int slot)
    {
        if (busy || AC.GlobalVariables.GetIntegerValue(GlobalVariableIndexOnSolved) > 0) return;

        // Camera must be MustActiveCamera
        if (MustActiveCamera == null || KickStarter.mainCamera.attachedCamera != MustActiveCamera) return;


        if (slotPiece == null || slot < 0 || slot >= slotPiece.Length) { Debug.LogWarning("[QuadPuzzleManager] SelectPiece: bad slot " + slot); return; }

        if (selectedSlot < 0)
        {
            selectedSlot = slot;
            RenderSlot(slot);
            if (!allowMovement)
            {
                RotatePiece(slot);   // if movement is off, just rotate on first click
                selectedSlot = -1;     // don't keep it selected
            }
        }
        else if (selectedSlot == slot)
        {
            selectedSlot = -1;
            RenderSlot(slot);
            if (clickSameToRotate) RotatePiece(slot);
        }
        else
        {
            int first = selectedSlot;
            selectedSlot = -1;
            RenderSlot(first);
            SwapPieces(first, slot);   // automatic swap on the second selection
        }
    }

    /// <summary>Backward-compatible alias for SelectPiece.</summary>
    public void OnPieceClicked(int slot) { SelectPiece(slot); }

    public int SelectedSlot { get { return selectedSlot; } }

    // ---------------- animation ----------------

    bool CanAnimate() { return isActiveAndEnabled && gameObject.activeInHierarchy; }

    static float Smooth(float x) { x = Mathf.Clamp01(x); return x * x * (3f - 2f * x); }

    IEnumerator RotateRoutine(int slot, float fromZ)
    {
        busy = true;
        float toZ = fromZ - 90f;
        Transform t = slotTransforms[slot];
        float el = 0f;
        while (el < rotateDuration)
        {
            el += Time.deltaTime;
            t.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(fromZ, toZ, Smooth(el / rotateDuration)));
            yield return null;
        }
        busy = false;
        RenderSlot(slot);
        CheckSolved();
    }

    IEnumerator MoveRoutine(int a, int b)
    {
        busy = true;
        Transform ta = slotTransforms[a], tb = slotTransforms[b];
        Vector3 sa = ta.localPosition, sb = tb.localPosition;
        Vector3 da = slotPos[a], db = slotPos[b];
        float el = 0f;
        while (el < moveDuration)
        {
            el += Time.deltaTime;
            float k = Smooth(el / moveDuration);
            ta.localPosition = Vector3.Lerp(sa, da, k);
            tb.localPosition = Vector3.Lerp(sb, db, k);
            yield return null;
        }
        ta.localPosition = da;
        tb.localPosition = db;
        busy = false;
        RenderSlot(a); RenderSlot(b);
        CheckSolved();
    }

    void PlaySfx(AudioClip clip)
    {
        if (clip == null || audioSource == null) return;
        audioSource.PlayOneShot(clip, sfxVolume);
    }

    // ---------------- highlight API ----------------

    public bool IsHighlighted(int slot)
    {
        return highlighted != null && slot >= 0 && slot < highlighted.Length && highlighted[slot];
    }

    public void SetSlotHighlight(int slot, bool on)
    {
        if (highlighted == null || slot < 0 || slot >= highlighted.Length) return;
        if (highlighted[slot] == on) return;
        highlighted[slot] = on;
        RenderAll();
    }

    public void ToggleSlotHighlight(int slot)
    {
        if (highlighted == null || slot < 0 || slot >= highlighted.Length) return;
        highlighted[slot] = !highlighted[slot];
        RenderAll();
    }

    /// <summary>Turn a whole row's highlight on or off.</summary>
    public void SetRowHighlight(int row, bool on)
    {
        if (!ValidRow(row)) return;
        int start = row * columns;
        for (int c = 0; c < columns; c++) highlighted[start + c] = on;
        RenderAll();
    }

    /// <summary>Toggle a whole row: off if the entire row is already highlighted, otherwise on.</summary>
    public void ToggleRowHighlight(int row)
    {
        if (!ValidRow(row)) return;
        int start = row * columns;
        bool allOn = true;
        for (int c = 0; c < columns; c++) if (!highlighted[start + c]) { allOn = false; break; }
        for (int c = 0; c < columns; c++) highlighted[start + c] = !allOn;
        RenderAll();
    }

    /// <summary>Turn a whole column's highlight on or off.</summary>
    public void SetColumnHighlight(int col, bool on)
    {
        if (!ValidCol(col)) return;
        for (int r = 0; r < rows; r++) highlighted[r * columns + col] = on;
        RenderAll();
    }

    /// <summary>Toggle a whole column: off if the entire column is already highlighted, otherwise on.</summary>
    public void ToggleColumnHighlight(int col)
    {
        if (!ValidCol(col)) return;
        bool allOn = true;
        for (int r = 0; r < rows; r++) if (!highlighted[r * columns + col]) { allOn = false; break; }
        for (int r = 0; r < rows; r++) highlighted[r * columns + col] = !allOn;
        RenderAll();
    }

    public void ClearHighlights()
    {
        if (highlighted == null) return;
        for (int i = 0; i < highlighted.Length; i++) highlighted[i] = false;
        RenderAll();
    }

    bool ValidRow(int row) { return row >= 0 && row < rows; }
    bool ValidCol(int col) { return col >= 0 && col < columns; }

    bool AnyHighlighted()
    {
        if (highlighted == null) return false;
        for (int i = 0; i < highlighted.Length; i++) if (highlighted[i]) return true;
        return false;
    }

    // ---------------- rendering ----------------

    void RenderAll()
    {
        for (int i = 0; i < Count; i++) RenderSlot(i);
    }

    void RenderSlot(int slot)
    {
        Renderer r = slotRenderers[slot];
        if (r == null) return;

        int pid = slotPiece[slot];
        Material m = r.material;
        m.mainTextureScale = ScaleForPiece();
        m.mainTextureOffset = OffsetForPiece(pid);

        bool hi = highlighted != null && highlighted[slot];
        bool anyHi = AnyHighlighted();
        Color c = hi ? highlightColor : (anyHi && dimNonHighlighted ? dimColor : normalColor);
        ApplyTint(m, c);

        Transform t = slotTransforms[slot];
        float sizeMul = 1f;
        if (slot == selectedSlot) sizeMul *= selectedScale;
        if (hi) sizeMul *= highlightScale;
        t.localScale = new Vector3(pieceSize.x * sizeMul + seamOverlap, pieceSize.y * sizeMul + seamOverlap, 1f);

        // transform pos/rot are owned by the coroutine while animating
        if (!busy)
        {
            t.localPosition = slotPos[slot];
            t.localEulerAngles = new Vector3(0f, 0f, -90f * slotRotation[slot]);
        }
    }

    static void ApplyTint(Material m, Color c)
    {
        if (m.HasProperty(ID_BaseColor)) m.SetColor(ID_BaseColor, c);
        else if (m.HasProperty(ID_Color)) m.SetColor(ID_Color, c);
    }

    // ---------------- solved check ----------------

    bool IsSolvedState()
    {
        for (int i = 0; i < Count; i++)
            if (slotPiece[i] != i || slotRotation[i] != 0) return false;
        return true;
    }

    void CheckSolved()
    {
        if (AC.GlobalVariables.GetIntegerValue(GlobalVariableIndexOnSolved) > 0) return;
        if (!IsSolvedState()) return;

        selectedSlot = -1;
        RunSolvedActionList();
        Build();
        AC.GlobalVariables.SetIntegerValue(GlobalVariableIndexOnSolved, AC.GlobalVariables.GetIntegerValue(2) + 1); // Difficulty Level solved
    }

    void RunSolvedActionList()
    {
        if (onSolvedActionList != null) onSolvedActionList.Interact();
        else if (onSolvedActionListAsset != null) AdvGame.RunActionListAsset(onSolvedActionListAsset);
        else Debug.Log("[QuadPuzzleManager] Puzzle solved (no ActionList assigned).");
    }

    [ContextMenu("Reshuffle (play mode)")]
    void EditorReshuffle()
    {
        if (!Application.isPlaying || slotPiece == null) return;
        Shuffle();
        RenderAll();
    }
}

/// <summary>
/// Added automatically to each auto-created Hotspot. AC's "Custom Script" interactions
/// call these parameterless methods, which route back to the puzzle with this cell's index.
/// </summary>
public class PuzzleHotspotRelay : MonoBehaviour
{
    [HideInInspector] public QuadPuzzleManager manager;
    [HideInInspector] public int index;

    public void OnUse() { if (manager != null) manager.SelectPiece(index); }
    public void OnExamine() { if (manager != null) manager.RotatePiece(index); }
}
