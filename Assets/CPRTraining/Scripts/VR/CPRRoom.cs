using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Builds a simple CPR training room (floor and walls with colliders, ceiling with lights,
/// a door, an AED cabinet, a CPR poster and a training mat) when a CPR scene loads.
/// The floor stops the XR rig from falling. It's built at runtime, so nothing is saved
/// into the scenes; to turn it off in a scene, add an empty object named "No CPR Room".
/// </summary>
public static class CPRRoom
{
    public const string RootName = "CPR Room";

    public const float Width = 7f, Depth = 8f, Height = 2.9f;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        bool cprScene = Object.FindFirstObjectByType<CPRSession>() != null
                     || Object.FindFirstObjectByType<CPRSceneUI>() != null
                     || Object.FindFirstObjectByType<CPRGuidedTutorial>() != null;
        if (!cprScene) return;
        foreach (GameObject root in scene.GetRootGameObjects())
            if (root.name.StartsWith(RootName) || root.name == "No CPR Room") return;
        Build(scene);
    }

    public static GameObject Build(Scene scene)
    {
        // Floor level: top of an existing "Floor" object, otherwise 0.
        GameObject existingFloor = GameObject.Find("Floor");
        float floorY = existingFloor != null && existingFloor.TryGetComponent(out Renderer fr) ? fr.bounds.max.y : 0f;
        float roomFloor = existingFloor != null ? floorY - 0.003f : floorY;

        Transform chest = CPRPatient.FindChest();
        Vector3 center = chest != null ? new Vector3(chest.position.x, 0f, chest.position.z) : new Vector3(0f, 0f, 1f);

        var root = new GameObject(RootName + " (runtime)");
        SceneManager.MoveGameObjectToScene(root, scene);
        root.transform.position = new Vector3(center.x, roomFloor, center.z);
        Transform r = root.transform;

        // ---- materials
        Material floorMat = Lit(new Color(0.80f, 0.79f, 0.76f), 0.25f);
        floorMat.mainTexture = TileTexture(new Color(0.93f, 0.92f, 0.89f), new Color(0.70f, 0.69f, 0.66f));
        floorMat.mainTextureScale = new Vector2(Width / 0.6f, Depth / 0.6f);
        Material wallMat = Lit(new Color(0.86f, 0.89f, 0.90f), 0.1f);
        Material wainscotMat = Lit(new Color(0.46f, 0.62f, 0.67f), 0.2f);
        Material trimMat = Lit(new Color(0.30f, 0.34f, 0.37f), 0.3f);
        Material ceilingMat = Lit(new Color(0.95f, 0.95f, 0.95f), 0f);
        Material lightPanelMat = Emissive(new Color(1f, 0.98f, 0.94f), 1.6f);
        Material doorMat = Lit(new Color(0.55f, 0.40f, 0.28f), 0.35f);
        Material metalMat = Lit(new Color(0.78f, 0.80f, 0.82f), 0.8f);
        Material aedMat = Lit(new Color(0.10f, 0.62f, 0.35f), 0.4f);
        Material matMat = Lit(new Color(0.16f, 0.36f, 0.66f), 0.15f);

        float hw = Width * 0.5f, hd = Depth * 0.5f, t = 0.1f;

        // Give the scene's own floor block the same tiles so it blends into the room.
        if (existingFloor != null && existingFloor.TryGetComponent(out Renderer efr))
        {
            var m = new Material(floorMat);
            Vector3 size = efr.bounds.size;
            m.mainTextureScale = new Vector2(size.x / 0.6f, size.z / 0.6f);
            efr.sharedMaterial = m;
        }

        // ---- floor and walls (with colliders so the rig stands on them)
        Box(r, "Room Floor", new Vector3(0f, -0.05f, 0f), new Vector3(Width, 0.1f, Depth), floorMat, true);
        Box(r, "Wall Front", new Vector3(0f, Height / 2, hd + t / 2), new Vector3(Width + 2 * t, Height, t), wallMat, true);
        Box(r, "Wall Back", new Vector3(0f, Height / 2, -hd - t / 2), new Vector3(Width + 2 * t, Height, t), wallMat, true);
        Box(r, "Wall Left", new Vector3(-hw - t / 2, Height / 2, 0f), new Vector3(t, Height, Depth), wallMat, true);
        Box(r, "Wall Right", new Vector3(hw + t / 2, Height / 2, 0f), new Vector3(t, Height, Depth), wallMat, true);
        Box(r, "Ceiling", new Vector3(0f, Height + 0.05f, 0f), new Vector3(Width + 2 * t, 0.1f, Depth + 2 * t), ceilingMat, false);

        // Lower wall panelling and skirting
        float wh = 1.0f, wt = 0.02f;
        Box(r, "Panel Front", new Vector3(0f, wh / 2, hd - wt / 2), new Vector3(Width, wh, wt), wainscotMat, false);
        Box(r, "Panel Back", new Vector3(0f, wh / 2, -hd + wt / 2), new Vector3(Width, wh, wt), wainscotMat, false);
        Box(r, "Panel Left", new Vector3(-hw + wt / 2, wh / 2, 0f), new Vector3(wt, wh, Depth), wainscotMat, false);
        Box(r, "Panel Right", new Vector3(hw - wt / 2, wh / 2, 0f), new Vector3(wt, wh, Depth), wainscotMat, false);
        Box(r, "Rail Front", new Vector3(0f, wh, hd - 0.03f), new Vector3(Width, 0.04f, 0.04f), trimMat, false);
        Box(r, "Rail Back", new Vector3(0f, wh, -hd + 0.03f), new Vector3(Width, 0.04f, 0.04f), trimMat, false);
        Box(r, "Rail Left", new Vector3(-hw + 0.03f, wh, 0f), new Vector3(0.04f, 0.04f, Depth), trimMat, false);
        Box(r, "Rail Right", new Vector3(hw - 0.03f, wh, 0f), new Vector3(0.04f, 0.04f, Depth), trimMat, false);

        // Ceiling light panels + one soft fill light
        for (int i = -1; i <= 1; i += 2)
            for (int j = -1; j <= 1; j += 2)
                Box(r, "Ceiling Light", new Vector3(i * 1.4f, Height - 0.01f, j * 1.8f), new Vector3(1.1f, 0.02f, 0.55f), lightPanelMat, false);
        var fill = new GameObject("Room Fill Light").AddComponent<Light>();
        fill.transform.SetParent(r, false);
        fill.transform.localPosition = new Vector3(0f, Height - 0.3f, 0f);
        fill.type = LightType.Point;
        fill.range = 9f;
        fill.intensity = 1.4f;
        fill.color = new Color(1f, 0.97f, 0.92f);
        fill.shadows = LightShadows.None;

        // Door on the back wall
        Box(r, "Door Frame", new Vector3(-1.8f, 1.08f, -hd + 0.02f), new Vector3(1.12f, 2.16f, 0.04f), trimMat, false);
        Box(r, "Door", new Vector3(-1.8f, 1.05f, -hd + 0.045f), new Vector3(1.0f, 2.1f, 0.03f), doorMat, false);
        Box(r, "Door Handle", new Vector3(-1.42f, 1.0f, -hd + 0.08f), new Vector3(0.14f, 0.025f, 0.03f), metalMat, false);

        // AED cabinet on the right wall
        Box(r, "AED Cabinet", new Vector3(hw - 0.09f, 1.45f, 1.2f), new Vector3(0.16f, 0.5f, 0.4f), aedMat, false);
        Label(r, "AED Label", new Vector3(hw - 0.175f, 1.5f, 1.2f), Quaternion.Euler(0f, 90f, 0f),
              new Vector2(380, 300), 0.001f, new Color(0f, 0f, 0f, 0f),
              "<size=110><b>AED</b></size>\n<size=40>DEFIBRILLATOR</size>", Color.white);

        // CPR steps poster on the front wall
            Label(r, "CPR Poster", new Vector3(1.2f, 1.65f, hd - 0.03f), Quaternion.identity,
              new Vector2(900, 1000), 0.0011f, new Color(0.98f, 0.97f, 0.95f, 1f),
              "<size=72><b><color=#d9473a>HANDS-ONLY CPR</color></b></size>\n\n" +
              "<b>1  CHECK</b>\nScene safe? Tap and shout.\nNormal breathing?\n\n" +
              "<b>2  CALL 112</b>\nSend someone for an AED.\n\n" +
              "<b>3  PUSH</b>\nCentre of the chest\nHard and fast: 100–120 / min\n5–6 cm deep, full recoil",
              new Color(0.12f, 0.16f, 0.2f));

        // Training mat under the patient
        if (chest != null)
        {
            Vector3 head = CPRPatient.HeadDirection(chest.position);
            var mat = Box(r, "Training Mat", Vector3.zero, new Vector3(1.0f, 0.015f, 2.1f), matMat, false).transform;
            mat.position = new Vector3(chest.position.x, roomFloor + 0.0075f + (existingFloor != null ? 0.003f : 0f), chest.position.z) - head * 0.25f;
            mat.rotation = Quaternion.LookRotation(head, Vector3.up);
        }

        CPRVRUI.EnsureLighting();
        RenderSettings.ambientSkyColor = new Color(0.62f, 0.66f, 0.70f);
        RenderSettings.ambientEquatorColor = new Color(0.52f, 0.54f, 0.56f);
        RenderSettings.ambientGroundColor = new Color(0.35f, 0.35f, 0.36f);
        return root;
    }

    // ------------------------------------------------------------------ helpers

    private static GameObject Box(Transform parent, string name, Vector3 localPos, Vector3 size, Material mat, bool collider)
    {
        GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
        go.name = name;
        go.transform.SetParent(parent, false);
        go.transform.localPosition = localPos;
        go.transform.localScale = size;
        var rend = go.GetComponent<Renderer>();
        rend.sharedMaterial = mat;
        rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        if (!collider) Object.Destroy(go.GetComponent<Collider>());
        return go;
    }

    private static void Label(Transform parent, string name, Vector3 localPos, Quaternion localRot, Vector2 size, float scale,
                              Color background, string text, Color textColor)
    {
        Canvas c = CPRVRUI.CreateWorldCanvas(name, size, scale);
        c.transform.SetParent(parent, false);
        c.transform.localPosition = localPos;
        c.transform.localRotation = localRot;
        c.transform.localScale = Vector3.one * scale;
        if (background.a > 0f) CPRVRUI.MakeRounded(c.transform, "Background", Vector2.zero, Vector2.one, background, 1.2f);
        CPRText label = CPRVRUI.MakeText(c.transform, "Text", new Vector2(0.07f, 0.05f), new Vector2(0.93f, 0.95f), 44, TextAnchor.MiddleLeft, textColor);
        label.supportRichText = true;
        label.lineSpacing = 1.1f;
        if (background.a <= 0f) label.alignment = TextAnchor.MiddleCenter;
    }

    private static Material Lit(Color color, float smoothness)
    {
        Material m = CPRVRUI.MakeMaterial(color);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
        return m;
    }

    private static Material Emissive(Color color, float intensity)
    {
        Material m = Lit(color, 0f);
        if (m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", color * intensity);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        return m;
    }

    private static Texture2D TileTexture(Color tile, Color grout)
    {
        const int n = 128;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
        var px = new Color[n * n];
        var rng = new System.Random(7);
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                bool line = x < 2 || y < 2;
                float noise = (float)rng.NextDouble() * 0.03f - 0.015f;
                Color c = line ? grout : tile + new Color(noise, noise, noise, 0f);
                c.a = 1f;
                px[y * n + x] = c;
            }
        tex.SetPixels(px);
        tex.Apply(true);
        return tex;
    }
}
