using System;
using System.Collections;
using Unity.XR.CoreUtils;
using UnityEngine;

/// <summary>
/// Puts the XR Origin where the player should start. In practice scenes the player
/// is placed kneeling beside the patient, facing the chest target; elsewhere the rig
/// keeps its scene position and faces its scene forward.
/// </summary>
[RequireComponent(typeof(XROrigin))]
public class CPRRigPlacer : MonoBehaviour
{
    public static CPRRigPlacer Instance { get; private set; }

    public bool placeBesidePatient = true;
    [Tooltip("Distance from the chest target to where the player kneels (m).")]
    public float sideDistance = 0.55f;
    [Tooltip("Kneel on the other side of the patient.")]
    public bool useOtherSide;
    [Tooltip("Eye height above the floor used when no real headset is tracking (desktop / simulator).")]
    public float desktopEyeHeight = 1.25f;
    [Tooltip("Write where the player was placed to the Console.")]
    public bool logPlacement = true;

    public bool HasPlaced { get; private set; }
    public event Action Placed;

    private XROrigin origin;
    private Vector3 authoredPosition;
    private Vector3 authoredForward;

    private void Awake()
    {
        Instance = this;
        origin = GetComponent<XROrigin>();
        // Track from the real floor so the player's height (standing or kneeling) matches the room.
        origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
        authoredPosition = transform.position;
        authoredForward = transform.forward;
        DisableStrayCameras();
    }

    /// <summary>
    /// Turns off cameras that aren't part of the rig (for example a camera imported
    /// inside a .blend or .fbx model) so they can't draw over the player's view.
    /// Cameras that render to a texture are left alone.
    /// </summary>
    private void DisableStrayCameras()
    {
        foreach (Camera cam in FindObjectsByType<Camera>(FindObjectsSortMode.None))
        {
            if (cam.transform.IsChildOf(transform) || cam.targetTexture != null) continue;
            cam.enabled = false;
            if (cam.TryGetComponent(out AudioListener listener)) listener.enabled = false;
            Debug.LogWarning($"[CPR] Disabled extra camera '{cam.name}' so it doesn't cover the VR view.", cam);
        }
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private IEnumerator Start()
    {
        // Give the headset or simulator a moment to report a pose before placing.
        yield return null;
        yield return new WaitForSeconds(0.5f);
        Place();
    }

    public void Place()
    {
        if (origin == null || origin.Camera == null) return;
        if (!CPRVRUI.IsFinite(origin.Camera.transform.position))
        {
            Debug.LogWarning("[CPR] Camera position isn't valid yet; skipping player placement.");
            return;
        }

        Vector3 pos = transform.position;
        pos.y = CPRPatient.FloorHeight();
        transform.position = pos;

        Vector3 stand = authoredPosition;
        Vector3 forward = authoredForward;
        Transform chest = placeBesidePatient ? CPRPatient.FindChest() : null;
        if (chest != null)
        {
            Vector3 c = CPRDetectorChest(chest);
            Vector3 head = CPRPatient.HeadDirection(c);
            Vector3 side = Vector3.Cross(Vector3.up, head).normalized * (useOtherSide ? -1f : 1f);
            stand = c + side * sideDistance;
            forward = c - stand;
        }
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) forward = Vector3.forward;

        origin.MatchOriginUpCameraForward(Vector3.up, forward.normalized);

        // Without a real headset the camera can sit at floor level (inside the floor),
        // which shows only the sky's brown ground colour. Lift it to a sensible eye height.
        float floor = pos.y;
        float camY = origin.Camera.transform.position.y;
        if (!UnityEngine.XR.XRSettings.isDeviceActive && camY - floor < 0.6f)
        {
            Transform offset = origin.CameraFloorOffsetObject != null ? origin.CameraFloorOffsetObject.transform : null;
            float lift = floor + desktopEyeHeight - camY;
            if (offset != null && !float.IsNaN(lift) && Mathf.Abs(lift) < 10f)
            {
                offset.position += Vector3.up * lift;
                camY = origin.Camera.transform.position.y;
            }
        }

        origin.MoveCameraToWorldLocation(new Vector3(stand.x, camY, stand.z));

        if (logPlacement)
            Debug.Log($"[CPR] Player placed: camera {origin.Camera.transform.position}, facing {origin.Camera.transform.forward}, floor y {floor:0.00}, " +
                      (chest != null ? $"chest target {chest.position}" : "no chest target") +
                      $", headset active: {UnityEngine.XR.XRSettings.isDeviceActive}");

        HasPlaced = true;
        Placed?.Invoke();
    }

    private static Vector3 CPRDetectorChest(Transform chest)
    {
        var detector = CPRCompressionDetector.Instance;
        return detector != null && detector.chestTarget == chest ? detector.ChestPosition : chest.position;
    }
}
