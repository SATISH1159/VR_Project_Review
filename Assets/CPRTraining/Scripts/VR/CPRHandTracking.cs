using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Hands;

/// <summary>
/// Hand-tracking half of CPRHand. When the headset tracks your bare hand (controllers put
/// down), the same realistic hand model follows your real finger joints, and Grip/Trigger are
/// worked out from how far the fingers are curled and how close thumb and index are. Pick a
/// controller up again and it switches back. Everything that uses CPRHand (compressions, touch
/// buttons, grasp and pinch in the rehab module) works the same in both modes.
/// </summary>
public partial class CPRHand
{
    [Header("Hand tracking")]
    [Tooltip("Follow your real hands (headset hand tracking) when the controllers are put down.")]
    public bool useHandTracking = true;
    [Tooltip("Keep the last tracked pose this long when tracking drops out, e.g. one hand covering the other.")]
    public float trackingLossGrace = 0.4f;

    /// <summary>True while this hand follows headset hand tracking instead of a controller.</summary>
    public bool IsHandTracked { get; private set; }
    /// <summary>"hand" or "controller", for logs and scores.</summary>
    public string InputMode => IsHandTracked ? "hand" : "controller";

    public static bool AnyHandTracked
    {
        get { foreach (CPRHand h in All) if (h.IsHandTracked) return true; return false; }
    }

    // OpenXR joints in parent-before-child order, with the model's bone names (R_/L_ prefix added).
    private static readonly XRHandJointID[] JointIds =
    {
        XRHandJointID.Wrist, XRHandJointID.Palm,
        XRHandJointID.ThumbMetacarpal, XRHandJointID.ThumbProximal, XRHandJointID.ThumbDistal, XRHandJointID.ThumbTip,
        XRHandJointID.IndexMetacarpal, XRHandJointID.IndexProximal, XRHandJointID.IndexIntermediate, XRHandJointID.IndexDistal, XRHandJointID.IndexTip,
        XRHandJointID.MiddleMetacarpal, XRHandJointID.MiddleProximal, XRHandJointID.MiddleIntermediate, XRHandJointID.MiddleDistal, XRHandJointID.MiddleTip,
        XRHandJointID.RingMetacarpal, XRHandJointID.RingProximal, XRHandJointID.RingIntermediate, XRHandJointID.RingDistal, XRHandJointID.RingTip,
        XRHandJointID.LittleMetacarpal, XRHandJointID.LittleProximal, XRHandJointID.LittleIntermediate, XRHandJointID.LittleDistal, XRHandJointID.LittleTip,
    };
    private static readonly string[] JointNames =
    {
        "Wrist", "Palm",
        "ThumbMetacarpal", "ThumbProximal", "ThumbDistal", "ThumbTip",
        "IndexMetacarpal", "IndexProximal", "IndexIntermediate", "IndexDistal", "IndexTip",
        "MiddleMetacarpal", "MiddleProximal", "MiddleIntermediate", "MiddleDistal", "MiddleTip",
        "RingMetacarpal", "RingProximal", "RingIntermediate", "RingDistal", "RingTip",
        "LittleMetacarpal", "LittleProximal", "LittleIntermediate", "LittleDistal", "LittleTip",
    };

    private static XRHandSubsystem handSubsystem;
    private static float nextSubsystemSearch;
    private static readonly List<XRHandSubsystem> subsystemList = new List<XRHandSubsystem>();

    private readonly Transform[] jointBones = new Transform[JointIds.Length];
    private readonly Vector3[] restPos = new Vector3[JointIds.Length];
    private readonly Quaternion[] restRot = new Quaternion[JointIds.Length];
    private bool canTrackHands;
    private float lastTrackedTime = -10f;
    private AudioSource tickSource;
    private AudioClip tickClip;

    private static XRHandSubsystem Subsystem
    {
        get
        {
            if (handSubsystem != null && handSubsystem.running) return handSubsystem;
            if (Time.unscaledTime < nextSubsystemSearch) return null;
            nextSubsystemSearch = Time.unscaledTime + 1f;
            subsystemList.Clear();
            SubsystemManager.GetSubsystems(subsystemList);
            handSubsystem = null;
            foreach (XRHandSubsystem s in subsystemList) if (s.running) { handSubsystem = s; break; }
            return handSubsystem;
        }
    }

    /// <summary>Remembers the model's bones (and their rest pose) so tracked joints can drive them.</summary>
    private void RegisterTrackedBones(Dictionary<string, Transform> bones, string prefix)
    {
        int found = 0;
        for (int i = 0; i < JointIds.Length; i++)
        {
            if (!bones.TryGetValue(prefix + JointNames[i], out Transform t)) continue;
            jointBones[i] = t;
            restPos[i] = t.localPosition;
            restRot[i] = t.localRotation;
            found++;
        }
        canTrackHands = found == JointIds.Length;
    }

    /// <summary>Called every frame before posing: switches between controller and tracked-hand mode.</summary>
    private void UpdateInputMode()
    {
        bool tracked = false;
        XRHand xrHand = default;
        if (useHandTracking && canTrackHands)
        {
            XRHandSubsystem sub = Subsystem;
            if (sub != null)
            {
                xrHand = side == Side.Left ? sub.leftHand : sub.rightHand;
                tracked = xrHand.isTracked;
            }
        }
        bool controllerActive = controller != null && controller.gameObject.activeInHierarchy;

        if (tracked)
        {
            if (!IsHandTracked) EnterHandMode();
            lastTrackedTime = Time.time;
            DriveFromJoints(xrHand);
            ReadHandGestures(xrHand);
        }
        else if (IsHandTracked)
        {
            // Brief dropout (e.g. hands overlapping during compressions): hold the last pose.
            bool expired = Time.time - lastTrackedTime > trackingLossGrace;
            if (controllerActive || expired) ExitHandMode();
        }
    }

    private void EnterHandMode()
    {
        IsHandTracked = true;
        handRoot.SetParent(transform, true);   // keep showing the hand even if the controller object is switched off
        handRoot.localScale = Vector3.one;     // real hand size: joints come from your own hand
        Debug.Log($"[CPR] {side} hand: hand tracking");
    }

    private void ExitHandMode()
    {
        IsHandTracked = false;
        Transform parent = controller != null ? controller : transform;
        handRoot.SetParent(parent, false);
        handRoot.localPosition = handOffset;
        handRoot.localRotation = Quaternion.Euler(handRotation);
        handRoot.localScale = Vector3.one * handScale;
        for (int i = 0; i < jointBones.Length; i++)
            if (jointBones[i] != null) jointBones[i].SetLocalPositionAndRotation(restPos[i], restRot[i]);
        Debug.Log($"[CPR] {side} hand: controller");
    }

    private void DriveFromJoints(XRHand xrHand)
    {
        // Joint poses are in tracking space: the same space as the controllers, i.e. the rig's Camera Offset.
        Transform space = transform.parent;
        for (int i = 0; i < JointIds.Length; i++)
        {
            if (!xrHand.GetJoint(JointIds[i]).TryGetPose(out Pose p)) continue;
            Vector3 pos = space != null ? space.TransformPoint(p.position) : p.position;
            Quaternion rot = space != null ? space.rotation * p.rotation : p.rotation;
            jointBones[i].SetPositionAndRotation(pos, rot);
        }
    }

    /// <summary>Grip from how curled the last three fingers are; Trigger from the thumb-index pinch.</summary>
    private void ReadHandGestures(XRHand xrHand)
    {
        bool Get(XRHandJointID id, out Vector3 p)
        {
            bool ok = xrHand.GetJoint(id).TryGetPose(out Pose pose);
            p = pose.position;
            return ok;
        }
        if (Get(XRHandJointID.ThumbTip, out Vector3 thumb) && Get(XRHandJointID.IndexTip, out Vector3 index))
            Trigger = Mathf.InverseLerp(0.05f, 0.015f, Vector3.Distance(thumb, index));
        if (Get(XRHandJointID.Palm, out Vector3 palm))
        {
            float sum = 0f; int n = 0;
            foreach (XRHandJointID tip in new[] { XRHandJointID.MiddleTip, XRHandJointID.RingTip, XRHandJointID.LittleTip })
                if (Get(tip, out Vector3 t)) { sum += Vector3.Distance(t, palm); n++; }
            if (n > 0) Grip = Mathf.InverseLerp(0.08f, 0.04f, sum / n);
        }
    }

    /// <summary>No vibration on a bare hand: play a soft tick instead.</summary>
    private void Tick(float amplitude)
    {
        if (tickSource == null)
        {
            tickSource = gameObject.AddComponent<AudioSource>();
            tickSource.playOnAwake = false;
            tickSource.spatialBlend = 0f;
            tickClip = CPRGuidedTutorial.MakeTone("Hand Tick", 0.03f, new[] { 1500f }, 80f);
        }
        tickSource.PlayOneShot(tickClip, Mathf.Clamp01(amplitude) * 0.8f);
    }
}
