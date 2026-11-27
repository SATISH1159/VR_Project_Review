using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class CPRSceneUI : MonoBehaviour
{
    private int tutorialStep;
    private CPRText status;
    private CPRText metrics;
    private Button actionButton;
    private CPRSession session;
    private float tutorialStart;
    private bool tutorialStarted;

    private readonly string[] steps = {
        "Check that the scene is safe. Tap Next when ready.",
        "Check responsiveness and call for emergency help. Tap Next.",
        "Expose the chest and locate the center of the chest. Tap Next.",
        "Place both hands on the center of the chest. Click Start compressions, then press P steadily.",
        "Continue compressions. Aim for a steady 100–120 per minute in this practice demo."
    };

    private void Start()
    {
        // The Tutorial scene uses the VR guided tutorial instead of this dashboard.
        if (FindFirstObjectByType<CPRGuidedTutorial>() != null) { enabled = false; return; }
        session = FindFirstObjectByType<CPRSession>();
        BuildUI();
        Refresh();
    }

    private void Update()
    {
        // Desktop shortcut: Enter presses the main button on this screen.
        if (actionButton != null && (CPRKeys.Down(Key.Enter) || CPRKeys.Down(Key.NumpadEnter)))
            actionButton.onClick.Invoke();
        if (CPRKeys.Down(Key.Escape)) Load(CPRScenes.Hub);

        if (tutorialStarted && session != null && session.IsActive && Time.time - tutorialStart > 60f)
        {
            session.FinishTest(); tutorialStarted = false;
            status.text = "Tutorial practice complete. Review your rhythm, then continue to Testing.";
            actionButton.GetComponentInChildren<CPRText>().text = "Continue to Testing";
            actionButton.onClick.RemoveAllListeners();
            actionButton.onClick.AddListener(() => Load(CPRScenes.Testing));
        }
        if (metrics != null && session != null && session.IsActive)
            metrics.text = $"Compressions: {session.CompressionCount}\nRate: {session.CurrentRate:0} / min\nTime: {session.SessionSeconds:0}s";
    }

    private void BuildUI()
    {
        // World-space canvas so the dashboard is visible and clickable in VR (and with the mouse on desktop).
        if (CPRPatient.FindChest() != null) CPRVRUI.EnsureLighting();
        var canvas = CPRVRUI.CreateWorldCanvas("Training Dashboard", new Vector2(1280, 720), 0.0009f);
        // Follow the player's view; the content sits in the upper part of this canvas, so keep it lower.
        var follower = CPRFollowPanel.Attach(canvas.gameObject, 1.4f, 8f);
        Transform chestTarget = CPRPatient.FindChest();
        if (chestTarget != null) follower.AvoidObjects(chestTarget);
        var panel = MakePanel(canvas.transform, new Vector2(0.5f, 0.70f), new Vector2(0.66f, 0.42f));
        status = MakeText(panel, "", 27, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.70f), new Vector2(0.94f, 0.48f));
        metrics = MakeText(panel, "", 22, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.32f), new Vector2(0.94f, 0.16f));
        actionButton = MakeButton(panel, "Next", new Vector2(0.5f, 0.14f), new Vector2(0.34f, 0.18f), OnAction);
        if (SceneManager.GetActiveScene().name == CPRScenes.Tutorial) Refresh();
        else { status.text = "60-second CPR practice\nPress Start test, then place both hands on the chest and push at a steady rhythm (P on desktop)."; actionButton.GetComponentInChildren<CPRText>().text = "Start test"; actionButton.onClick.AddListener(() => { session.Begin(); status.text = "Test in progress. Keep a steady rhythm."; }); }
        MakeButton(canvas.transform, "CPR Menu", new Vector2(0.5f, 0.42f), new Vector2(0.2f, 0.075f), () => Load(CPRScenes.Hub));
    }

    private void OnAction()
    {
        if (SceneManager.GetActiveScene().name != CPRScenes.Tutorial) return;
        if (tutorialStep < steps.Length - 1) { tutorialStep++; Refresh(); }
        else if (!tutorialStarted) { tutorialStarted = true; tutorialStart = Time.time; session.Begin(); status.text = steps[tutorialStep]; }
    }

    private void Refresh()
    {
        if (status == null || SceneManager.GetActiveScene().name != CPRScenes.Tutorial) return;
        status.text = $"GUIDED TUTORIAL  •  Step {tutorialStep + 1}/{steps.Length}\n\n{steps[tutorialStep]}";
        actionButton.GetComponentInChildren<CPRText>().text = tutorialStep < steps.Length - 1 ? "Next" : (tutorialStarted ? "Practice running" : "Start practice");
    }

    private void Load(string scene)
    {
        if (!Application.CanStreamedLevelBeLoaded(scene))
        {
            Debug.LogWarning($"[CPR] The '{scene}' scene isn't in the build settings.");
            if (status != null) status.text = $"The {scene} scene isn't in the build settings.";
            return;
        }
        SceneManager.LoadScene(scene);
    }

    private static RectTransform MakePanel(Transform parent, Vector2 anchor, Vector2 size)
    {
        var go = new GameObject("Dashboard Panel", typeof(Image)); go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>(); rt.anchorMin = rt.anchorMax = anchor; rt.sizeDelta = new Vector2(1280f * size.x, 720f * size.y); rt.anchoredPosition = Vector2.zero;
        var img = go.GetComponent<Image>();
        img.sprite = CPRVRUI.RoundedSprite; img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 1.2f;
        img.color = new Color(0.055f, 0.10f, 0.14f, 0.97f);
        // Red accent line along the top
        var accent = CPRVRUI.MakeRounded(rt, "Accent", new Vector2(0.06f, 0.955f), new Vector2(0.2f, 0.97f), new Color(0.90f, 0.29f, 0.23f), 4f);
        accent.raycastTarget = false;
        return rt;
    }
    private static CPRText MakeText(Transform parent, string value, int size, TextAnchor align, Vector2 anchor, Vector2 dimensions)
    {
        var go = new GameObject("Dashboard Text", typeof(CPRText)); go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>(); rt.anchorMin = rt.anchorMax = anchor; rt.sizeDelta = ParentSize(parent, dimensions); rt.anchoredPosition = Vector2.zero;
        var text = go.GetComponent<CPRText>(); text.text = value; text.fontSize = size; text.alignment = align; text.color = Color.white;
        text.textWrappingMode = TMPro.TextWrappingModes.Normal; text.overflowMode = TMPro.TextOverflowModes.Overflow; text.richText = true; return text;
    }
    private static Button MakeButton(Transform parent, string label, Vector2 anchor, Vector2 dimensions, UnityEngine.Events.UnityAction click)
    {
        var go = new GameObject(label, typeof(Image), typeof(Button)); go.transform.SetParent(parent, false);
        var rt = go.GetComponent<RectTransform>(); rt.anchorMin = rt.anchorMax = anchor; rt.sizeDelta = ParentSize(parent, dimensions); rt.anchoredPosition = Vector2.zero;
        var img = go.GetComponent<Image>();
        img.sprite = CPRVRUI.RoundedSprite; img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 1.6f;
        img.color = label == "Main Menu" ? new Color(0.20f, 0.27f, 0.33f) : new Color(0.13f, 0.52f, 0.70f);
        var b = go.GetComponent<Button>(); CPRVRUI.StyleButton(b); b.onClick.AddListener(click);
        var text = MakeText(go.transform, label, 24, TextAnchor.MiddleCenter, new Vector2(0.5f, 0.5f), new Vector2(0.92f, 0.85f)); text.raycastTarget = false; text.fontStyle = FontStyle.Bold; return b;
    }

    private static void Fill(RectTransform rt, Vector2 min, Vector2 max)
    {
        rt.anchorMin = min; rt.anchorMax = max;
        rt.sizeDelta = Vector2.zero; rt.anchoredPosition = Vector2.zero;
    }

    private static Vector2 ParentSize(Transform parent, Vector2 dimensions)
    {
        var parentRect = parent as RectTransform;
        Vector2 size = parentRect != null ? parentRect.rect.size : new Vector2(1280f, 720f);
        return new Vector2(size.x * dimensions.x, size.y * dimensions.y);
    }
}
