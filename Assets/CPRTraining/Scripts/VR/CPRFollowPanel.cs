using System.Collections;
using UnityEngine;

/// <summary>
/// Keeps a world-space panel in view. It stays still while the player looks around a
/// little, then glides back in front of them when they look away (a "lazy follow").
/// The panel sits a little above the centre of view so it doesn't cover the patient,
/// always faces the player and never sinks into the floor.
/// </summary>
public class CPRFollowPanel : MonoBehaviour
{
    public bool follow = true;
    [Tooltip("Distance from the eyes (m).")]
    public float distance = 0.9f;
    [Tooltip("How far above the centre of view the panel sits (degrees).")]
    public float aboveGaze = 20f;
    [Tooltip("Limits on how far up/down the panel may go (degrees from horizontal).")]
    public float minElevation = -40f, maxElevation = 25f;
    [Tooltip("Start moving when the panel is this far (degrees) from where it should be.")]
    public float startFollowAngle = 26f;
    [Tooltip("Stop moving when within this many degrees.")]
    public float stopFollowAngle = 3f;
    public float smoothTime = 0.3f;
    public float minHeightAboveFloor = 0.45f;
    [Tooltip("Draw the panel over the scene so the patient model can't hide it.")]
    public bool renderOnTop = true;

    [Header("Keep clear of objects")]
    [Tooltip("Objects (and their children) the panel must stay away from and must not hide from view.")]
    public Transform[] avoid;
    [Tooltip("Minimum gap (m) between the panel and any of those objects.")]
    public float clearance = 0.25f;
    [Tooltip("Extra angle (degrees) kept between the panel and the objects in the player's view.")]
    public float viewMargin = 4f;
    [Tooltip("Objects larger than this (m) only keep the physical gap; they don't push the panel out of the line of sight (e.g. a table).")]
    public float largeObjectSize = 0.6f;

    /// <summary>Tell the panel which objects to keep clear of (pass none to clear).</summary>
    public void AvoidObjects(params Transform[] roots)
    {
        avoid = roots;
        nextClearCheck = 0f;
    }

    public static CPRFollowPanel Attach(GameObject panel, float distance, float aboveGaze)
    {
        var f = panel.GetComponent<CPRFollowPanel>();
        if (f == null) f = panel.AddComponent<CPRFollowPanel>();
        f.distance = distance * DesktopScale;
        f.aboveGaze = aboveGaze * DesktopLift;
        return f;
    }

    /// <summary>
    /// Panel distances are tuned for a headset. On a flat desktop screen (no headset, e.g. the
    /// XR Interaction Simulator) the same panel covers far fewer pixels, so text gets tiny; bring
    /// panels closer there so they stay readable. 1 when a headset is running.
    /// </summary>
    public static float DesktopScale => UnityEngine.XR.XRSettings.isDeviceActive ? 1f : 0.8f;

    /// <summary>
    /// On a flat screen a panel raised well above eye level gets cut off at the top and skewed by
    /// perspective, so desktop keeps panels close to eye level. 1 when a headset is running.
    /// </summary>
    public static float DesktopLift => UnityEngine.XR.XRSettings.isDeviceActive ? 1f : 0.3f;

    private bool moving;
    private Vector3 velocity;
    private float floorY;
    private bool parked;
    private Vector3 parkRequest;
    private Vector3 parkTargetCache;
    private float nextClearCheck;
    private readonly System.Collections.Generic.List<Bounds> avoidBounds = new System.Collections.Generic.List<Bounds>();

    private IEnumerator Start()
    {
        floorY = CPRPatient.FloorHeight();
        if (renderOnTop) ApplyOnTopMaterial();
        // Wait for the rig to be placed beside the patient, then appear in front of the player.
        float t = 0f;
        while (t < 1.5f && (CPRRigPlacer.Instance == null || !CPRRigPlacer.Instance.HasPlaced)) { t += Time.deltaTime; yield return null; }
        yield return null;
        Snap();
    }

    /// <summary>Jump straight to the follow position (used on start and Recenter).</summary>
    public void Snap()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        if (!TryGetTarget(cam, out Vector3 target)) return;
        transform.position = KeepClear(cam, target);
        velocity = Vector3.zero;
        moving = false;
        parked = false;
        Face(cam, 1f);
    }

    private void ApplyOnTopMaterial()
    {
        var mat = new Material(Canvas.GetDefaultCanvasMaterial()) { name = "UI On Top" };
        mat.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
        foreach (var g in GetComponentsInChildren<UnityEngine.UI.Graphic>(true))
        {
            // TextMeshPro text uses its own SDF shader: give it an on-top copy of its font material instead.
            if (g is TMPro.TMP_Text t) { CPRText.DrawOnTop(t); continue; }
            if (g.material == g.defaultMaterial) g.material = mat;
        }
    }

    public void SetFollow(bool on)
    {
        follow = on;
        if (on) { moving = true; parked = false; }
    }

    /// <summary>Stops following and parks the panel at a fixed spot, facing the player.</summary>
    public void Park(Vector3 position)
    {
        follow = false;
        moving = false;
        velocity = Vector3.zero;
        parked = true;
        parkRequest = position;
        Camera cam = Camera.main;
        transform.position = cam != null ? KeepClear(cam, position) : position;
        parkTargetCache = transform.position;
        if (cam != null) Face(cam, 1f);
    }

    private void LateUpdate()
    {
        Camera cam = Camera.main;
        if (cam == null) return;
        var canvas = GetComponent<Canvas>();
        if (canvas != null && canvas.worldCamera != cam) canvas.worldCamera = cam;
        if (!follow)
        {
            // A parked panel still moves out of the way if objects come close or would be hidden
            // behind it (for example an item being carried across the table).
            if (parked && HasAvoid)
            {
                if (Time.time >= nextClearCheck)
                {
                    nextClearCheck = Time.time + 0.3f;
                    parkTargetCache = KeepClear(cam, parkRequest);
                    if ((parkTargetCache - transform.position).sqrMagnitude > 0.0004f) moving = true;
                }
                if (moving)
                {
                    transform.position = Vector3.SmoothDamp(transform.position, parkTargetCache, ref velocity, smoothTime);
                    if ((transform.position - parkTargetCache).sqrMagnitude < 0.0001f) moving = false;
                }
                Face(cam, 1f - Mathf.Exp(-10f * Time.deltaTime));
            }
            return;
        }
        if (!TryGetTarget(cam, out Vector3 target)) return;
        if (HasAvoid)
        {
            bool refresh = Time.time >= nextClearCheck;
            if (refresh) nextClearCheck = Time.time + 0.3f;
            target = KeepClear(cam, target, refresh);
        }

        Vector3 eye = cam.transform.position;
        float angle = Vector3.Angle(target - eye, transform.position - eye);
        float distanceError = Mathf.Abs(Vector3.Distance(eye, transform.position) - distance);

        if (!moving && (angle > startFollowAngle || distanceError > 0.35f)) moving = true;
        if (moving)
        {
            transform.position = Vector3.SmoothDamp(transform.position, target, ref velocity, smoothTime);
            if (angle < stopFollowAngle && distanceError < 0.03f) moving = false;
        }
        Face(cam, 1f - Mathf.Exp(-10f * Time.deltaTime));
    }

    private bool TryGetTarget(Camera cam, out Vector3 target)
    {
        Transform c = cam.transform;
        Vector3 fwd = c.forward;
        target = transform.position;
        if (!CPRVRUI.IsFinite(c.position) || !CPRVRUI.IsFinite(fwd)) return false;

        Vector3 flat = new Vector3(fwd.x, 0f, fwd.z);
        if (flat.sqrMagnitude < 0.0001f) flat = new Vector3(c.up.x, 0f, c.up.z); // looking straight down/up
        if (flat.sqrMagnitude < 0.0001f) return false;
        flat.Normalize();

        float gazeElevation = Mathf.Asin(Mathf.Clamp(fwd.y, -1f, 1f)) * Mathf.Rad2Deg;
        float elevation = Mathf.Clamp(gazeElevation + aboveGaze, minElevation, maxElevation) * Mathf.Deg2Rad;
        Vector3 dir = flat * Mathf.Cos(elevation) + Vector3.up * Mathf.Sin(elevation);

        target = c.position + dir * distance;
        target.y = Mathf.Max(target.y, floorY + minHeightAboveFloor);
        return true;
    }

    private bool HasAvoid
    {
        get
        {
            if (avoid == null) return false;
            foreach (Transform t in avoid) if (t != null) return true;
            return false;
        }
    }

    private void RefreshAvoidBounds()
    {
        avoidBounds.Clear();
        if (avoid == null) return;
        foreach (Transform root in avoid)
        {
            if (root == null || !root.gameObject.activeInHierarchy) continue;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>())
            {
                if (!r.enabled || r.transform.IsChildOf(transform)) continue;
                if (r is ParticleSystemRenderer || r is LineRenderer || r is TrailRenderer) continue;
                avoidBounds.Add(r.bounds);
            }
        }
    }

    /// <summary>Half the panel's diagonal in metres (used as its radius).</summary>
    private float PanelRadius()
    {
        var rt = transform as RectTransform;
        if (rt == null) return 0.3f;
        Vector2 size = Vector2.Scale(rt.rect.size, new Vector2(transform.lossyScale.x, transform.lossyScale.y));
        return 0.5f * size.magnitude;
    }

    /// <summary>
    /// True when the panel at p keeps at least 'clearance' from every object and doesn't
    /// cover any (small) object in the player's view.
    /// </summary>
    private bool IsClear(Vector3 eye, Vector3 p, float radius)
    {
        float panelDist = Vector3.Distance(eye, p);
        float panelAngle = Mathf.Atan2(radius, Mathf.Max(0.05f, panelDist)) * Mathf.Rad2Deg;
        foreach (Bounds b in avoidBounds)
        {
            Bounds grown = b;
            grown.Expand(2f * (clearance + radius * 0.5f));
            if (grown.Contains(p)) return false;                                   // physically too close

            if (b.size.magnitude > largeObjectSize) continue;                      // furniture: gap only
            float objDist = Vector3.Distance(eye, b.center);
            if (panelDist > objDist + b.extents.magnitude) continue;              // panel is behind it
            float objAngle = Mathf.Atan2(b.extents.magnitude, Mathf.Max(0.05f, objDist)) * Mathf.Rad2Deg;
            float between = Vector3.Angle(b.center - eye, p - eye);
            if (between < objAngle + panelAngle * 0.85f + viewMargin) return false; // would hide it
        }
        return true;
    }

    /// <summary>
    /// Moves a wanted panel position up (and, if needed, further away) until it's clear of the
    /// objects in 'avoid'. Returns the position unchanged when there's nothing to avoid.
    /// </summary>
    private Vector3 KeepClear(Camera cam, Vector3 wanted, bool refresh = true)
    {
        if (!HasAvoid) return wanted;
        if (refresh) RefreshAvoidBounds();
        if (avoidBounds.Count == 0) return wanted;

        Vector3 eye = cam.transform.position;
        float radius = PanelRadius();
        Vector3 d = wanted - eye;
        float dist = Mathf.Max(0.3f, d.magnitude);
        Vector3 flat = new Vector3(d.x, 0f, d.z);
        if (flat.sqrMagnitude < 0.0001f) flat = new Vector3(cam.transform.forward.x, 0f, cam.transform.forward.z);
        if (flat.sqrMagnitude < 0.0001f) return wanted;
        flat.Normalize();
        float elevation = Mathf.Asin(Mathf.Clamp(d.y / dist, -1f, 1f)) * Mathf.Rad2Deg;

        Vector3 p = wanted;
        for (int i = 0; i < 16; i++)
        {
            if (IsClear(eye, p, radius)) return p;
            elevation += 4f;
            if (elevation > 55f) { elevation = 55f; dist += 0.25f; }   // too high to read comfortably: step back instead
            float e = elevation * Mathf.Deg2Rad;
            p = eye + (flat * Mathf.Cos(e) + Vector3.up * Mathf.Sin(e)) * dist;
        }
        return p;
    }

    private void Face(Camera cam, float blend)
    {
        Vector3 look = transform.position - cam.transform.position;
        if (look.sqrMagnitude < 0.0001f) return;
        Quaternion want = Quaternion.LookRotation(look.normalized, Vector3.up);
        transform.rotation = Quaternion.Slerp(transform.rotation, want, Mathf.Clamp01(blend));
    }
}
