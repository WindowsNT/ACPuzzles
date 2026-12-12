using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using AC;

/// <summary>
/// Scroll rows/columns puzzle.
/// An image is cut into rows x columns pieces and drawn on a target quad.
/// Click (or touch) a piece on the border of the board and its whole row/column scrolls
/// (with wrap-around). The initial shuffle is generated BACKWARDS from the solved state,
/// so the puzzle is always solvable.
/// Extreme difficulty: pieces can also be rotated by 90 degrees
///   - tap an interior piece, or
///   - hold (long press) / right-click any piece (needed for border pieces, since a tap there scrolls).
///
/// Setup:
///  1. Put this component on any GameObject.
///  2. Assign targetQuad (a Unity Quad, local size 1x1; its scale defines the board size/aspect),
///     image (Sprite) and rows / columns.
///  3. Call StartPuzzle() from AC (Object: Send message) or leave autoStart on.
///
/// Corner pieces: the axis is chosen by where inside the piece you click
/// (more horizontal offset from the centre = row scrolls, more vertical = column scrolls).
/// </summary>
public class ScrollPuzzleManager : MonoBehaviour
{
    public enum Difficulty { Easy = 0, Medium = 1, Hard = 2, Extreme = 3 }

    // ---------------------------------------------------------------- Target
    [Header("Target")]
    [Tooltip("Quad where the puzzle is drawn. Its scale (x,y) defines the board size.")]
    public Transform targetQuad;
    [Tooltip("Disable the quad's own renderer while the puzzle is shown.")]
    public bool hideTargetRenderer = true;
    [Tooltip("Camera used for clicks. Empty = Camera.main.")]
    public Camera cam;
    public AC.GameCamera25D mustcam;
    [Tooltip("The picture to cut into pieces.")]
    public Sprite image;
    [Tooltip("Optional material for the pieces (texture is assigned automatically). Empty = Unlit material created at runtime.")]
    public Material pieceMaterial;

    // ---------------------------------------------------------------- Grid
    [Header("Grid")]
    [Min(2)] public int rows = 3;
    [Min(2)] public int columns = 4;

    // ---------------------------------------------------------------- Difficulty
    [Header("Difficulty")]
    public Difficulty difficulty = Difficulty.Medium;
    [Tooltip("Optional AC global INTEGER variable ID (0=Easy,1=Medium,2=Hard,3=Extreme). -1 = use the field above.")]
    public int difficultyVarID = -1;
    [Tooltip("Number of backwards shuffle moves for Easy / Medium / Hard / Extreme.")]
    public int[] shuffleMoves = { 5, 10, 18, 28 };
    [Tooltip("Extreme only: chance that a shuffle move is a piece rotation instead of a scroll.")]
    [Range(0f, 1f)] public float rotateShuffleChance = 0.4f;

    // ---------------------------------------------------------------- Input
    [Header("Input")]
    [Tooltip("Pressing the left edge scrolls the row right, the top edge scrolls the column down, etc. Tick to reverse.")]
    public bool invertDirection = false;
    [Tooltip("Extreme only: hold time (seconds) to rotate a piece.")]
    public float longPressTime = 0.45f;
    [Tooltip("Ignore input unless AC is in normal gameplay (not paused / cutscene).")]
    public bool requireGameplay = true;

    // ---------------------------------------------------------------- Look
    [Header("Animation / Look")]
    public float slideTime = 0.22f;
    public float rotateTime = 0.15f;
    [Tooltip("How far (world units) the pieces sit in front of the quad.")]
    public float frontOffset = 0.002f;
    [Tooltip("Depth used by the piece that wraps around, so it travels hidden behind the others.")]
    public float travelDepth = 0.01f;
    [Tooltip("Keep the solved picture visible after StopPuzzle().")]
    public bool keepSolvedVisible = true;

    // ---------------------------------------------------------------- Flow
    [Header("Flow")]
    public bool autoStart = true;
    [Tooltip("Reshuffle every time StartPuzzle() is called.")]
    public bool reshuffleOnStart = false;

    // ---------------------------------------------------------------- Success
    [Header("On Success")]
    public float solveDelay = 0.5f;
    public AudioClip winSound;
    public AudioClip moveSound;
    public AudioSource audioSource;
    [Tooltip("AC global BOOLEAN variable set to true when solved (and checked at start). -1 = none.")]
    public int solvedBoolVarID = -1;
    public ActionList onSolvedActionList;
    public Cutscene onSolvedCutscene;
    public UnityEvent onStarted;
    public UnityEvent onSolved;

    // ---------------------------------------------------------------- Internals
    class Piece
    {
        public int homeRow, homeCol;
        public int turns;           // clockwise quarter turns, only ever increases
        public Transform tr;
    }

    Piece[,] grid;
    Transform root;
    Material runtimeMat;
    readonly List<Mesh> meshes = new List<Mesh>();
    Renderer targetRenderer;

    float boardW, boardH, cw, ch;
    int rotStep = 1;                // 1 = 90 degrees, 2 = 180 degrees (non square cells)
    bool rotationEnabled;
    Difficulty currentDifficulty;

    bool built, active, solved, busy;
    bool pressing;
    int pressRow, pressCol;
    float pressTime;

    public bool IsSolved { get { return solved; } }

    // ================================================================= Unity
    void Awake()
    {
        if (audioSource == null) audioSource = GetComponent<AudioSource>();
        if (audioSource == null) audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        if (targetQuad != null) targetRenderer = targetQuad.GetComponent<Renderer>();
    }

    void Start()
    {
        if (autoStart) StartPuzzle();
    }

    void OnDestroy()
    {
        Cleanup();
        if (targetRenderer != null) targetRenderer.enabled = true;
    }

    void LateUpdate()
    {
        if (root != null && targetQuad != null)
            root.SetPositionAndRotation(targetQuad.position, targetQuad.rotation);
    }

    void Update()
    {
        if (!active || solved || busy || !built) { pressing = false; return; }
        if (AC.KickStarter.mainCamera.attachedCamera != null && AC.KickStarter.mainCamera.attachedCamera != mustcam) return;

        if (requireGameplay && KickStarter.stateHandler != null && !KickStarter.stateHandler.IsInGameplay())
        {
            pressing = false;
            return;
        }

        Pointer ptr = Pointer.current;      // mouse, touch or pen
        if (ptr == null) return;
        Vector2 pos = ptr.position.ReadValue();

        // Right click rotates (Extreme only)
        Mouse mouse = Mouse.current;
        if (rotationEnabled && mouse != null && mouse.rightButton.wasPressedThisFrame)
        {
            int rr, rc; float ox, oy;
            if (TryGetCell(pos, out rr, out rc, out ox, out oy)) RotateCell(rr, rc);
            return;
        }

        if (ptr.press.wasPressedThisFrame)
        {
            float ox, oy;
            pressing = TryGetCell(pos, out pressRow, out pressCol, out ox, out oy);
            pressTime = Time.time;
            return;
        }

        if (!pressing) return;

        // Long press -> rotate (Extreme only)
        if (rotationEnabled && ptr.press.isPressed && Time.time - pressTime >= longPressTime)
        {
            pressing = false;
            int r, c; float ox, oy;
            if (TryGetCell(pos, out r, out c, out ox, out oy) && r == pressRow && c == pressCol)
                RotateCell(r, c);
            return;
        }

        // Release -> tap
        if (ptr.press.wasReleasedThisFrame)
        {
            pressing = false;
            int r, c; float ox, oy;
            if (TryGetCell(pos, out r, out c, out ox, out oy) && r == pressRow && c == pressCol)
                HandleTap(r, c, ox, oy);
        }
    }

    // ================================================================= Public API
    /// <summary>Show the puzzle and start accepting input. Call from AC.</summary>
    public void StartPuzzle()
    {
        if (!built || (reshuffleOnStart && !solved)) Rebuild();
        if (root != null) root.gameObject.SetActive(true);
        if (hideTargetRenderer && targetRenderer != null) targetRenderer.enabled = false;
        active = true;
        onStarted.Invoke();
    }

    /// <summary>Stop input and hide the pieces (unless solved and keepSolvedVisible).</summary>
    public void StopPuzzle()
    {
        active = false;
        pressing = false;
        if (root != null && !(solved && keepSolvedVisible)) root.gameObject.SetActive(false);
        if (targetRenderer != null && !(solved && keepSolvedVisible) && hideTargetRenderer)
            targetRenderer.enabled = true;
    }

    /// <summary>Rebuild and reshuffle (re-reads difficulty).</summary>
    public void ResetPuzzle()
    {
        Rebuild();
        if (root != null) root.gameObject.SetActive(active);
    }

    /// <summary>0=Easy, 1=Medium, 2=Hard, 3=Extreme. Takes effect on ResetPuzzle().</summary>
    public void SetDifficulty(int level)
    {
        difficulty = (Difficulty)Mathf.Clamp(level, 0, 3);
    }

    // ================================================================= Build
    void Rebuild()
    {
        StopAllCoroutines();
        busy = false;
        solved = false;
        pressing = false;
        Cleanup();

        if (targetQuad == null || image == null)
        {
            Debug.LogError("ScrollPuzzleManager: targetQuad and image must be assigned.", this);
            return;
        }
        if (targetRenderer == null) targetRenderer = targetQuad.GetComponent<Renderer>();

        rows = Mathf.Max(2, rows);
        columns = Mathf.Max(2, columns);

        currentDifficulty = difficulty;
        if (difficultyVarID >= 0)
            currentDifficulty = (Difficulty)Mathf.Clamp(GlobalVariables.GetIntegerValue(difficultyVarID), 0, 3);

        Vector3 s = targetQuad.lossyScale;
        boardW = Mathf.Abs(s.x);
        boardH = Mathf.Abs(s.y);
        cw = boardW / columns;
        ch = boardH / rows;

        rotationEnabled = currentDifficulty == Difficulty.Extreme;
        bool squareCells = Mathf.Abs(cw / ch - 1f) < 0.02f;
        rotStep = squareCells ? 1 : 2;
        if (rotationEnabled && !squareCells)
            Debug.LogWarning("ScrollPuzzleManager: cells are not square, so Extreme rotates by 180 degrees. " +
                             "Use a quad/grid with square cells for 90 degree rotation.", this);

        root = new GameObject("ScrollPuzzle_Pieces").transform;
        root.SetPositionAndRotation(targetQuad.position, targetQuad.rotation);

        runtimeMat = MakeMaterial();

        Texture2D tex = image.texture;
        Rect tr = image.textureRect;
        Rect uv = new Rect(tr.x / tex.width, tr.y / tex.height, tr.width / tex.width, tr.height / tex.height);

        grid = new Piece[rows, columns];
        for (int r = 0; r < rows; r++)
        {
            for (int c = 0; c < columns; c++)
            {
                float u0 = uv.x + c * uv.width / columns;
                float u1 = u0 + uv.width / columns;
                float v1 = uv.yMax - r * uv.height / rows;
                float v0 = v1 - uv.height / rows;

                Mesh m = BuildPieceMesh(u0, v0, u1, v1);
                meshes.Add(m);

                GameObject go = new GameObject("Piece_" + r + "_" + c);
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = m;
                MeshRenderer mr = go.AddComponent<MeshRenderer>();
                mr.sharedMaterial = runtimeMat;
                mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                mr.receiveShadows = false;

                grid[r, c] = new Piece { homeRow = r, homeCol = c, turns = 0, tr = go.transform };
            }
        }

        built = true;

        bool alreadySolved = solvedBoolVarID >= 0 && GlobalVariables.GetBooleanValue(solvedBoolVarID);
        if (alreadySolved)
        {
            solved = true;
        }
        else
        {
            Shuffle();
        }
        PlaceAll();
    }

    Mesh BuildPieceMesh(float u0, float v0, float u1, float v1)
    {
        float hx = cw * 0.5f, hy = ch * 0.5f;
        Mesh m = new Mesh();
        m.vertices = new[]
        {
            new Vector3(-hx, -hy, 0), new Vector3(-hx, hy, 0),
            new Vector3(hx, hy, 0),   new Vector3(hx, -hy, 0)
        };
        m.uv = new[]
        {
            new Vector2(u0, v0), new Vector2(u0, v1),
            new Vector2(u1, v1), new Vector2(u1, v0)
        };
        m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        m.RecalculateBounds();
        m.RecalculateNormals();
        return m;
    }

    Material MakeMaterial()
    {
        Material m;
        if (pieceMaterial != null)
        {
            m = new Material(pieceMaterial);
        }
        else
        {
            Shader sh = Shader.Find("Universal Render Pipeline/Unlit");
            if (sh == null) sh = Shader.Find("Unlit/Texture");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            m = new Material(sh);
        }
        Texture t = image.texture;
        if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", t);
        if (m.HasProperty("_MainTex")) m.SetTexture("_MainTex", t);
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", Color.white);
        return m;
    }

    void Cleanup()
    {
        if (root != null) Destroy(root.gameObject);
        root = null;
        foreach (Mesh m in meshes) if (m != null) Destroy(m);
        meshes.Clear();
        if (runtimeMat != null) Destroy(runtimeMat);
        runtimeMat = null;
        grid = null;
        built = false;
    }

    // ================================================================= Layout helpers
    Vector3 CellPos(int r, int c)
    {
        return new Vector3(-boardW * 0.5f + (c + 0.5f) * cw,
                            boardH * 0.5f - (r + 0.5f) * ch,
                           -frontOffset);
    }

    void PlaceAll()
    {
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < columns; c++)
            {
                Piece p = grid[r, c];
                p.tr.localPosition = CellPos(r, c);
                p.tr.localRotation = Quaternion.Euler(0f, 0f, -90f * p.turns);
            }
    }

    // ================================================================= Logic
    // dir: +1 = right (row) / down (column), -1 = left / up. Wraps around.
    void ScrollLogic(bool isRow, int index, int dir)
    {
        int n = isRow ? columns : rows;
        Piece[] line = new Piece[n];
        for (int i = 0; i < n; i++) line[i] = isRow ? grid[index, i] : grid[i, index];
        for (int i = 0; i < n; i++)
        {
            int ni = (i + dir + n) % n;
            if (isRow) grid[index, ni] = line[i]; else grid[ni, index] = line[i];
        }
    }

    bool CheckSolved()
    {
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < columns; c++)
            {
                Piece p = grid[r, c];
                if (p.homeRow != r || p.homeCol != c || (p.turns & 3) != 0) return false;
            }
        return true;
    }

    /// <summary>Backwards shuffle: random reversible moves applied to the solved board.</summary>
    void Shuffle()
    {
        int moves = shuffleMoves != null && shuffleMoves.Length > (int)currentDifficulty
            ? shuffleMoves[(int)currentDifficulty]
            : 10;
        moves = Mathf.Max(1, moves);

        bool hasLast = false, lastRow = false; int lastIndex = -1, lastDir = 0;

        int guard = 0;
        int done = 0;
        while ((done < moves || CheckSolved()) && guard++ < moves + 50)
        {
            if (rotationEnabled && Random.value < rotateShuffleChance)
            {
                Piece p = grid[Random.Range(0, rows), Random.Range(0, columns)];
                int options = 4 / rotStep - 1;                  // 3 (90 deg) or 1 (180 deg)
                p.turns += rotStep * Random.Range(1, options + 1);
                hasLast = false;
            }
            else
            {
                bool isRow = Random.value < 0.5f;
                int idx = Random.Range(0, isRow ? rows : columns);
                int dir = Random.value < 0.5f ? 1 : -1;

                // don't immediately undo the previous move
                if (hasLast && lastRow == isRow && lastIndex == idx && lastDir == -dir) continue;

                ScrollLogic(isRow, idx, dir);
                hasLast = true; lastRow = isRow; lastIndex = idx; lastDir = dir;
            }
            done++;
        }
    }

    // ================================================================= Input helpers
    bool TryGetCell(Vector2 screenPos, out int row, out int col, out float offX, out float offY)
    {
        row = col = -1; offX = offY = 0f;
        if (root == null) return false;

        Camera c = cam != null ? cam : Camera.main;
        if (c == null) return false;

        Ray ray = c.ScreenPointToRay(screenPos);
        Plane plane = new Plane(root.forward, root.position);
        float d;
        if (!plane.Raycast(ray, out d)) return false;

        Vector3 local = root.InverseTransformPoint(ray.GetPoint(d));
        float fx = (local.x + boardW * 0.5f) / cw;
        float fy = (boardH * 0.5f - local.y) / ch;
        if (fx < 0f || fy < 0f || fx >= columns || fy >= rows) return false;

        col = (int)fx;
        row = (int)fy;
        offX = fx - col - 0.5f;         // -0.5 .. 0.5, +x right
        offY = -(fy - row - 0.5f);      // -0.5 .. 0.5, +y up
        return true;
    }

    void HandleTap(int r, int c, float offX, float offY)
    {
        bool left = c == 0, right = c == columns - 1;
        bool top = r == 0, bottom = r == rows - 1;
        bool hEdge = left || right, vEdge = top || bottom;

        if (!hEdge && !vEdge)
        {
            // interior piece
            if (rotationEnabled) RotateCell(r, c);
            return;
        }

        bool horizontal;
        if (hEdge && vEdge) horizontal = Mathf.Abs(offX) > Mathf.Abs(offY);   // corner
        else horizontal = hEdge;

        int dir = horizontal ? (left ? 1 : -1) : (top ? 1 : -1);
        if (invertDirection) dir = -dir;

        StartCoroutine(ScrollAnim(horizontal, horizontal ? r : c, dir));
    }

    void RotateCell(int r, int c)
    {
        if (!rotationEnabled || busy || solved) return;
        StartCoroutine(RotateAnim(grid[r, c], rotStep));
    }

    // ================================================================= Animation
    IEnumerator ScrollAnim(bool isRow, int index, int dir)
    {
        busy = true;
        Play(moveSound);

        int n = isRow ? columns : rows;
        Piece[] pcs = new Piece[n];
        for (int i = 0; i < n; i++) pcs[i] = isRow ? grid[index, i] : grid[i, index];

        ScrollLogic(isRow, index, dir);

        Vector3[] from = new Vector3[n];
        Vector3[] to = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            int ni = (i + dir + n) % n;
            from[i] = pcs[i].tr.localPosition;
            to[i] = isRow ? CellPos(index, ni) : CellPos(ni, index);
            bool wraps = (i + dir < 0) || (i + dir >= n);
            if (wraps)
            {
                // the wrapping piece travels the long way, hidden behind the others
                from[i].z = -frontOffset + travelDepth;
                to[i].z = -frontOffset + travelDepth;
                pcs[i].tr.localPosition = from[i];
            }
        }

        float t = 0f;
        float dur = Mathf.Max(0.0001f, slideTime);
        while (t < 1f)
        {
            t += Time.deltaTime / dur;
            float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
            for (int i = 0; i < n; i++)
                pcs[i].tr.localPosition = Vector3.Lerp(from[i], to[i], e);
            yield return null;
        }

        PlaceAll();
        busy = false;
        AfterMove();
    }

    IEnumerator RotateAnim(Piece p, int steps)
    {
        busy = true;
        Play(moveSound);

        float a0 = -90f * p.turns;
        p.turns += steps;
        float a1 = -90f * p.turns;

        float t = 0f;
        float dur = Mathf.Max(0.0001f, rotateTime);
        while (t < 1f)
        {
            t += Time.deltaTime / dur;
            float e = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(t));
            p.tr.localRotation = Quaternion.Euler(0f, 0f, Mathf.Lerp(a0, a1, e));
            yield return null;
        }

        PlaceAll();
        busy = false;
        AfterMove();
    }

    void AfterMove()
    {
        if (!solved && CheckSolved()) StartCoroutine(SolveRoutine());
    }

    IEnumerator SolveRoutine()
    {
        solved = true;
        busy = true;
        pressing = false;

        if (solveDelay > 0f) yield return new WaitForSeconds(solveDelay);

        Play(winSound);
        if (solvedBoolVarID >= 0) GlobalVariables.SetBooleanValue(solvedBoolVarID, true);
        if (onSolvedActionList != null) onSolvedActionList.Interact();
        if (onSolvedCutscene != null) onSolvedCutscene.Interact();
        onSolved.Invoke();

        busy = false;
    }

    void Play(AudioClip clip)
    {
        if (clip != null && audioSource != null) audioSource.PlayOneShot(clip);
    }

    // ================================================================= Gizmos
    void OnDrawGizmosSelected()
    {
        if (targetQuad == null) return;
        Gizmos.color = Color.cyan;
        int R = Mathf.Max(2, rows), C = Mathf.Max(2, columns);
        for (int i = 0; i <= C; i++)
        {
            float x = -0.5f + (float)i / C;
            Gizmos.DrawLine(targetQuad.TransformPoint(new Vector3(x, -0.5f, 0)),
                            targetQuad.TransformPoint(new Vector3(x, 0.5f, 0)));
        }
        for (int j = 0; j <= R; j++)
        {
            float y = -0.5f + (float)j / R;
            Gizmos.DrawLine(targetQuad.TransformPoint(new Vector3(-0.5f, y, 0)),
                            targetQuad.TransformPoint(new Vector3(0.5f, y, 0)));
        }
    }
}
