using System.Collections;
using UnityEngine;
using System.Collections.Generic;
using AC;

/// <summary>
/// Rune Dial Puzzle για Adventure Creator.
///
/// - 9 tiles (sprites) που περιστρέφονται κατά 60° ανά κλικ (6 θέσεις: 0,60,120,180,240,300).
/// - Κάθε hotspot καλεί: SendMessage("RotateTile", index) με το index του tile (0-8).
/// - Δεν χρησιμοποιεί SetActive πουθενά -> τα AC hotspots/registration μένουν ανέπαφα.
/// - Όταν και τα 9 tiles φτάσουν στις μοίρες-στόχους, αλλάζει global variable + τρέχει ActionList.
/// </summary>
public class RotatingItemsManager : MonoBehaviour
{
    public AC.GameCamera25D MustActiveCamera;
    [Header("Tiles (visual transforms, 0-8)")]
    public Transform[] tiles = new Transform[9];

    [Header("Rotation")]
    [Tooltip("Degrees per click.")]
    public float stepDegrees = 60f;

    [Tooltip("true = (clockwise), false = (counterclockwise).")]
    public bool clockwise = true;

    public bool smoothRotation = true;

    [Tooltip("Speed of smooth rotation in degrees/second.")]
    public float rotationSpeed = 720f;

    [Header("Solution — Tile degrees")]
    [Tooltip("Target Degrees")]
    public List<int> targetDegrees = new List<int>();
    public int GlovalVariableStringIdForLoad = -1;
    private bool One = true;

    public enum VarType { Boolean, Integer }

    [Header("On Solved")]
    [Tooltip("ID of a Global Variable to Set")]
    public int SolvedGlobalVariableID = -1;


    public ActionList sceneActionListToRun;

    [Header("SFX")]
    public AudioSource sfxPlayer;

    public AudioClip hitSfx;
    public AudioClip winSfx;
    private void PlayWinSfx()
    {
        if (sfxPlayer == null || winSfx == null) return;
        sfxPlayer.PlayOneShot(winSfx);
    }

    [Tooltip("Randomize the pitch of the sound effect to avoid repetition.")]
    public bool randomizePitch = false;
    [Range(0f, 0.2f)] public float pitchVariance = 0.05f;

    private void PlayHitSfx()
    {
        if (sfxPlayer == null || hitSfx == null) return;

        if (randomizePitch)
            sfxPlayer.pitch = 1f + Random.Range(-pitchVariance, pitchVariance);
        else
            sfxPlayer.pitch = 1f;

        sfxPlayer.PlayOneShot(hitSfx);
    }


    // ---- runtime state ----
    private int[] steps;        // τρέχον βήμα ανά tile (0..positionsPerTile-1)
    private float[] currentZ;   // συνεχής τρέχουσα γωνία (για ομαλή, always-forward περιστροφή)
    private float[] targetZ;    // συνεχής γωνία-στόχος
    private bool[] rotating;

    void Awake()
    {
        InitState(); 
    }

    private void InitState()
    {
        int n = tiles.Length;
        steps = new int[n];
        currentZ = new float[n];
        targetZ = new float[n];
        rotating = new bool[n];

        for (int i = 0; i < n; i++)
        {
            steps[i] = 0;
            currentZ[i] = 0f;
            targetZ[i] = 0f;
            SetZ(i, 0f); // όλα ξεκινούν στις 0 μοίρες
        }
    }

    public void ReInit()
    {
        // Reset all steps
        for (int i = 0; i < tiles.Length; i++)
        {
            steps[i] = 0;
            currentZ[i] = 0f;
            targetZ[i] = 0f;
            SetZ(i, 0f); // όλα ξεκινούν στις 0 μοίρες
        }
    }

    /// <summary>
    /// Καλείται από τα hotspots: SendMessage("RotateTile", <index 0-8>).
    /// </summary>
    public void RotateTile(int index)
    {
        if (MustActiveCamera == null || KickStarter.mainCamera.attachedCamera != MustActiveCamera) return;

        if (One)
        {
            One = false;
            if (GlovalVariableStringIdForLoad >= 0)
            {
                string globalVariableValue = GlobalVariables.GetStringValue(GlovalVariableStringIdForLoad);
                if (globalVariableValue != null)
                {
                    // This is for example 90,180,270,0,60,120,240,300, comma separated string of 9 values
                    string[] values = globalVariableValue.Split(',');
                    // Load them into the targetDegrees array
                    targetDegrees.Clear();
                    foreach (string value in values)
                    {
                        if (int.TryParse(value.Trim(), out int degree))
                        {
                            targetDegrees.Add(degree);
                        }
                        else
                        {
                            Debug.LogWarning($"[RotatingItemsManager] Invalid degree value in global variable: {value}");
                            targetDegrees.Add(0); // default to 0 if parsing fails
                        }
                    }

                }
            }
        }
        if (AC.GlobalVariables.GetBooleanValue(SolvedGlobalVariableID)) return;
        if (steps == null) InitState();

        if (index < 0 || index >= tiles.Length || tiles[index] == null)
        {
            Debug.LogWarning($"[RotatingItemsManager] Άκυρο tile index: {index}");
            return;
        }

        PlayHitSfx();

        float dir = clockwise ? -1f : 1f;

        int positionsPerTile = Mathf.RoundToInt(360f / stepDegrees);

        steps[index] = (steps[index] + 1) % positionsPerTile;
        targetZ[index] += dir * stepDegrees;

        if (smoothRotation)
        {
            if (!rotating[index]) StartCoroutine(RotateRoutine(index));
        }
        else
        {
            currentZ[index] = targetZ[index];
            SetZ(index, currentZ[index]);
        }

        CheckSolution();
    }

    private IEnumerator RotateRoutine(int index)
    {
        rotating[index] = true;

        while (Mathf.Abs(currentZ[index] - targetZ[index]) > 0.01f)
        {
            currentZ[index] = Mathf.MoveTowards(currentZ[index], targetZ[index], rotationSpeed * Time.deltaTime);
            SetZ(index, currentZ[index]);
            yield return null;
        }

        currentZ[index] = targetZ[index];
        SetZ(index, currentZ[index]);
        rotating[index] = false;
    }

    private void SetZ(int index, float z)
    {
        Transform t = tiles[index];
        if (t == null) return;
        Vector3 e = t.localEulerAngles;
        e.z = z;
        t.localEulerAngles = e;
    }

    private void CheckSolution()
    {
        if (AC.GlobalVariables.GetBooleanValue(SolvedGlobalVariableID)) return;
        int positionsPerTile = Mathf.RoundToInt(360f / stepDegrees);

        for (int i = 0; i < tiles.Length; i++)
        {
            int targetStep = Mathf.RoundToInt(targetDegrees[i] / stepDegrees) % positionsPerTile;
            if (targetStep < 0) targetStep += positionsPerTile;

            if (steps[i] != targetStep) return; // δεν έχει λυθεί ακόμα
        }

        OnSolved();
    }

    private void OnSolved()
    {
        PlayWinSfx();
        // 2) Run ActionList (προτεραιότητα στο scene ActionList)
        if (sceneActionListToRun != null)
            sceneActionListToRun.Interact();

        Debug.Log("[RotatingItemsManager] Λύθηκε! ✔");
        ResetPuzzle();
        AC.GlobalVariables.SetBooleanValue(SolvedGlobalVariableID, true);
    }

    /// <summary>Προαιρετικό reset (π.χ. από κουμπί ή ActionList).</summary>
    public void ResetPuzzle()
    {
        InitState();
    }
}
