using System;
using UnityEngine;

/// <summary>
/// Detects chest compressions from the VR hands. When the hands are on the chest
/// target, a push down of at least <see cref="countThreshold"/> followed by a return
/// toward the start height counts as one compression, with its depth and recoil.
/// Pressing a trigger with a hand on the chest also counts (no depth), and Space
/// still works on desktop through CPRSession.
/// </summary>
public class CPRCompressionDetector : MonoBehaviour
{
    public static CPRCompressionDetector Instance { get; private set; }

    [Header("Chest zone")]
    public Transform chestTarget;
    public float placementRadius = 0.14f;
    public float maxHeightAboveChest = 0.20f;
    public float maxDepthBelowChest = 0.16f;
    public bool requireBothHands = true;

    [Header("Compression detection")]
    [Tooltip("Downward travel (m) needed before a push counts.")]
    public float countThreshold = 0.025f;
    [Tooltip("How close (m) to the start height counts as full recoil.")]
    public float recoilTolerance = 0.012f;
    [Tooltip("Multiplier from hand travel to reported chest depth.")]
    public float depthScale = 1f;
    public bool triggerFallback = true;
    [Tooltip("With the XR Interaction Simulator: one hand on the chest is enough, the zone is larger, " +
             "and every Space (trigger toggle) counts as a compression.")]
    public bool simulatorAssist = true;
    public bool haptics = true;

    [Header("Chest marker feedback")]
    public Color idleColor = new Color(0.85f, 0.2f, 0.14f);
    public Color handsOnColor = new Color(0.95f, 0.75f, 0.15f);
    public Color goodDepthColor = new Color(0.2f, 0.85f, 0.35f);

    public event Action<float, bool> CompressionDetected; // depth (m, -1 unknown), full recoil

    public bool LeftOnChest { get; private set; }
    public bool RightOnChest { get; private set; }
    public bool HandsOnChest => requireBothHands && !Assisted ? LeftOnChest && RightOnChest : LeftOnChest || RightOnChest;
    public bool Assisted { get; private set; }
    public float CurrentDepth { get; private set; }
    public Vector3 ChestPosition => chestTarget != null ? chestBase : transform.position;
    public CPRHand LeftHand { get; private set; }
    public CPRHand RightHand { get; private set; }

    private Vector3 chestBase;
    private Vector3 markerLocalBase;
    private Renderer markerRenderer;
    private bool wasOnChest;
    private float topY;
    private bool down;
    private bool rising;
    private float maxDepth;
    private float minSinceRise;
    private bool prevTriggerL, prevTriggerR;

    private void Awake()
    {
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Start()
    {
        if (chestTarget == null) chestTarget = CPRPatient.FindChest();
        Assisted = simulatorAssist && CPRVRUI.SimulatorMode;
        if (Assisted) Debug.Log("[CPR] Simulator mode: one hand on the chest is enough, and each Space tap near the chest is a compression.");
        if (chestTarget != null)
        {
            chestBase = chestTarget.position;
            markerLocalBase = chestTarget.localPosition;
            markerRenderer = chestTarget.GetComponent<Renderer>();
            if (markerRenderer != null) markerRenderer.material.color = idleColor;
        }
    }

    private void Update()
    {
        if (chestTarget == null) return;
        FindHands();

        LeftOnChest = IsOnChest(LeftHand);
        RightOnChest = IsOnChest(RightHand);

        TrackPush();
        TrackTriggers();
        UpdateMarker();
    }

    private void FindHands()
    {
        if (LeftHand != null && RightHand != null) return;
        foreach (CPRHand h in CPRHand.All)
        {
            if (h.side == CPRHand.Side.Left) LeftHand = h; else RightHand = h;
        }
    }

    private bool IsOnChest(CPRHand hand)
    {
        if (hand == null || hand.PalmPoint == null || !hand.isActiveAndEnabled) return false;
        Vector3 p = hand.PalmPoint.position;
        Vector3 flat = p - chestBase; float dy = flat.y; flat.y = 0f;
        float radius = Assisted ? placementRadius * 1.5f : placementRadius;
        return flat.magnitude <= radius && dy <= maxHeightAboveChest && dy >= -maxDepthBelowChest;
    }

    private float HandHeight()
    {
        float sum = 0f; int n = 0;
        if (LeftOnChest) { sum += LeftHand.PalmPoint.position.y; n++; }
        if (RightOnChest) { sum += RightHand.PalmPoint.position.y; n++; }
        return n > 0 ? sum / n : 0f;
    }

    private void TrackPush()
    {
        bool on = HandsOnChest;
        if (!on)
        {
            wasOnChest = false; down = false; rising = false; CurrentDepth = 0f;
            return;
        }

        float y = HandHeight();
        if (!wasOnChest) { topY = y; down = false; rising = false; wasOnChest = true; }

        if (!down)
        {
            // Follow the hands up instantly, and down slowly so a lowered resting height is accepted.
            topY = y > topY ? y : Mathf.Max(y, topY - 0.04f * Time.deltaTime);
            float d = topY - y;
            CurrentDepth = Mathf.Max(0f, d);
            if (d >= countThreshold) { down = true; rising = false; maxDepth = d; }
            return;
        }

        float depth = Mathf.Max(0f, topY - y);
        CurrentDepth = depth;
        if (depth > maxDepth) { maxDepth = depth; rising = false; }

        if (depth <= recoilTolerance)
        {
            Complete(maxDepth, true);
            down = false; rising = false;
            topY = Mathf.Max(topY, y);
            return;
        }

        // Incomplete recoil: the hands came part way up and are pushing again.
        if (!rising && depth < maxDepth - countThreshold * 0.6f) { rising = true; minSinceRise = depth; }
        if (rising)
        {
            minSinceRise = Mathf.Min(minSinceRise, depth);
            if (depth > minSinceRise + countThreshold * 0.6f)
            {
                Complete(maxDepth, false);
                rising = false; maxDepth = depth;
            }
        }
    }

    private void TrackTriggers()
    {
        if (!triggerFallback) return;
        // Controller trigger only: on a tracked hand "Trigger" is a pinch, which interlocked fingers can fake.
        bool l = LeftHand != null && !LeftHand.IsHandTracked && LeftHand.Trigger > 0.75f;
        bool r = RightHand != null && !RightHand.IsHandTracked && RightHand.Trigger > 0.75f;
        bool near = LeftOnChest || RightOnChest;
        // Real controllers: count the press. Simulator: Space toggles the trigger, so count every change.
        bool pressed = Assisted
            ? near && (l != prevTriggerL || r != prevTriggerR)
            : near && ((l && !prevTriggerL) || (r && !prevTriggerR));
        prevTriggerL = l; prevTriggerR = r;
        if (pressed && !down) Complete(-1f, true);
    }

    private void Complete(float rawDepth, bool fullRecoil)
    {
        float depth = rawDepth >= 0f ? rawDepth * depthScale : -1f;
        if (haptics)
        {
            if (LeftHand != null) LeftHand.Pulse(0.35f, 0.05f);
            if (RightHand != null) RightHand.Pulse(0.35f, 0.05f);
        }
        CPRSession session = CPRSession.Instance;
        if (session != null && session.IsActive) session.RegisterCompression(depth, fullRecoil);
        CompressionDetected?.Invoke(depth, fullRecoil);
    }

    private void UpdateMarker()
    {
        float dip = Mathf.Clamp(CurrentDepth * depthScale, 0f, 0.07f);
        if (float.IsNaN(dip)) dip = 0f;
        Vector3 localDown = chestTarget.parent != null ? chestTarget.parent.InverseTransformDirection(Vector3.down) : Vector3.down;
        chestTarget.localPosition = markerLocalBase + localDown * dip;

        if (markerRenderer == null) return;
        Color c = idleColor;
        if (HandsOnChest)
            c = dip >= CPRSession.TargetDepthMin ? goodDepthColor : handsOnColor;
        else if (LeftOnChest || RightOnChest)
            c = Color.Lerp(idleColor, handsOnColor, 0.5f);
        markerRenderer.material.color = c;
    }
}
