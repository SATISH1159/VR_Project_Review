using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.UI;

/// <summary>Finds the patient and chest target in the active scene.</summary>
public static class CPRPatient
{
    public const string ChestTargetName = "Chest Target - demo marker";

    public static Transform FindChest()
    {
        GameObject go = GameObject.Find(ChestTargetName);
        return go != null ? go.transform : null;
    }

    /// <summary>Horizontal direction from the chest toward the patient's head (best guess).</summary>
    public static Vector3 HeadDirection(Vector3 chest)
    {
        if (TryGetPatientBounds(out Bounds b))
        {
            Vector3 dir = chest - b.center; dir.y = 0f;
            if (dir.sqrMagnitude > 0.0025f) return dir.normalized;
            // Chest sits near the centre: fall back to the body's long axis.
            return b.size.x > b.size.z ? Vector3.right : Vector3.forward;
        }
        return Vector3.forward;
    }

    public static bool TryGetPatientBounds(out Bounds bounds)
    {
        bounds = default;
        bool found = false;
        foreach (GameObject root in SceneManager.GetActiveScene().GetRootGameObjects())
        {
            string n = root.name.ToLowerInvariant();
            if (!(n == "human" || n.Contains("patient"))) continue;
            foreach (Renderer r in root.GetComponentsInChildren<Renderer>())
            {
                if (!found) { bounds = r.bounds; found = true; }
                else bounds.Encapsulate(r.bounds);
            }
        }
        return found;
    }

    public static float FloorHeight()
    {
        GameObject floor = GameObject.Find("Floor");
        if (floor != null && floor.TryGetComponent(out Renderer r)) return r.bounds.max.y;
        return 0f;
    }
}

/// <summary>Helpers for world-space UI and simple runtime visuals.</summary>
public static class CPRVRUI
{
    private static Font font;
    public static Font Font => font != null ? font : (font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"));

    public static Canvas CreateWorldCanvas(string name, Vector2 sizePixels, float metresPerPixel)
    {
        var go = new GameObject(name);
        go.SetActive(false);
        var canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = Camera.main;
        go.AddComponent<CanvasScaler>().dynamicPixelsPerUnit = 4f;
        var rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = sizePixels;
        rt.localScale = Vector3.one * metresPerPixel;
        go.AddComponent<GraphicRaycaster>();
        go.AddComponent<TrackedDeviceGraphicRaycaster>();
        go.AddComponent<CPRTouchButtons>();
        go.SetActive(true);
        return canvas;
    }

    /// <summary>Waits for the rig to be placed, then puts the panel where the player can read it.</summary>
    public static IEnumerator PlaceWhenReady(Transform panel)
    {
        float t = 0f;
        while (t < 1.5f && (CPRRigPlacer.Instance == null || !CPRRigPlacer.Instance.HasPlaced)) { t += Time.deltaTime; yield return null; }
        yield return null;
        PlacePanel(panel);
    }

    public static void PlacePanel(Transform panel)
    {
        Camera cam = Camera.main;
        if (cam == null || panel == null) return;
        var canvas = panel.GetComponent<Canvas>();
        if (canvas != null) canvas.worldCamera = cam;

        Vector3 camPos = cam.transform.position;
        if (!IsFinite(camPos) || !IsFinite(cam.transform.forward)) return;
        Transform chest = CPRPatient.FindChest();
        Vector3 pos;
        if (chest != null)
        {
            // Float the panel just beyond the patient, facing the player.
            Vector3 across = chest.position - camPos; across.y = 0f;
            if (across.sqrMagnitude < 0.01f) across = cam.transform.forward;
            across.y = 0f; across.Normalize();
            pos = chest.position + across * 0.7f;
            pos.y = chest.position.y + 0.9f;
        }
        else
        {
            Vector3 fwd = cam.transform.forward; fwd.y = 0f;
            if (fwd.sqrMagnitude < 0.01f) fwd = Vector3.forward;
            fwd.Normalize();
            pos = camPos + fwd * 1.8f;
            pos.y = camPos.y > 0.6f ? camPos.y - 0.05f : 1.4f;
        }
        if (!IsFinite(pos)) return;
        panel.position = pos;
        Vector3 look = pos - camPos; look.y *= 0.7f;
        if (look.sqrMagnitude > 0.0001f) panel.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
    }

    /// <summary>Hover brightens, press darkens (works with any base colour).</summary>
    public static void StyleButton(Button b)
    {
        var colors = b.colors;
        colors.normalColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        colors.highlightedColor = Color.white;
        colors.selectedColor = new Color(0.8f, 0.8f, 0.8f, 1f);
        colors.pressedColor = new Color(0.6f, 0.6f, 0.6f, 1f);
        colors.colorMultiplier = 1.25f;
        colors.fadeDuration = 0.08f;
        b.colors = colors;
    }

    /// <summary>True when no real headset is running and the XR Interaction Simulator is active.</summary>
    public static bool SimulatorMode
    {
        get
        {
            if (UnityEngine.XR.XRSettings.isDeviceActive) return false;
            var sim = Object.FindFirstObjectByType<UnityEngine.XR.Interaction.Toolkit.Inputs.Simulation.XRInteractionSimulator>();
            return sim != null && sim.isActiveAndEnabled;
        }
    }

    /// <summary>
    /// True when a point is comfortably inside the player's view: in front of them and within
    /// a cone around where they're looking (about 35 degrees in a headset, a little less than
    /// half the screen on desktop).
    /// </summary>
    public static bool InView(Camera cam, Vector3 point, float coneDegrees = 35f)
    {
        if (cam == null) return true;
        Vector3 to = point - cam.transform.position;
        if (to.sqrMagnitude < 0.0001f) return true;
        float limit = UnityEngine.XR.XRSettings.isDeviceActive ? coneDegrees : Mathf.Min(coneDegrees, cam.fieldOfView * 0.5f - 2f);
        return Vector3.Angle(cam.transform.forward, to) <= limit;
    }

    /// <summary>InView for an object: uses the centre of its renderers (or its position).</summary>
    public static bool InView(Camera cam, GameObject go, float coneDegrees = 35f)
    {
        if (go == null || !go.activeInHierarchy) return true;
        var r = go.GetComponentInChildren<Renderer>();
        return InView(cam, r != null ? r.bounds.center : go.transform.position, coneDegrees);
    }

    public static bool IsFinite(Vector3 v) =>
        !(float.IsNaN(v.x) || float.IsNaN(v.y) || float.IsNaN(v.z) || float.IsInfinity(v.x) || float.IsInfinity(v.y) || float.IsInfinity(v.z));

    private static Material litBaseMaterial;

    public static Material MakeMaterial(Color color)
    {
        // Runtime primitives don't get a URP material in builds, so they render pink.
        // Assets/Resources holds CPR_Lit, plus CPR_LitEmissive and CPR_LitGhost, which keep
        // the emissive and transparent shader variants used below in the build.
        if (litBaseMaterial == null) litBaseMaterial = Resources.Load<Material>("CPR_Lit");
        if (litBaseMaterial == null)
        {
            Debug.LogError("[CPR] Missing Assets/Resources/CPR_Lit.mat; objects will render pink.");
            return new Material(Shader.Find("Hidden/InternalErrorShader")) { color = color };
        }
        return new Material(litBaseMaterial) { color = color };
    }

    /// <summary>See-through, softly glowing material (URP Lit or Built-in Standard).</summary>
    public static Material MakeGhostMaterial(Color color)
    {
        Material mat = MakeMaterial(color);
        if (mat.HasProperty("_Surface"))
        {
            // URP Lit -> Transparent / Alpha blend
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty("_SrcBlendAlpha")) mat.SetFloat("_SrcBlendAlpha", (float)UnityEngine.Rendering.BlendMode.One);
            if (mat.HasProperty("_DstBlendAlpha")) mat.SetFloat("_DstBlendAlpha", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHATEST_ON");
        }
        else
        {
            // Built-in Standard -> Fade
            mat.SetFloat("_Mode", 2f);
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_ALPHABLEND_ON");
        }
        if (mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", new Color(color.r, color.g, color.b) * 0.6f);
        }
        mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        return mat;
    }

    public static GameObject MakePrimitive(PrimitiveType type, string name, Transform parent, Material mat)
    {
        GameObject go = GameObject.CreatePrimitive(type);
        go.name = name;
        Collider c = go.GetComponent<Collider>();
        if (c != null) Object.Destroy(c);
        go.transform.SetParent(parent, false);
        var r = go.GetComponent<Renderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return go;
    }

    // ---------- uGUI builders (anchor-based) ----------

    public static RectTransform MakeRect(Transform parent, string name, Vector2 anchorMin, Vector2 anchorMax, params System.Type[] components)
    {
        var types = new System.Type[components.Length + 1];
        types[0] = typeof(RectTransform);
        components.CopyTo(types, 1);
        var go = new GameObject(name, types);
        go.transform.SetParent(parent, false);
        var rt = (RectTransform)go.transform;
        rt.anchorMin = anchorMin; rt.anchorMax = anchorMax;
        rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
        return rt;
    }

    public static Image MakeImage(Transform parent, string name, Vector2 min, Vector2 max, Color color)
    {
        var img = MakeRect(parent, name, min, max, typeof(Image)).GetComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    /// <summary>Image with rounded corners. cornerScale 1 = ~32 unit radius; smaller = rounder pills.</summary>
    public static Image MakeRounded(Transform parent, string name, Vector2 min, Vector2 max, Color color, float cornerScale = 1f)
    {
        var img = MakeImage(parent, name, min, max, color);
        img.sprite = RoundedSprite;
        img.type = UnityEngine.UI.Image.Type.Sliced;
        img.pixelsPerUnitMultiplier = cornerScale;
        return img;
    }

    public static Image MakeCircle(Transform parent, string name, Vector2 center, float size, Color color)
    {
        var img = MakeImage(parent, name, center, center, color);
        img.sprite = CircleSprite;
        img.rectTransform.sizeDelta = new Vector2(size, size);
        return img;
    }

    private static Sprite roundedSprite, circleSprite;
    public static Sprite RoundedSprite => roundedSprite != null ? roundedSprite : (roundedSprite = BuildRounded(128, 40));
    public static Sprite CircleSprite => circleSprite != null ? circleSprite : (circleSprite = BuildRounded(96, 48, false));

    private static Sprite BuildRounded(int size, int radius, bool sliced = true)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
            float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
            float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
            byte a = (byte)(Mathf.Clamp01(radius - d + 0.5f) * 255f);
            px[y * size + x] = new Color32(255, 255, 255, a);
        }
        tex.SetPixels32(px);
        tex.Apply(false, true);
        Vector4 border = sliced ? new Vector4(radius, radius, radius, radius) : Vector4.zero;
        return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect, border);
    }

    /// <summary>Adds a soft key light if the scene has no directional light.</summary>
    public static void EnsureLighting()
    {
        foreach (Light l in Object.FindObjectsByType<Light>(FindObjectsSortMode.None))
            if (l.type == LightType.Directional && l.enabled) return;
        var go = new GameObject("CPR Key Light (runtime)");
        var light = go.AddComponent<Light>();
        light.type = LightType.Directional;
        light.intensity = 1.1f;
        light.color = new Color(1f, 0.96f, 0.9f);
        light.shadows = LightShadows.Soft;
        go.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.55f, 0.62f, 0.7f);
        RenderSettings.ambientEquatorColor = new Color(0.4f, 0.42f, 0.45f);
        RenderSettings.ambientGroundColor = new Color(0.22f, 0.22f, 0.24f);
    }

    /// <summary>Sharp (TextMeshPro SDF) UI text that wraps inside its rect and may overflow below it.</summary>
    public static CPRText MakeText(Transform parent, string name, Vector2 min, Vector2 max, int size, TextAnchor align, Color color, FontStyle style = FontStyle.Normal)
    {
        var text = MakeRect(parent, name, min, max, typeof(CPRText)).GetComponent<CPRText>();
        text.fontSize = size; text.alignment = align; text.color = color; text.fontStyle = style;
        text.textWrappingMode = TMPro.TextWrappingModes.Normal;
        text.overflowMode = TMPro.TextOverflowModes.Overflow;
        text.richText = true;
        text.raycastTarget = false;
        return text;
    }

    public static Button MakeButton(Transform parent, string label, Vector2 min, Vector2 max, Color color, UnityEngine.Events.UnityAction click, out CPRText labelText)
    {
        var img = MakeRounded(parent, label + " Button", min, max, color, 1.4f);
        img.raycastTarget = true;
        var b = img.gameObject.AddComponent<Button>();
        StyleButton(b);
        if (click != null) b.onClick.AddListener(click);
        labelText = MakeText(img.transform, "Label", new Vector2(0.04f, 0.08f), new Vector2(0.96f, 0.92f), 30, TextAnchor.MiddleCenter, Color.white, FontStyle.Bold);
        labelText.text = label;
        return b;
    }
}

/// <summary>Scene names used by the CPR module inside the VR Motor Rehab project.</summary>
public static class CPRScenes
{
    public const string Hub = "CPRTraining";
    public const string Tutorial = "CPR_Tutorial";
    public const string Testing = "CPR_Testing";
}

/// <summary>Desktop keyboard shortcuts through the Input System (this project uses the new Input System only).</summary>
public static class CPRKeys
{
    public static bool Down(Key key)
    {
        var keyboard = Keyboard.current;
        return keyboard != null && keyboard[key].wasPressedThisFrame;
    }
}
