using UnityEngine;
using UnityEngine.InputSystem;
using AC;
using System.Collections.Generic;

/// <summary>
/// Lever combination puzzle for Unity + Adventure Creator.
///
/// N levers, each cycling through M states (one texture per state).
/// The levers are created at runtime as children of this (empty) GameObject,
/// laid out side by side along the object's local X axis. Each lever gets a
/// collider and a real AC Hotspot element (with an EMPTY label, via SetName).
/// Clicking a lever advances its state (0 -> 1 -> ... -> M-1 -> 0) and plays a sound.
/// When every lever matches the winning combo, an Adventure Creator ActionList is run.
///
/// Clicks are resolved by the manager itself (own raycast), so no per-hotspot
/// interaction/ActionList wiring is needed - only the win ActionList.
///
/// Usage: drop on an empty GameObject, orient it so its +Z faces the camera,
/// fill in the textures, the winning combo and the win ActionList.
/// </summary>
[AddComponentMenu("Adventure Creator/Custom/Lever Puzzle Manager")]
public class LeverPuzzleManager : MonoBehaviour
{
    public AC.GameCamera25D MustActiveCamera;
    [Header("Levers")]
    [Tooltip("Number of levers (N).")]
    public int numLevers = 3;

    [Tooltip("One texture per state (M). Element 0 = state 0. Every lever cycles through these in order.")]
    public Texture2D[] stateTextures;

    [Tooltip("Winning state of each lever, in order. Length must equal numLevers; each value in 0..M-1.")]
    public List<int> winningCombo = new List<int>();
    public int WinningVariableID = 0;
    private bool One = true;

    [Header("Dimension")]
    [Tooltip("True for a 3D scene (BoxCollider + 3D raycast). False for 2D (BoxCollider2D + 2D overlap).")]
    public bool use3D = true;

    [Tooltip("3D only: thickness of the lever's box collider along Z.")]
    public float colliderDepth = 0.1f;

    [Tooltip("3D only: which layers the click raycast may hit.")]
    public LayerMask clickRaycastMask = ~0;

    [Header("Layout")]
    [Tooltip("Horizontal distance between levers, in world units (along this object's local X).")]
    public float leverSpacing = 1.5f;

    [Tooltip("Pixels per unit used to size the lever sprites. Higher = smaller on screen.")]
    public float pixelsPerUnit = 100f;

    [Tooltip("Sorting order of the lever sprites (raise it so they sit above the background).")]
    public int sortingOrder = 100;

    [Tooltip("Optional sorting layer name for the lever sprites. Leave empty for the default layer.")]
    public string sortingLayerName = "";

    [Header("Audio")]
    [Tooltip("Played every time a lever moves.")]
    public AudioClip moveSound;

    [Range(0f, 1f)]
    public float moveVolume = 1f;

    [Tooltip("Optional: your own AudioSource (e.g. routed to your SFX mixer group). If empty, one is created automatically on this object.")]
    public AudioSource sfxSource;

    [Header("On Win")]
    [Tooltip("Scene-based ActionList (Cutscene) to run when the winning combo is reached.")]
    public Cutscene onWinCutscene;

    [Tooltip("Asset-based ActionList to run when solved (used only if no Cutscene is assigned above).")]
    public ActionListAsset onWinAsset;

    public int GlobalVariableIDSolved = -1;

    [Header("Setup")]
    [Tooltip("Build the levers automatically when the scene starts.")]
    public bool buildOnStart = true;

    [Tooltip("If true, levers only respond during normal AC gameplay (ignored during cutscenes, menus, etc).")]
    public bool onlyDuringGameplay = true;

    // ---- Runtime ----
    private int[] currentStates;
    private SpriteRenderer[] leverRenderers;
    private Sprite[] stateSprites;
    private Camera cam;
    private bool built;

    void Start()
    {
        if (buildOnStart)
            Build();
    }

    /// <summary>Creates (or rebuilds) the lever objects, sprites and AC hotspots.</summary>
    public void Build()
    {
        if (!Validate())
            return;

        Clear();

        cam = Camera.main;

        // One sprite per state texture.
        stateSprites = new Sprite[stateTextures.Length];
        for (int s = 0; s < stateTextures.Length; s++)
        {
            Texture2D tex = stateTextures[s];
            stateSprites[s] = Sprite.Create(
                tex,
                new Rect(0f, 0f, tex.width, tex.height),
                new Vector2(0.5f, 0.5f),
                pixelsPerUnit);
        }

        currentStates = new int[numLevers];
        leverRenderers = new SpriteRenderer[numLevers];

        // Centre the row on this object's local origin.
        float totalWidth = (numLevers - 1) * leverSpacing;
        float startX = -totalWidth * 0.5f;

        for (int i = 0; i < numLevers; i++)
        {
            currentStates[i] = 0;

            GameObject lever = new GameObject("Lever_" + i);
            lever.transform.SetParent(transform, false);
            lever.transform.localPosition = new Vector3(startX + i * leverSpacing, 0f, 0f);
            lever.layer = gameObject.layer;

            SpriteRenderer sr = lever.AddComponent<SpriteRenderer>();
            sr.sprite = stateSprites[0];
            sr.sortingOrder = sortingOrder;
            if (!string.IsNullOrEmpty(sortingLayerName))
                sr.sortingLayerName = sortingLayerName;
            leverRenderers[i] = sr;

            // Collider (the physical hotspot area).
            Vector3 b = sr.sprite.bounds.size;
            if (use3D)
            {
                BoxCollider col = lever.AddComponent<BoxCollider>();
                col.size = new Vector3(b.x, b.y, Mathf.Max(0.01f, colliderDepth));
            }
            else
            {
                BoxCollider2D col2 = lever.AddComponent<BoxCollider2D>();
                col2.size = new Vector2(b.x, b.y);
            }

            // Real AC Hotspot, with an empty label.
            Hotspot hs = lever.AddComponent<Hotspot>();
            hs.SetName("", -1);
        }

        built = true;
    }

    void Update()
    {
        if (!built)
            return;
        if (MustActiveCamera == null || KickStarter.mainCamera.attachedCamera != MustActiveCamera) return;
        if (AC.GlobalVariables.GetIntegerValue(GlobalVariableIDSolved) > 0)
            return;
        if (onlyDuringGameplay && KickStarter.stateHandler != null && !KickStarter.stateHandler.IsInGameplay())
            return;

        Vector2 screenPos;
        if (!TryGetPress(out screenPos))
            return;

        if (cam == null)
            cam = Camera.main;
        if (cam == null)
            return;

        int idx = -1;

        if (use3D)
        {
            Ray ray = cam.ScreenPointToRay(screenPos);
            RaycastHit hitInfo;
            if (Physics.Raycast(ray, out hitInfo, Mathf.Infinity, clickRaycastMask))
                idx = IndexOf(hitInfo.collider.gameObject);
        }
        else
        {
            Vector2 world = cam.ScreenToWorldPoint(screenPos);
            Collider2D hit = Physics2D.OverlapPoint(world);
            if (hit != null)
                idx = IndexOf(hit.gameObject);
        }

        if (idx >= 0)
            OnLeverClicked(idx);
    }

    /// <summary>New Input System: left mouse click or touch press this frame.</summary>
    private static bool TryGetPress(out Vector2 screenPos)
    {
        screenPos = Vector2.zero;

        MouseOrTouch mouse = MouseOrTouch.current;
        if (mouse != null && mouse.leftButton.wasPressedThisFrame)
        {
            screenPos = mouse.position.ReadValue();
            return true;
        }

        Touchscreen touch = Touchscreen.current;
        if (touch != null && touch.primaryTouch.press.wasPressedThisFrame)
        {
            screenPos = touch.primaryTouch.position.ReadValue();
            return true;
        }

        return false;
    }

    private int IndexOf(GameObject go)
    {
        for (int i = 0; i < leverRenderers.Length; i++)
        {
            if (leverRenderers[i] != null && leverRenderers[i].gameObject == go)
                return i;
        }
        return -1;
    }

    private void OnLeverClicked(int index)
    {
        if (One)
        {
            if (WinningVariableID > 0)
            {
                int var = AC.GlobalVariables.GetIntegerValue(WinningVariableID);
                // This is a variable, for example, 1435 indicates index-1 of the winningCombo array, so we can set the lever to that state.
                if (var > 0)
                {
                    // Rebuild winningCombo
                    winningCombo.Clear();
                    string varStr = var.ToString();
                    for (int i = 0; i < varStr.Length; i++)
                    {
                        int digit = (int)char.GetNumericValue(varStr[i]);
                        winningCombo.Add(digit - 1);
                    }
                }
                else
                {
                    // Try also string like 0,1,2,3 comma separated
                    string var2 = AC.GlobalVariables.GetStringValue(WinningVariableID);
                    if (var2 != null)
                    {
                        // Process the string value
                        winningCombo.Clear();
                        string[] values = var2.Split(',');
                        foreach (string value in values)
                        {
                            if (int.TryParse(value.Trim(), out int digit))
                            {
                                winningCombo.Add(digit);
                            }
                        }
                    }
                }
            }
            One = false;
        }
        currentStates[index] = (currentStates[index] + 1) % stateSprites.Length;
        leverRenderers[index].sprite = stateSprites[currentStates[index]];

        PlayMoveSound();

        if (IsSolved())
            Win();
    }

    private bool IsSolved()
    {
        for (int i = 0; i < numLevers; i++)
        {
            if (currentStates[i] != winningCombo[i])
                return false;
        }
        return true;
    }

    private void Win()
    {
        if (onWinCutscene != null)
            onWinCutscene.Interact();
        else if (onWinAsset != null)
            AdvGame.RunActionListAsset(onWinAsset);
        else
            Debug.LogWarning("LeverPuzzleManager: puzzle solved but no win ActionList assigned.");

        ResetPuzzle(); // For replayability, reset the puzzle after winning.
        AC.GlobalVariables.SetIntegerValue(GlobalVariableIDSolved, AC.GlobalVariables.GetIntegerValue(2) + 1); // Difficulty value 
    }

    private void PlayMoveSound()
    {
        if (moveSound == null)
            return;

        if (sfxSource == null)
        {
            sfxSource = GetComponent<AudioSource>();
            if (sfxSource == null)
            {
                sfxSource = gameObject.AddComponent<AudioSource>();
                sfxSource.playOnAwake = false;
            }
        }

        // PlayOneShot: doesn't cut other sounds on the same source and respects its mixer group / spatial settings.
        sfxSource.PlayOneShot(moveSound, moveVolume);
    }

    /// <summary>Removes any previously built lever objects.</summary>
    public void Clear()
    {
        for (int i = transform.childCount - 1; i >= 0; i--)
        {
            Transform child = transform.GetChild(i);
            if (Application.isPlaying)
                Destroy(child.gameObject);
            else
                DestroyImmediate(child.gameObject);
        }
        built = false;
    }

    /// <summary>Resets every lever back to state 0 without rebuilding. Callable from AC.</summary>
    public void ResetPuzzle()
    {
        if (!built)
            return;
        for (int i = 0; i < numLevers; i++)
        {
            currentStates[i] = 0;
            leverRenderers[i].sprite = stateSprites[0];
        }
    }

    private bool Validate()
    { 
        if (stateTextures == null || stateTextures.Length == 0)
        {
            Debug.LogError("LeverPuzzleManager: assign at least one state texture (M).");
            return false;
        }
        for (int s = 0; s < stateTextures.Length; s++)
        {
            if (stateTextures[s] == null)
            {
                Debug.LogError("LeverPuzzleManager: state texture " + s + " is empty.");
                return false;
            }
        }
        if (numLevers < 1)
        {
            Debug.LogError("LeverPuzzleManager: numLevers (N) must be at least 1.");
            return false;
        }
        if (winningCombo == null || winningCombo.Count != numLevers)
        {
            Debug.LogError("LeverPuzzleManager: winningCombo length must equal numLevers (" + numLevers + ").");
            return false;
        }
        for (int i = 0; i < winningCombo.Count; i++)
        {
            if (winningCombo[i] < 0 || winningCombo[i] >= stateTextures.Length)
            {
                Debug.LogError("LeverPuzzleManager: winningCombo[" + i + "] = " + winningCombo[i] +
                               " is out of range (0.." + (stateTextures.Length - 1) + ").");
                return false;
            }
        }
        return true;
    }
}
