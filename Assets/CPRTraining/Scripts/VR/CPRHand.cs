using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.XR;

/// <summary>
/// Human hand shown in place of a controller. The fingers curl with the grip and
/// trigger, and PalmPoint marks the heel of the hand used for chest compressions.
/// With headset hand tracking it follows your real fingers instead (see CPRHandTracking.cs).
/// Add it to the rig's Left Controller / Right Controller objects.
/// </summary>
public partial class CPRHand : MonoBehaviour
{
    public enum Side { Left, Right }

    public Side side = Side.Right;
    [Tooltip("Hide the XRI controller model so only the hand is visible.")]
    public bool hideControllerModel = true;
    [Tooltip("Optional: your own hand model. When set, it is used instead of the built-in hand.")]
    public GameObject customHandModel;
    public enum SkinTone { Light, Medium, Tan, Brown, Dark, Custom }
    [Tooltip("Skin tone of the hands. Choose Custom to use Skin Color below.")]
    public SkinTone skinTone = SkinTone.Medium;
    public Color skinColor = new Color(0.89f, 0.69f, 0.57f);
    [Tooltip("Use the realistic skin shader (CPR/Skin) when it's available.")]
    public bool realisticSkin = true;
    public Color nailColor = new Color(0.96f, 0.84f, 0.80f);
    public Color sleeveColor = new Color(0.93f, 0.95f, 0.97f);
    [Range(0.6f, 1.4f)] public float handScale = 0.95f;
    [Tooltip("Position of the hand relative to the controller (metres).")]
    public Vector3 handOffset = new Vector3(0f, -0.015f, -0.03f);
    [Tooltip("Rotation of the hand relative to the controller (degrees).")]
    public Vector3 handRotation = new Vector3(15f, 0f, 0f);
    public float curlSpeed = 14f;

    public static readonly List<CPRHand> All = new List<CPRHand>();

    public Transform PalmPoint { get; private set; }
    /// <summary>Tip of the index finger, used to touch-press UI buttons.</summary>
    public Transform IndexTip { get; private set; }
    /// <summary>Tip of the thumb (pinch tasks).</summary>
    public Transform ThumbTip { get; private set; }
    /// <summary>Point just in front of the palm where a grasped object sits.</summary>
    public Transform GraspPoint { get; private set; }
    /// <summary>Midpoint between the thumb and index fingertips.</summary>
    public Vector3 PinchPosition => ThumbTip != null && IndexTip != null ? (ThumbTip.position + IndexTip.position) * 0.5f : GraspPoint.position;
    public float Grip { get; private set; }
    public float Trigger { get; private set; }
    public Vector3 Velocity { get; private set; }

    private Transform handRoot;
    private readonly List<Transform[]> fingers = new List<Transform[]>();   // index, middle, ring, pinky
    private Transform[] thumb;
    private float indexCurl, gripCurl;
    private Vector3 lastPalm;

    private float Mirror => side == Side.Right ? 1f : -1f;

    /// <summary>The controller this hand follows when it isn't hand-tracked.</summary>
    [System.NonSerialized] public Transform controller;
    [System.NonSerialized] private bool isRuntimeHand;
    private static bool creatingHost;

    private void Awake()
    {
        if (isRuntimeHand || creatingHost) return;
        // The XR rig switches a controller object off whenever that controller isn't tracked
        // (for example when it's put down to use hand tracking), which would hide a hand living on it.
        // So the hand runs from an always-active object next to the controller and follows it from there.
        if (transform.parent == null) { controller = transform; isRuntimeHand = true; return; }
        var host = new GameObject($"{side} CPR Hand");
        host.transform.SetParent(transform.parent, false);
        creatingHost = true;
        CPRHand h = host.AddComponent<CPRHand>();
        creatingHost = false;
        h.side = side; h.hideControllerModel = hideControllerModel; h.customHandModel = customHandModel;
        h.skinTone = skinTone; h.realisticSkin = realisticSkin;
        h.skinColor = skinColor; h.nailColor = nailColor; h.sleeveColor = sleeveColor;
        h.handScale = handScale; h.handOffset = handOffset; h.handRotation = handRotation; h.curlSpeed = curlSpeed;
        h.useHandTracking = useHandTracking; h.trackingLossGrace = trackingLossGrace;
        h.controller = transform; h.isRuntimeHand = true;
        enabled = false;   // no Start/Update for this copy; the host's hand takes over
        Destroy(this);
    }

    private void OnEnable() { if (!All.Contains(this)) All.Add(this); }
    private void OnDisable() { All.Remove(this); }

    private void Start()
    {
        if (controller == null) controller = transform;
        if (hideControllerModel) HideControllerModel();

        handRoot = new GameObject(side + " Hand").transform;
        handRoot.SetParent(controller, false);
        handRoot.localPosition = handOffset;
        handRoot.localRotation = Quaternion.Euler(handRotation);

        if (customHandModel != null)
        {
            Instantiate(customHandModel, handRoot, false);
            PalmPoint = new GameObject("Palm Point").transform;
            PalmPoint.SetParent(handRoot, false);
            IndexTip = new GameObject("Index Tip").transform;
            IndexTip.SetParent(handRoot, false);
            IndexTip.localPosition = new Vector3(0f, 0f, 0.11f);
            GraspPoint = new GameObject("Grasp Point").transform;
            GraspPoint.SetParent(handRoot, false);
            GraspPoint.localPosition = new Vector3(0f, 0f, 0.03f);
        }
        else if (!TryBuildRealisticHand())
        {
            BuildHand();   // fallback if the hand models are missing
        }
        lastPalm = PalmPoint.position;
    }

    private void HideControllerModel()
    {
        foreach (Transform t in controller.GetComponentsInChildren<Transform>(true))
            if (t != controller && t.name.EndsWith("Controller Visual")) t.gameObject.SetActive(false);
    }

    private void Update()
    {
        if (handRoot == null) return;
        UpdateInputMode();
        if (!IsHandTracked)
        {
            ReadInput();
            indexCurl = Mathf.Lerp(indexCurl, Trigger, Time.deltaTime * curlSpeed);
            gripCurl = Mathf.Lerp(gripCurl, Grip, Time.deltaTime * curlSpeed);
            if (rig.Count > 0) PoseRigged();
            else if (fingers.Count == 4) PoseFingers();
        }

        if (PalmPoint != null && Time.deltaTime > 0f)
        {
            Velocity = (PalmPoint.position - lastPalm) / Time.deltaTime;
            lastPalm = PalmPoint.position;
        }
    }

    private bool loggedTrigger, loggedMissing;

    private void ReadInput()
    {
        XRController device = side == Side.Left ? XRController.leftHand : XRController.rightHand;
        Grip = ReadAxis(device, "grip");
        Trigger = ReadAxis(device, "trigger");

        if (device == null && !loggedMissing && Time.timeSinceLevelLoad > 3f)
        {
            loggedMissing = true;
            Debug.LogWarning($"[CPR] No {side} controller found by the Input System. Is the headset/simulator running?");
        }
        if (Trigger > 0.5f && !loggedTrigger)
        {
            loggedTrigger = true;
            Debug.Log($"[CPR] {side} trigger input received ({Trigger:0.00}) from '{device.name}'.");
        }
    }

    private static float ReadAxis(XRController device, string control)
    {
        if (device == null) return 0f;
        var axis = device.TryGetChildControl<AxisControl>(control);
        return axis != null ? axis.ReadValue() : 0f;
    }

    /// <summary>Short vibration on this hand's controller (a soft tick sound when hand-tracked).</summary>
    public void Pulse(float amplitude, float seconds)
    {
        if (IsHandTracked) { Tick(amplitude); return; }
        var node = side == Side.Left ? UnityEngine.XR.XRNode.LeftHand : UnityEngine.XR.XRNode.RightHand;
        var dev = UnityEngine.XR.InputDevices.GetDeviceAtXRNode(node);
        if (dev.isValid) dev.SendHapticImpulse(0, amplitude, seconds);
    }

    // ---------------- realistic hand (rigged model) ----------------
    // Uses the rigged hand models in Resources/Hands (OpenXR joint names such as R_IndexProximal).
    // The model is lined up from its own bones, so it works whatever axes the FBX was exported with.

    private struct RigJoint
    {
        public Transform t;
        public Quaternion rest;
        public Vector3 axis;      // bend axis in the joint's local space
        public float maxAngle;
        public int source;        // 0 = trigger (index), 1 = grip (other fingers), 2 = thumb
        public int finger;        // 0 index, 1 middle, 2 ring, 3 little, 4 thumb
    }

    /// <summary>Skin colour for the chosen tone (sRGB).</summary>
    public Color SkinBase
    {
        get
        {
            switch (skinTone)
            {
                case SkinTone.Light: return new Color(0.93f, 0.77f, 0.67f);
                case SkinTone.Medium: return new Color(0.84f, 0.64f, 0.51f);
                case SkinTone.Tan: return new Color(0.74f, 0.54f, 0.40f);
                case SkinTone.Brown: return new Color(0.57f, 0.39f, 0.28f);
                case SkinTone.Dark: return new Color(0.38f, 0.25f, 0.18f);
                default: return skinColor;
            }
        }
    }

    /// <summary>
    /// Realistic skin material (CPR/Skin shader), or the plain lit material if the shader
    /// isn't available. meshSize is the mesh's size in its own units, to scale the pore detail.
    /// </summary>
    private Material MakeSkinMaterial(float meshSize)
    {
        Shader shader = realisticSkin ? Shader.Find("CPR/Skin") : null;
        if (shader == null)
        {
            Material lit = CPRVRUI.MakeMaterial(SkinBase);
            lit.SetFloat("_Smoothness", 0.4f);
            return lit;
        }
        var m = new Material(shader) { name = side + " Hand Skin" };
        m.SetColor("_BaseColor", SkinBase);
        // About 900 pore cells per 20 cm of hand, whatever units the model uses.
        m.SetFloat("_PoreScale", 900f * 0.2f / Mathf.Max(0.0001f, meshSize));
        return m;
    }

    /// <summary>
    /// Bakes natural colour variation into the mesh's vertex colours: redder fingertips and
    /// knuckles, a lighter palm, a slightly darker back of the hand and wrist.
    /// </summary>
    private bool TintSkinRegions(SkinnedMeshRenderer smr, Mesh mesh, Vector3 palmLocalToHandRoot)
    {
        var baked = new Mesh();
        smr.BakeMesh(baked, true);
        Vector3[] normals = baked.normals;
        Destroy(baked);
        BoneWeight[] weights = mesh.boneWeights;
        Transform[] bones = smr.bones;
        if (normals.Length != mesh.vertexCount || weights.Length != mesh.vertexCount) return false;

        Vector3 palmDir = smr.transform.InverseTransformDirection(handRoot.TransformDirection(palmLocalToHandRoot)).normalized;
        var colors = new Color[mesh.vertexCount];
        for (int i = 0; i < colors.Length; i++)
        {
            BoneWeight w = weights[i];
            float tip = 0f, knuckle = 0f, wrist = 0f;
            void Add(int index, float weight)
            {
                if (weight <= 0f || index < 0 || index >= bones.Length || bones[index] == null) return;
                string n = bones[index].name;
                if (n.Contains("Tip") || n.Contains("Distal")) tip += weight;
                else if (n.Contains("Intermediate")) tip += weight * 0.35f;
                else if (n.Contains("Proximal")) knuckle += weight;
                else if (n.Contains("Wrist") || n.Contains("Forearm")) wrist += weight;
            }
            Add(w.boneIndex0, w.weight0); Add(w.boneIndex1, w.weight1);
            Add(w.boneIndex2, w.weight2); Add(w.boneIndex3, w.weight3);

            float palmSide = Mathf.Clamp01(Vector3.Dot(normals[i].normalized, palmDir) * 1.5f);
            float back = 1f - palmSide;

            Color c = Color.Lerp(new Color(0.91f, 0.87f, 0.85f), Color.white, palmSide);             // back darker, palm lighter
            c *= Color.Lerp(Color.white, new Color(1.0f, 0.86f, 0.84f), Mathf.Clamp01(tip));         // pink fingertips
            c *= Color.Lerp(Color.white, new Color(0.9f, 0.8f, 0.78f), Mathf.Clamp01(knuckle) * back * 0.8f); // knuckles
            c *= Color.Lerp(Color.white, new Color(0.95f, 0.93f, 0.92f), Mathf.Clamp01(wrist));      // wrist
            c.a = 1f;
            colors[i] = c;
        }
        mesh.colors = colors;
        return true;
    }

    private readonly List<RigJoint> rig = new List<RigJoint>();

    private bool TryBuildRealisticHand()
    {
        var prefab = Resources.Load<GameObject>("Hands/" + side + "Hand");
        if (prefab == null)
        {
            Debug.LogWarning($"[CPR] Missing Resources/Hands/{side}Hand; using the simple built-in hand.");
            return false;
        }

        handRoot.localScale = Vector3.one * handScale;
        GameObject model = Instantiate(prefab, handRoot, false);
        model.name = side + " Hand Model";
        var animator = model.GetComponent<Animator>();
        if (animator != null) Destroy(animator);

        string prefix = side == Side.Right ? "R_" : "L_";
        var bones = new Dictionary<string, Transform>();
        foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) bones[t.name] = t;
        Transform Bone(string n) => bones.TryGetValue(prefix + n, out Transform t) ? t : null;

        Transform wrist = Bone("Wrist"), palmBone = Bone("Palm"), middle = Bone("MiddleProximal");
        Transform index = Bone("IndexProximal"), little = Bone("LittleProximal"), indexTip = Bone("IndexTip");
        var skinRenderer = model.GetComponentInChildren<SkinnedMeshRenderer>();
        if (wrist == null || palmBone == null || middle == null || index == null || little == null || indexTip == null || skinRenderer == null)
        {
            Debug.LogWarning($"[CPR] {side}Hand model is missing expected bones; using the simple built-in hand.");
            Destroy(model);
            return false;
        }

        // Line the model up with the controller: fingers along +Z, palm toward the handle
        // (-X on the right hand, +X on the left), middle knuckle where the old hand had it.
        Vector3 Local(Transform t) => handRoot.InverseTransformPoint(t.position);
        Vector3 fwd = (Local(middle) - Local(wrist)).normalized;
        Vector3 towardThumb = (Local(index) - Local(little)).normalized;
        Vector3 palmDir = (Mirror * Vector3.Cross(fwd, towardThumb)).normalized;
        Quaternion modelFrame = Quaternion.LookRotation(fwd, -palmDir);
        Quaternion targetFrame = Quaternion.LookRotation(Vector3.forward, new Vector3(Mirror, 0f, 0f));
        model.transform.localRotation = targetFrame * Quaternion.Inverse(modelFrame) * model.transform.localRotation;
        model.transform.localPosition += new Vector3(Mirror * 0.031f, 0.010f, 0.050f) - Local(middle);
        Vector3 palmNow = new Vector3(-Mirror, 0f, 0f);

        // Own copy of the mesh so the vertex-colour skin tint doesn't touch the imported asset.
        // (Needs Read/Write enabled on the FBX import settings; without it, skip the tint.)
        Mesh skinMesh = skinRenderer.sharedMesh;
        bool tinted = false;
        if (skinMesh.isReadable)
        {
            skinMesh = Instantiate(skinMesh);
            skinMesh.name = side + " Hand Skin Mesh";
            skinRenderer.sharedMesh = skinMesh;
            tinted = TintSkinRegions(skinRenderer, skinMesh, palmNow);
        }
        else Debug.LogWarning($"[CPR] Enable Read/Write on {side}Hand.fbx for natural skin colouring.");

        // The skin shader reads the region tint from vertex colours, so only use it when they were set.
        bool keepRealistic = realisticSkin;
        realisticSkin = realisticSkin && tinted;
        Material skin = MakeSkinMaterial(skinMesh.bounds.size.magnitude);
        realisticSkin = keepRealistic;
        var mats = new Material[Mathf.Max(1, skinMesh.subMeshCount)];
        for (int i = 0; i < mats.Length; i++) mats[i] = skin;
        skinRenderer.sharedMaterials = mats;
        // Shadows make the fingers read as solid and ground the hand on the patient's chest.
        skinRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        skinRenderer.receiveShadows = true;
        skinRenderer.updateWhenOffscreen = true;

        Transform sleeve = AddSleeve(skinRenderer);
        if (sleeve != null) sleeve.SetParent(wrist, true);   // follows the wrist, also when hand-tracked

        // Heel of the hand (compressions) and index fingertip (touch buttons)
        PalmPoint = new GameObject("Palm Point").transform;
        PalmPoint.SetParent(handRoot, false);
        PalmPoint.localPosition = Vector3.Lerp(Local(wrist), Local(palmBone), 0.45f) + palmNow * 0.012f;
        IndexTip = new GameObject("Index Tip").transform;
        IndexTip.SetParent(indexTip, false);
        Transform thumbTip = Bone("ThumbTip");
        if (thumbTip != null)
        {
            ThumbTip = new GameObject("Thumb Tip").transform;
            ThumbTip.SetParent(thumbTip, false);
        }
        GraspPoint = new GameObject("Grasp Point").transform;
        GraspPoint.SetParent(handRoot, false);
        GraspPoint.localPosition = Vector3.Lerp(Local(palmBone), Local(middle), 0.35f) + palmNow * 0.035f;
        // Attach the palm and grasp points to the palm bone so they also follow a tracked hand.
        PalmPoint.SetParent(palmBone, true);
        GraspPoint.SetParent(palmBone, true);
        RegisterTrackedBones(bones, prefix);

        // Finger joints that curl with the trigger / grip
        string[] names = { "Index", "Middle", "Ring", "Little" };
        string[] segs = { "Proximal", "Intermediate", "Distal", "Tip" };
        float[] maxAngles = { 62f, 85f, 55f };
        for (int f = 0; f < names.Length; f++)
            for (int j = 0; j < 3; j++)
                AddRigJoint(Bone(names[f] + segs[j]), Bone(names[f] + segs[j + 1]), palmNow, maxAngles[j], f == 0 ? 0 : 1, f);
        AddRigJoint(Bone("ThumbMetacarpal"), Bone("ThumbProximal"), palmNow, 12f, 2, 4);
        AddRigJoint(Bone("ThumbProximal"), Bone("ThumbDistal"), palmNow, 30f, 2, 4);
        AddRigJoint(Bone("ThumbDistal"), Bone("ThumbTip"), palmNow, 45f, 2, 4);
        return true;
    }

    private void AddRigJoint(Transform joint, Transform child, Vector3 palmLocal, float maxAngle, int source, int finger = 0)
    {
        if (joint == null || child == null) return;
        Vector3 dir = (child.position - joint.position).normalized;
        Vector3 palm = handRoot.TransformDirection(palmLocal).normalized;
        Vector3 axis = Vector3.Cross(dir, palm).normalized;
        if (axis.sqrMagnitude < 0.5f) return;
        if (Vector3.Dot(Quaternion.AngleAxis(10f, axis) * dir, palm) < 0f) axis = -axis;   // bend toward the palm
        rig.Add(new RigJoint
        {
            t = joint, rest = joint.localRotation, maxAngle = maxAngle, source = source, finger = finger,
            axis = joint.InverseTransformDirection(axis).normalized,
        });
    }

    /// <summary>Short shirt sleeve over the open end of the model's forearm.</summary>
    private Transform AddSleeve(SkinnedMeshRenderer smr)
    {
        var baked = new Mesh();
        smr.BakeMesh(baked, true);
        Vector3[] verts = baked.vertices;
        Destroy(baked);
        Transform st = smr.transform;
        var pts = new Vector3[verts.Length];
        float zMin = float.MaxValue;
        for (int i = 0; i < verts.Length; i++)
        {
            pts[i] = handRoot.InverseTransformPoint(st.position + st.rotation * verts[i]);
            zMin = Mathf.Min(zMin, pts[i].z);
        }
        Vector2 mn = Vector2.one * float.MaxValue, mx = -Vector2.one * float.MaxValue;
        foreach (Vector3 p in pts)
        {
            if (p.z > zMin + 0.012f) continue;
            mn = Vector2.Min(mn, new Vector2(p.x, p.y));
            mx = Vector2.Max(mx, new Vector2(p.x, p.y));
        }
        if (mn.x > mx.x) return null;

        Material fabric = CPRVRUI.MakeMaterial(sleeveColor);
        fabric.SetFloat("_Smoothness", 0.05f);
        var cuff = CPRVRUI.MakePrimitive(PrimitiveType.Cylinder, "Sleeve", handRoot, fabric).transform;
        Vector2 c = (mn + mx) * 0.5f, size = mx - mn;
        cuff.localPosition = new Vector3(c.x, c.y, zMin + 0.004f);
        cuff.localRotation = Quaternion.Euler(90f, 0f, 0f);   // cylinder axis along +Z; its local Z maps to -Y
        cuff.localScale = new Vector3(size.x * 1.12f + 0.006f, 0.02f, size.y * 1.12f + 0.006f);
        return cuff;
    }

    // A relaxed real hand is never flat: the fingers curl a little more toward the little finger.
    private static readonly float[] RelaxedCurl = { 0.10f, 0.14f, 0.19f, 0.25f, 0.08f };
    // When closing, the outer fingers lead slightly, so the hand doesn't move as one block.
    private static readonly float[] CurlGain = { 1.0f, 1.0f, 1.05f, 1.12f, 1.0f };

    private void PoseRigged()
    {
        float thumbCurl = Mathf.Max(gripCurl * 0.8f, indexCurl * 0.25f);
        float t = Time.time;
        float sideSeed = side == Side.Left ? 1.7f : 0f;
        foreach (RigJoint j in rig)
        {
            float input = j.source == 0 ? indexCurl : j.source == 1 ? gripCurl : thumbCurl;
            int f = Mathf.Clamp(j.finger, 0, 4);
            float relaxed = RelaxedCurl[f];
            float c = relaxed + (1f - relaxed) * Mathf.Clamp01(input * CurlGain[f]);
            // Tiny, slow idle movement so a resting hand looks alive (fades out as the hand closes).
            float idle = (Mathf.Sin(t * 0.8f + f * 1.3f + sideSeed) * 0.6f + Mathf.Sin(t * 1.9f + f * 2.1f) * 0.4f) * 0.02f * (1f - input);
            j.t.localRotation = j.rest * Quaternion.AngleAxis(j.maxAngle * (c + idle), j.axis);
        }
    }

    // ---------------- procedural hand (fallback) ----------------
    // Layout follows the OpenXR grip pose: +Z forward, fingers stacked along Y,
    // palm facing the controller handle (toward -X on the right hand, +X on the left).
    // The visible hand is a single smooth skinned mesh (see CPRHandMesh) driven by the
    // finger joints below, so curling a finger bends the skin instead of moving parts.

    private static readonly Dictionary<Side, Mesh> meshCache = new Dictionary<Side, Mesh>();

    private static readonly float[] FingerYs = { 0.0305f, 0.0105f, -0.0095f, -0.0285f };
    private static readonly float[] FingerZs = { 0.046f, 0.050f, 0.046f, 0.038f };
    private static readonly float[] FingerLengths = { 0.072f, 0.080f, 0.075f, 0.058f };
    private static readonly float[] FingerWidths = { 0.0185f, 0.019f, 0.018f, 0.0155f };
    private static readonly float[] FingerSplit = { 0.45f, 0.30f, 0.25f };
    private static readonly float[] ThumbSplit = { 0.55f, 0.45f };
    private const float ThumbLength = 0.060f, ThumbWidth = 0.021f;

    /// <summary>Finger radius at joint j (tapers toward the tip).</summary>
    private static float FingerRadius(float width, float j) => width * 0.45f * (1f - 0.085f * j);

    private void BuildHand()
    {
        Material skin = CPRVRUI.MakeMaterial(SkinBase);
        Material nail = CPRVRUI.MakeMaterial(nailColor);
        Material sleeve = CPRVRUI.MakeMaterial(sleeveColor);
        skin.SetFloat("_Smoothness", 0.38f);
        nail.SetFloat("_Smoothness", 0.75f);
        float m = Mirror;
        handRoot.localScale = Vector3.one * handScale;

        // Joint skeleton (no visuals of its own)
        string[] names = { "Index", "Middle", "Ring", "Pinky" };
        for (int i = 0; i < 4; i++)
            fingers.Add(MakeJoints(names[i], new Vector3(m * 0.031f, FingerYs[i], FingerZs[i]), FingerLengths[i], FingerSplit));
        IndexTip = new GameObject("Index Tip").transform;
        IndexTip.SetParent(fingers[0][2], false);
        IndexTip.localPosition = new Vector3(0f, 0f, FingerLengths[0] * FingerSplit[2]);

        // Thumb sits along the top, angled inward
        thumb = MakeJoints("Thumb", new Vector3(m * 0.016f, 0.036f, -0.006f), ThumbLength, ThumbSplit);
        thumb[0].localRotation = Quaternion.Euler(-20f, -m * 38f, 0f);
        ThumbTip = new GameObject("Thumb Tip").transform;
        ThumbTip.SetParent(thumb[1], false);
        ThumbTip.localPosition = new Vector3(0f, 0f, ThumbLength * ThumbSplit[1]);
        GraspPoint = new GameObject("Grasp Point").transform;
        GraspPoint.SetParent(handRoot, false);
        GraspPoint.localPosition = new Vector3(-m * 0.008f, 0f, 0.012f);

        // Bones in the order the mesh weights use: root, 4 fingers x 3, thumb x 2
        var bones = new List<Transform> { handRoot };
        foreach (var f in fingers) bones.AddRange(f);
        bones.AddRange(thumb);

        var skinGo = new GameObject("Hand Skin");
        skinGo.transform.SetParent(handRoot, false);
        if (!meshCache.TryGetValue(side, out Mesh mesh) || mesh == null)
        {
            mesh = CPRHandMesh.Build(BuildShape(bones.Count), 0.0024f, 0.0022f);
            var bind = new Matrix4x4[bones.Count];
            for (int b = 0; b < bones.Count; b++)
                bind[b] = bones[b].worldToLocalMatrix * skinGo.transform.localToWorldMatrix;
            mesh.bindposes = bind;
            mesh.hideFlags = HideFlags.DontUnloadUnusedAsset;   // reused across scene loads
            meshCache[side] = mesh;
        }
        var smr = skinGo.AddComponent<SkinnedMeshRenderer>();
        smr.sharedMesh = mesh;
        smr.bones = bones.ToArray();
        smr.rootBone = handRoot;
        smr.quality = SkinQuality.Bone4;
        smr.sharedMaterial = skin;
        smr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Bounds lb = mesh.bounds; lb.Expand(0.06f);
        smr.localBounds = lb;

        // Fingernails ride on the fingertip joints
        for (int i = 0; i < 4; i++)
            AddNail(fingers[i][2], FingerLengths[i] * FingerSplit[2], FingerWidths[i], 2, nail);
        AddNail(thumb[1], ThumbLength * ThumbSplit[1], ThumbWidth, 1, nail);

        // Short shirt sleeve over the wrist
        var cuff = CPRVRUI.MakePrimitive(PrimitiveType.Cylinder, "Sleeve", handRoot, sleeve).transform;
        cuff.localPosition = new Vector3(m * 0.028f, -0.002f, -0.100f);
        cuff.localRotation = Quaternion.Euler(90f, 0f, 0f);
        cuff.localScale = new Vector3(0.047f, 0.014f, 0.064f);

        PalmPoint = new GameObject("Palm Point").transform;
        PalmPoint.SetParent(handRoot, false);
        PalmPoint.localPosition = new Vector3(m * 0.012f, -0.004f, -0.025f);
    }

    private Transform[] MakeJoints(string name, Vector3 basePos, float length, float[] split)
    {
        var joints = new Transform[split.Length];
        Transform parent = handRoot;
        Vector3 pos = basePos;
        for (int j = 0; j < split.Length; j++)
        {
            var joint = new GameObject($"{name} {j + 1}").transform;
            joint.SetParent(parent, false);
            joint.localPosition = pos;
            joints[j] = joint;
            parent = joint;
            pos = new Vector3(0f, 0f, length * split[j]);
        }
        return joints;
    }

    private void AddNail(Transform tipJoint, float seg, float width, int jointIndex, Material nail)
    {
        float r = FingerRadius(width, jointIndex + 0.66f);
        var n = CPRVRUI.MakePrimitive(PrimitiveType.Sphere, "Nail", tipJoint, nail).transform;
        n.localPosition = new Vector3(Mirror * r * 0.80f, 0f, seg * 0.62f);
        n.localScale = new Vector3(r * 0.55f, r * 1.45f, seg * 0.62f);
    }

    /// <summary>Soft shapes that make up the hand, in handRoot space, at the current (rest) pose.</summary>
    private CPRHandMesh.Shape BuildShape(int boneCount)
    {
        float m = Mirror;
        var s = new CPRHandMesh.Shape { boneCount = boneCount };
        Vector3 L(Transform t, float z) => handRoot.InverseTransformPoint(t.TransformPoint(new Vector3(0f, 0f, z)));
        void Ellipsoid(Vector3 c, Vector3 r, float k) =>
            s.Add(new CPRHandMesh.Part { kind = CPRHandMesh.Kind.Ellipsoid, a = c, b = r, k = k, bone = 0, chain = -1 });
        void Cone(Vector3 a, Vector3 b, float r1, float r2, float k, int bone, int chain) =>
            s.Add(new CPRHandMesh.Part { kind = CPRHandMesh.Kind.RoundCone, a = a, b = b, r1 = r1, r2 = r2, k = k, bone = bone, chain = chain });

        // Palm: a flat rounded slab with soft pads below the thumb and little finger
        s.Add(new CPRHandMesh.Part { kind = CPRHandMesh.Kind.RoundBox, a = new Vector3(m * 0.029f, 0.001f, 0.002f),
            b = new Vector3(0.0045f, 0.029f, 0.032f), r1 = 0.0105f, k = 0.01f, bone = 0, chain = -1 });
        Ellipsoid(new Vector3(m * 0.0275f, -0.002f, -0.036f), new Vector3(0.016f, 0.031f, 0.024f), 0.012f);   // heel
        Ellipsoid(new Vector3(m * 0.020f, 0.022f, -0.018f), new Vector3(0.0155f, 0.018f, 0.028f), 0.012f);    // thumb pad
        Ellipsoid(new Vector3(m * 0.023f, -0.025f, -0.020f), new Vector3(0.0135f, 0.0155f, 0.030f), 0.012f);  // outer pad
        Ellipsoid(new Vector3(m * 0.028f, -0.002f, -0.082f), new Vector3(0.0185f, 0.0255f, 0.046f), 0.016f);  // wrist

        for (int i = 0; i < 4; i++)
        {
            Transform[] f = fingers[i];
            float w = FingerWidths[i];
            Vector3 knuckle = L(f[0], 0f);
            // Metacarpal fanning out from the heel, plus a knuckle bump on the back
            float rk = FingerRadius(w, 0) * 1.05f;
            Cone(new Vector3(m * 0.029f, FingerYs[i] * 0.6f, -0.030f), knuckle, rk, rk, 0.01f, 0, -1);
            Ellipsoid(knuckle + new Vector3(m * 0.005f, 0f, -0.003f), new Vector3(0.0085f, w * 0.5f, 0.010f), 0.006f);
            s.chainBlend.Add(0.006f);
            for (int j = 0; j < 3; j++)
            {
                float seg = FingerLengths[i] * FingerSplit[j];
                Cone(L(f[j], 0f), L(f[j], seg), FingerRadius(w, j), FingerRadius(w, j + 1), 0f, 1 + i * 3 + j, i);
            }
        }

        // Thumb: metacarpal from the thumb pad, then two segments
        Vector3 thumbBase = L(thumb[0], 0f);
        Cone(new Vector3(m * 0.024f, 0.014f, -0.036f), thumbBase, 0.0125f, 0.0115f, 0.012f, 0, -1);
        s.chainBlend.Add(0.010f);
        for (int j = 0; j < 2; j++)
        {
            float seg = ThumbLength * ThumbSplit[j];
            Cone(L(thumb[j], 0f), L(thumb[j], seg), FingerRadius(ThumbWidth, j), FingerRadius(ThumbWidth, j + 1), 0f, 13 + j, 4);
        }
        return s;
    }

    private void PoseFingers()
    {
        float m = Mirror;
        float[] curls = { indexCurl, gripCurl, gripCurl, gripCurl };
        float[] maxAngles = { 70f, 95f, 70f };
        float[] restCurl = { 0.10f, 0.16f, 0.21f, 0.27f };   // relaxed hand: curl grows toward the little finger
        for (int i = 0; i < 4; i++)
        {
            float c = Mathf.Lerp(restCurl[i], 1f, curls[i]);
            Transform[] f = fingers[i];
            for (int j = 0; j < f.Length; j++)
                f[j].localRotation = Quaternion.Euler(j == 0 ? (i - 1.5f) * -4f * (1f - c) : 0f, -m * maxAngles[j] * c, 0f);
        }
        if (thumb != null && thumb.Length > 1)
        {
            float tc = Mathf.Max(gripCurl * 0.5f, indexCurl * 0.3f);
            thumb[0].localRotation = Quaternion.Euler(-20f + 25f * tc, -m * (38f + 20f * tc), 0f);
            thumb[1].localRotation = Quaternion.Euler(0f, -m * 40f * tc, 0f);
        }
    }
}
