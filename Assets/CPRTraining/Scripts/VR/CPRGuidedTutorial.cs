using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Step-by-step VR CPR tutorial (hands-only) for the Tutorial scene:
/// scene safety -> responsiveness -> call for help -> check breathing ->
/// hand placement -> 30 guided compressions -> 60 s practice -> summary.
/// Every physical step can also be skipped with the panel button for desktop testing.
/// </summary>
public class CPRGuidedTutorial : MonoBehaviour
{
    private enum Step { Welcome, SceneSafety, Responsiveness, CallForHelp, CheckBreathing, HandPlacement, GuidedCompressions, ContinuousPractice, Complete }
    private enum Tone { Neutral, Good, Warn }

    [Header("Practice settings")]
    public int guidedCompressions = 30;
    public float practiceSeconds = 60f;
    public float metronomeBpm = 110f;
    public float breathingCheckSeconds = 6f;
    public string emergencyNumber = "112";

    [Header("Audio")]
    public bool metronome = true;
    [Range(0f, 1f)] public float volume = 0.6f;

    // ---- palette
    private static readonly Color CardColor = new Color(0.055f, 0.10f, 0.14f, 0.97f);
    private static readonly Color CardEdge = new Color(0.20f, 0.32f, 0.40f, 1f);
    private static readonly Color Accent = new Color(0.90f, 0.29f, 0.23f);
    private static readonly Color Blue = new Color(0.13f, 0.52f, 0.70f);
    private static readonly Color Slate = new Color(0.20f, 0.27f, 0.33f);
    private static readonly Color Green = new Color(0.33f, 0.86f, 0.52f);
    private static readonly Color Amber = new Color(1f, 0.76f, 0.28f);
    private static readonly Color Muted = new Color(0.66f, 0.76f, 0.83f);
    private static readonly Color Faint = new Color(1f, 1f, 1f, 0.10f);

    private static readonly string[] StepNames = { "Safety", "Response", "Call", "Breathing", "Hands", "30 pushes", "Keep going" };

    // UI
    private Canvas canvas;
    private CPRFollowPanel follower;
    private CPRText followLabel;
    private CPRText stepLabel, titleText, bodyText, feedbackText, primaryLabel, secondaryLabel;
    private Image feedbackChip, progressFill;
    private Image[] dots;
    private CPRText[] dotLabels;
    private Image[] connectors;
    private Button primaryButton, secondaryButton;
    private RectTransform bodyRect;
    private GameObject gauges;
    private CPRText counterValue, counterCaption, rateValue, depthValue;
    private RectTransform rateNeedle, depthNeedle;

    // Scene references
    private CPRSession session;
    private CPRCompressionDetector detector;
    private Transform chest;
    private Vector3 headDir;
    private GameObject shoulderMarker, chestRing;
    private CPRHandPositionGuide handGuide;

    // Step state
    private Step step;
    private float stepTime;
    private float progress;
    private bool stepComplete;
    private float completeTime;
    private float yawStart, yawMin, yawMax;
    private int taps;
    private bool handInShoulderZone;
    private bool callPlaced;
    private float gazeTime;
    private float handsOnTime;
    private float nextBeat;
    private float lastCompressionTime;
    private float shownDepth;
    private bool simMode;

    // Audio
    private AudioSource audioSource;
    private AudioClip clickClip, chimeClip, tapClip;

    private void Start()
    {
        session = CPRSession.Instance != null ? CPRSession.Instance : FindFirstObjectByType<CPRSession>();
        detector = CPRCompressionDetector.Instance != null ? CPRCompressionDetector.Instance : FindFirstObjectByType<CPRCompressionDetector>();
        if (session == null) session = new GameObject("CPR Session").AddComponent<CPRSession>();
        if (detector == null) detector = session.gameObject.AddComponent<CPRCompressionDetector>();
        session.CompressionDetailed += OnCompression;

        chest = CPRPatient.FindChest();
        headDir = chest != null ? CPRPatient.HeadDirection(chest.position) : Vector3.forward;

        simMode = CPRVRUI.SimulatorMode;
        CPRVRUI.EnsureLighting();
        SetupAudio();
        BuildMarkers();
        BuildPanel();
        follower = CPRFollowPanel.Attach(canvas.gameObject, 1.35f, 20f);
        // Keep the panel away from, and out of the line of sight of, the chest, markers and guide hands.
        follower.AvoidObjects(chest, transform);
        GoTo(Step.Welcome);
    }

    private void OnDestroy()
    {
        if (session != null) session.CompressionDetailed -= OnCompression;
    }

    // ------------------------------------------------------------------ flow

    private void GoTo(Step next)
    {
        step = next;
        stepTime = 0f; progress = 0f; stepComplete = false; shownDepth = 0f;
        SetFeedback("", Tone.Neutral);
        SetMarkers(false, false);
        if (handGuide != null)
            handGuide.SetMode(next == Step.HandPlacement ? CPRHandPositionGuide.Mode.Placement :
                              next == Step.GuidedCompressions || next == Step.ContinuousPractice ? CPRHandPositionGuide.Mode.Compressions :
                              CPRHandPositionGuide.Mode.Hidden);

        bool compressing = next == Step.GuidedCompressions || next == Step.ContinuousPractice;
        gauges.SetActive(compressing);
        bodyRect.anchorMin = new Vector2(0.06f, compressing ? 0.555f : next == Step.Complete ? 0.27f : 0.40f);
        bodyText.fontSize = next == Step.Complete ? 31 : 34;

        int number = (int)next;
        stepLabel.text = next == Step.Welcome ? "GUIDED CPR TUTORIAL" :
                         next == Step.Complete ? "GUIDED CPR TUTORIAL   ·   COMPLETE" :
                         $"GUIDED CPR TUTORIAL   ·   STEP {number} OF {StepNames.Length}";
        UpdateDots();

        secondaryLabel.text = "Recenter";
        secondaryButton.onClick.RemoveAllListeners();
        secondaryButton.onClick.AddListener(Recenter);
        primaryButton.onClick.RemoveAllListeners();
        primaryButton.onClick.AddListener(OnPrimary);
        primaryLabel.text = "Skip step  ›";

        switch (next)
        {
            case Step.Welcome:
                titleText.text = "Hands-only CPR";
                bodyText.text = "Learn what to do when someone collapses and isn't breathing normally.\n\nYou'll act out each step with your hands. To press a button, point at it and pull the trigger, or touch it with your fingertip.";
                primaryLabel.text = "Start tutorial  ›";
                break;

            case Step.SceneSafety:
                titleText.text = "Check the scene is safe";
                bodyText.text = "Before you go near, look for danger: traffic, fire, electricity or water.\n\nTurn your head to look left and right.";
                yawStart = HeadYaw(); yawMin = 0f; yawMax = 0f;
                break;

            case Step.Responsiveness:
                titleText.text = "Check for a response";
                bodyText.text = "Tap the person firmly on the shoulders and shout \"Are you okay?\"\n\nTap the glowing yellow marker on the shoulder twice.";
                taps = 0; handInShoulderZone = false;
                SetMarkers(true, false);
                break;

            case Step.CallForHelp:
                titleText.text = "Call for help";
                bodyText.text = $"No response. Call {emergencyNumber} now, or ask someone nearby to call.\n\nAsk a bystander to find and bring an AED (defibrillator).";
                primaryLabel.text = $"Call {emergencyNumber}  +  get AED";
                callPlaced = false;
                break;

            case Step.CheckBreathing:
                titleText.text = "Check breathing";
                bodyText.text = "Watch the chest for 5 to 10 seconds. Is it rising and falling normally?\n\nKeep looking at the highlighted chest.";
                gazeTime = 0f;
                SetMarkers(false, true);
                break;

            case Step.HandPlacement:
                titleText.text = "Place your hands";
                bodyText.text = "Heel of one hand on the centre of the chest, other hand on top, fingers interlocked.\n\nMatch the glowing guide hands on the chest: arms straight, shoulders over your hands.";
                handsOnTime = 0f;
                SetMarkers(false, true);
                break;

            case Step.GuidedCompressions:
                titleText.text = $"Give {guidedCompressions} compressions";
                bodyText.text = "Push hard and fast to the beat; let the chest come all the way back up.";
                counterCaption.text = "COMPRESSIONS";
                BeginCompressions();
                SetMarkers(false, true);
                break;

            case Step.ContinuousPractice:
                titleText.text = "Keep going";
                bodyText.text = "Don't stop until help or an AED arrives. Swap every 2 minutes if you can.";
                counterCaption.text = "SECONDS LEFT";
                BeginCompressions();
                SetMarkers(false, true);
                break;

            case Step.Complete:
                if (session.IsActive) session.End();
                titleText.text = "Tutorial complete";
                bodyText.text = Summary();
                primaryLabel.text = "Go to Test  ›";
                secondaryLabel.text = "Practice again";
                secondaryButton.onClick.RemoveAllListeners();
                secondaryButton.onClick.AddListener(() => GoTo(Step.GuidedCompressions));
                Play(chimeClip);
                break;
        }
        string hint = SimulatorHint(next);
        if (simMode && hint != null)
            bodyText.text += $"\n<size=26><color=#7fd3ff><b>Simulator:</b> {hint}</color></size>";

        UpdateProgress();
        UpdateGauges();
    }

    private string SimulatorHint(Step s)
    {
        switch (s)
        {
            case Step.Welcome: return "press ] to control the right hand, aim its ray at a button with the mouse, then press Space twice (pull and release). Enter also works.";
            case Step.SceneSafety: return "press H to control the head, then hold the right mouse button and look left and right.";
            case Step.Responsiveness: return "press ] for the right hand, then move it with W A S D (and Q / E for down / up) onto the yellow marker. Pull it back and touch it again.";
            case Step.CallForHelp: return "aim the right-hand ray at the red button and press Space twice.";
            case Step.CheckBreathing: return "press H, then hold the right mouse button and look down at the blue ring.";
            case Step.HandPlacement: return "move one hand onto the blue ring with W A S D and Q / E — one hand is enough in the simulator.";
            case Step.GuidedCompressions:
            case Step.ContinuousPractice: return "hand on the ring, tap Space to the beat (P also works).";
            default: return null;
        }
    }

    /// <summary>In the simulator, Space both compresses and clicks; ignore clicks right after a compression.</summary>
    private bool IgnoreClick()
    {
        bool compressing = step == Step.GuidedCompressions || step == Step.ContinuousPractice;
        if (!simMode || !compressing) return false;
        bool handOnChest = detector != null && (detector.LeftOnChest || detector.RightOnChest);
        return handOnChest || Time.time - lastCompressionTime < 0.5f;
    }

    private void OnPrimary()
    {
        if (IgnoreClick()) return;
        switch (step)
        {
            case Step.Welcome: GoTo(Step.SceneSafety); break;
            case Step.CallForHelp:
                if (!callPlaced)
                {
                    callPlaced = true; stepTime = 0f;
                    SetFeedback($"Calling {emergencyNumber}…  Put the phone on speaker and follow the dispatcher.", Tone.Good);
                    primaryLabel.text = "Continue  ›";
                }
                else Advance();
                break;
            case Step.Complete: SceneManager.LoadScene(CPRScenes.Testing); break;
            default:
                if (session.IsActive) session.End();
                Advance();
                break;
        }
    }

    private void Advance()
    {
        if (step < Step.Complete) GoTo(step + 1);
    }

    private void MarkComplete(string message)
    {
        if (stepComplete) return;
        stepComplete = true; completeTime = Time.time;
        progress = 1f;
        SetFeedback(message, Tone.Good);
        Play(chimeClip);
        foreach (var h in CPRHand.All) h.Pulse(0.5f, 0.12f);
    }

    private void Update()
    {
        stepTime += Time.deltaTime;
        PulseMarkers();

        // Desktop shortcuts: Enter = main button, Backspace = recenter, Esc = main menu. (R is the simulator's reset key.)
        if (CPRKeys.Down(Key.Enter) || CPRKeys.Down(Key.NumpadEnter)) primaryButton.onClick.Invoke();
        if (CPRKeys.Down(Key.Backspace)) secondaryButton.onClick.Invoke();
        if (CPRKeys.Down(Key.Escape)) SceneManager.LoadScene(CPRScenes.Hub);
        if (CPRKeys.Down(Key.F)) ToggleFollow();

        if (stepComplete)
        {
            if (Time.time - completeTime > 1.8f) Advance();
            UpdateProgress();
            return;
        }

        switch (step)
        {
            case Step.SceneSafety: UpdateSceneSafety(); break;
            case Step.Responsiveness: UpdateResponsiveness(); break;
            case Step.CallForHelp:
                if (callPlaced)
                {
                    progress = Mathf.Clamp01(stepTime / 2.5f);
                    if (progress >= 1f) MarkComplete("Help is on the way.");
                }
                break;
            case Step.CheckBreathing: UpdateBreathing(); break;
            case Step.HandPlacement: UpdateHandPlacement(); break;
            case Step.GuidedCompressions:
            case Step.ContinuousPractice: UpdateCompressions(); break;
        }
        UpdateProgress();
    }

    // ------------------------------------------------------------------ steps

    private void UpdateSceneSafety()
    {
        float yaw = Mathf.DeltaAngle(yawStart, HeadYaw());
        yawMin = Mathf.Min(yawMin, yaw); yawMax = Mathf.Max(yawMax, yaw);
        float left = Mathf.Clamp01(-yawMin / 50f), right = Mathf.Clamp01(yawMax / 50f);
        progress = (left + right) * 0.5f;
        SetFeedback(left < 1f && right < 1f ? "‹  Look left and right  ›" : left < 1f ? "‹  Now look to your left" : right < 1f ? "Now look to your right  ›" : "", Tone.Neutral);
        if (left >= 1f && right >= 1f) MarkComplete("The scene is safe. Approach the person.");
    }

    private void UpdateResponsiveness()
    {
        if (shoulderMarker == null) { MarkComplete("No response."); return; }
        bool inZone = false;
        foreach (CPRHand h in CPRHand.All)
            if (h.PalmPoint != null && Vector3.Distance(h.PalmPoint.position, shoulderMarker.transform.position) < 0.15f) inZone = true;
        if (inZone && !handInShoulderZone)
        {
            taps++;
            Play(tapClip);
            foreach (var h in CPRHand.All) h.Pulse(0.6f, 0.06f);
            if (taps == 1) SetFeedback("\"Are you okay?\"   Tap once more", Tone.Neutral);
        }
        handInShoulderZone = inZone;
        progress = taps / 2f;
        if (taps >= 2) MarkComplete("No response. Get help immediately.");
    }

    private void UpdateBreathing()
    {
        Camera cam = Camera.main;
        if (cam == null || chest == null)
        {
            progress = stepTime / breathingCheckSeconds;
            if (progress >= 1f) MarkComplete("Not breathing normally. Start CPR now.");
            return;
        }
        Vector3 toChest = chest.position - cam.transform.position;
        bool looking = Vector3.Angle(cam.transform.forward, toChest) < 22f;
        if (looking) gazeTime += Time.deltaTime;
        progress = gazeTime / breathingCheckSeconds;
        if (looking) SetFeedback($"Watching the chest…   {Mathf.Max(0f, breathingCheckSeconds - gazeTime):0} s", Tone.Neutral);
        else SetFeedback("Look down at the highlighted chest", Tone.Warn);
        if (gazeTime >= breathingCheckSeconds) MarkComplete("Not breathing normally. Start CPR now.");
    }

    private void UpdateHandPlacement()
    {
        if (detector.HandsOnChest) handsOnTime += Time.deltaTime;
        else handsOnTime = Mathf.Max(0f, handsOnTime - Time.deltaTime * 2f);
        progress = handsOnTime / 1.5f;

        if (detector.HandsOnChest) SetFeedback("Good — hold your hands there", Tone.Good);
        else if (detector.LeftOnChest || detector.RightOnChest) SetFeedback("Bring your other hand onto the chest too", Tone.Warn);
        else SetFeedback("Move both hands onto the highlighted ring", Tone.Neutral);

        if (handsOnTime >= 1.5f) MarkComplete("Hands in position. Get ready to push.");
    }

    private void BeginCompressions()
    {
        session.Begin();
        nextBeat = Time.time + 0.5f;
        lastCompressionTime = Time.time;
        // Hand tracking can lose the lower hand while one hand covers the other.
        if (CPRHand.AnyHandTracked)
            SetFeedback("Using hand tracking: for the most reliable depth readings, pick up the controllers.", Tone.Warn);
    }

    private void UpdateCompressions()
    {
        if (metronome && Time.time >= nextBeat)
        {
            Play(clickClip, 0.7f);
            nextBeat += 60f / Mathf.Max(30f, metronomeBpm);
            if (nextBeat < Time.time) nextBeat = Time.time + 60f / metronomeBpm;
        }

        UpdateGauges();

        if (step == Step.GuidedCompressions)
        {
            progress = (float)session.CompressionCount / guidedCompressions;
            if (session.CompressionCount >= guidedCompressions)
            {
                session.End();
                MarkComplete($"{guidedCompressions} compressions done. Now keep going.");
                return;
            }
        }
        else
        {
            progress = session.SessionSeconds / practiceSeconds;
            if (session.SessionSeconds >= practiceSeconds)
            {
                session.End();
                GoTo(Step.Complete);
                return;
            }
        }

        if (Time.time - lastCompressionTime > 3f)
            SetFeedback(detector.HandsOnChest ? "Push down now — follow the beat" : "Put both hands on the chest and push  (P on desktop)", Tone.Warn);
    }

    private void OnCompression(CPRSession.CompressionInfo info)
    {
        if (step != Step.GuidedCompressions && step != Step.ContinuousPractice) return;
        lastCompressionTime = Time.time;
        if (info.HasDepth) shownDepth = info.Depth;

        string rate = info.Rate <= 0f ? "" :
            info.Rate < CPRSession.TargetRateMin ? "Faster" :
            info.Rate > CPRSession.TargetRateMax ? "A bit slower" : "Good rate";
        string depth = !info.HasDepth ? "" :
            info.Depth < CPRSession.TargetDepthMin ? "Push harder" :
            info.Depth > CPRSession.TargetDepthMax ? "Not so deep" : "Good depth";
        string recoil = info.FullRecoil ? "" : "Let the chest come all the way up";

        bool good = (rate == "" || rate == "Good rate") && (depth == "" || depth == "Good depth") && recoil == "";
        string text = Join(rate, depth, recoil);
        if (text == "") text = "Good — keep the rhythm";
        SetFeedback(text, good ? Tone.Good : Tone.Warn);
    }

    private string Summary()
    {
        if (session == null || session.CompressionCount == 0)
            return "You've seen every step. Next time, try the compressions with your hands on the chest.\n\nChoose Practice again, or go to the Test.";
        string text = $"Compressions:  {session.CompressionCount}\nAverage rate:  {session.AverageRate:0} / min   (target 100–120)";
        if (session.RateSamples > 0) text += $"\nAt target rate:  {100f * session.RateInTargetCount / session.RateSamples:0}%";
        if (session.DepthSamples > 0) text += $"\nAverage depth:  {session.AverageDepth * 100f:0.0} cm   ·   at target depth {100f * session.DepthInTargetCount / session.DepthSamples:0}%";
        text += $"\nFull recoil:  {100f * session.RecoilGoodCount / session.CompressionCount:0}%";
        text += "\n\nPractice only — not a substitute for certified CPR training.";
        return text;
    }

    private static string Join(params string[] parts)
    {
        string s = "";
        foreach (string p in parts) if (!string.IsNullOrEmpty(p)) s += (s.Length > 0 ? "   ·   " : "") + p;
        return s;
    }

    private float HeadYaw()
    {
        Camera cam = Camera.main;
        return cam != null ? cam.transform.eulerAngles.y : 0f;
    }

    private void Recenter()
    {
        if (IgnoreClick()) return;
        if (CPRRigPlacer.Instance != null) CPRRigPlacer.Instance.Place();
        StartCoroutine(PlaceNextFrame());
    }

    private IEnumerator PlaceNextFrame()
    {
        yield return null;
        if (follower != null) follower.Snap();
        else CPRVRUI.PlacePanel(canvas.transform);
    }

    private void ToggleFollow()
    {
        if (follower == null) return;
        follower.SetFollow(!follower.follow);
        followLabel.text = follower.follow ? "Follow: On" : "Follow: Off";
    }

    // ------------------------------------------------------------------ UI updates

    private void SetFeedback(string text, Tone tone)
    {
        feedbackText.text = text;
        feedbackChip.gameObject.SetActive(!string.IsNullOrEmpty(text));
        Color c = tone == Tone.Good ? Green : tone == Tone.Warn ? Amber : Muted;
        feedbackText.color = tone == Tone.Neutral ? Color.white : c;
        feedbackChip.color = new Color(c.r, c.g, c.b, tone == Tone.Neutral ? 0.12f : 0.18f);
    }

    private void UpdateProgress()
    {
        if (progressFill == null) return;
        if (float.IsNaN(progress) || float.IsInfinity(progress)) progress = 0f;
        float p = Mathf.Clamp01(progress);
        progressFill.rectTransform.anchorMax = new Vector2(p, 1f);
        progressFill.gameObject.SetActive(p > 0.01f);
    }

    private void UpdateDots()
    {
        int current = (int)step - 1; // Welcome = -1, Complete = 7
        for (int i = 0; i < dots.Length; i++)
        {
            bool done = i < current || step == Step.Complete;
            bool now = i == current;
            dots[i].color = done ? Green : now ? Accent : new Color(1f, 1f, 1f, 0.18f);
            dots[i].rectTransform.sizeDelta = Vector2.one * (now ? 34f : 24f);
            dotLabels[i].color = now ? Color.white : done ? Green : Muted * new Color(1, 1, 1, 0.7f);
            dotLabels[i].fontStyle = now ? FontStyle.Bold : FontStyle.Normal;
            if (i < connectors.Length) connectors[i].color = i < current || step == Step.Complete ? Green : Faint;
        }
    }

    private void UpdateGauges()
    {
        if (gauges == null || !gauges.activeSelf) return;

        if (step == Step.GuidedCompressions)
            counterValue.text = $"{session.CompressionCount}<size=36><color=#8fa6b5> / {guidedCompressions}</color></size>";
        else
            counterValue.text = $"{Mathf.CeilToInt(Mathf.Max(0f, practiceSeconds - session.SessionSeconds))}<size=36><color=#8fa6b5>  ·  {session.CompressionCount} pushes</color></size>";

        // Rate gauge: 60–160 /min
        float rate = session.CurrentRate;
        SetNeedle(rateNeedle, rate, 60f, 160f, rate > 0f);
        bool rateOk = rate >= CPRSession.TargetRateMin && rate <= CPRSession.TargetRateMax;
        rateValue.text = rate > 0f ? $"{rate:0} /min" : "— /min";
        rateValue.color = rate <= 0f ? Muted : rateOk ? Green : Amber;

        // Depth gauge: 0–8 cm (live while pushing, otherwise last measured)
        float live = detector != null ? detector.CurrentDepth * detector.depthScale : 0f;
        float d = Mathf.Max(live, shownDepth * (Time.time - lastCompressionTime < 0.6f ? 1f : 0f));
        bool hasDepth = live > 0.003f || session.DepthSamples > 0;
        SetNeedle(depthNeedle, d * 100f, 0f, 8f, hasDepth);
        bool depthOk = d >= CPRSession.TargetDepthMin && d <= CPRSession.TargetDepthMax;
        depthValue.text = hasDepth ? $"{d * 100f:0.0} cm" : "— cm";
        depthValue.color = !hasDepth ? Muted : depthOk ? Green : Amber;
    }

    private static void SetNeedle(RectTransform needle, float value, float min, float max, bool visible)
    {
        needle.gameObject.SetActive(visible);
        float t = Mathf.Clamp01((value - min) / (max - min));
        needle.anchorMin = new Vector2(t, -0.35f);
        needle.anchorMax = new Vector2(t, 1.35f);
        needle.sizeDelta = new Vector2(8f, 0f);
        needle.anchoredPosition = Vector2.zero;
    }

    // ------------------------------------------------------------------ markers

    private void BuildMarkers()
    {
        if (chest == null) return;
        shoulderMarker = CPRVRUI.MakePrimitive(PrimitiveType.Sphere, "Shoulder Tap Marker", transform, CPRVRUI.MakeMaterial(new Color(1f, 0.8f, 0.25f)));
        shoulderMarker.transform.position = chest.position + headDir * 0.2f + Vector3.up * 0.03f;
        shoulderMarker.transform.localScale = Vector3.one * 0.08f;

        chestRing = CPRVRUI.MakePrimitive(PrimitiveType.Cylinder, "Chest Highlight", transform, CPRVRUI.MakeMaterial(new Color(0.25f, 0.85f, 1f)));
        chestRing.transform.position = chest.position - Vector3.up * 0.01f;
        chestRing.transform.localScale = new Vector3(0.24f, 0.004f, 0.24f);
        SetMarkers(false, false);

        handGuide = CPRHandPositionGuide.Create(transform, chest.position, headDir);
    }

    private void SetMarkers(bool shoulder, bool chestOn)
    {
        if (shoulderMarker != null) shoulderMarker.SetActive(shoulder);
        if (chestRing != null) chestRing.SetActive(chestOn);
    }

    private void PulseMarkers()
    {
        float s = 1f + 0.12f * Mathf.Sin(Time.time * 5f);
        if (shoulderMarker != null && shoulderMarker.activeSelf) shoulderMarker.transform.localScale = Vector3.one * 0.08f * s;
        if (chestRing != null && chestRing.activeSelf) chestRing.transform.localScale = new Vector3(0.24f * s, 0.004f, 0.24f * s);
    }

    // ------------------------------------------------------------------ panel layout

    private void BuildPanel()
    {
        // 1400 x 960 units at 0.8 mm per unit = 1.12 m x 0.77 m
        // 1400 x 960 units at 0.7 mm = 0.98 m x 0.67 m, shown 1.35 m away
        canvas = CPRVRUI.CreateWorldCanvas("Guided Tutorial Panel", new Vector2(1400f, 960f), 0.0007f);
        Transform root = canvas.transform;

        // Card with a thin edge and a red accent line
        CPRVRUI.MakeRounded(root, "Edge", Vector2.zero, Vector2.one, CardEdge);
        var card = CPRVRUI.MakeRounded(root, "Card", Vector2.zero, Vector2.one, CardColor).rectTransform;
        card.offsetMin = new Vector2(3f, 3f); card.offsetMax = new Vector2(-3f, -3f);
        CPRVRUI.MakeRounded(card, "Accent", new Vector2(0.06f, 0.965f), new Vector2(0.22f, 0.975f), Accent, 4f);

        // Header
        stepLabel = CPRVRUI.MakeText(card, "Step", new Vector2(0.06f, 0.90f), new Vector2(0.76f, 0.955f), 26, TextAnchor.MiddleLeft, Muted, FontStyle.Bold);
        CPRVRUI.MakeButton(card, "Follow: On", new Vector2(0.78f, 0.895f), new Vector2(0.94f, 0.955f), Slate, ToggleFollow, out followLabel);
        followLabel.fontSize = 22;

        // Step tracker
        var tracker = CPRVRUI.MakeRect(card, "Step Tracker", new Vector2(0.06f, 0.78f), new Vector2(0.94f, 0.89f));
        int n = StepNames.Length;
        dots = new Image[n]; dotLabels = new CPRText[n]; connectors = new Image[n - 1];
        for (int i = 0; i < n; i++)
        {
            float x = (i + 0.5f) / n;
            if (i < n - 1)
            {
                var line = CPRVRUI.MakeImage(tracker, "Connector", new Vector2(x, 0.70f), new Vector2((i + 1.5f) / n, 0.70f), Faint);
                line.rectTransform.sizeDelta = new Vector2(0f, 4f);
                connectors[i] = line;
            }
        }
        for (int i = 0; i < n; i++)
        {
            float x = (i + 0.5f) / n;
            dots[i] = CPRVRUI.MakeCircle(tracker, "Dot " + (i + 1), new Vector2(x, 0.70f), 24f, Faint);
            dotLabels[i] = CPRVRUI.MakeText(tracker, "Dot Label", new Vector2(x - 0.5f / n, 0f), new Vector2(x + 0.5f / n, 0.38f), 22, TextAnchor.MiddleCenter, Muted);
            dotLabels[i].text = StepNames[i];
        }

        // Title + body
        titleText = CPRVRUI.MakeText(card, "Title", new Vector2(0.06f, 0.665f), new Vector2(0.94f, 0.765f), 58, TextAnchor.MiddleLeft, Color.white, FontStyle.Bold);
        bodyText = CPRVRUI.MakeText(card, "Body", new Vector2(0.06f, 0.40f), new Vector2(0.94f, 0.655f), 34, TextAnchor.UpperLeft, new Color(0.92f, 0.95f, 0.97f));
        bodyText.lineSpacing = 1.15f;
        bodyRect = bodyText.rectTransform;

        BuildGauges(card);

        // Feedback chip
        feedbackChip = CPRVRUI.MakeRounded(card, "Feedback Chip", new Vector2(0.06f, 0.285f), new Vector2(0.94f, 0.37f), Faint, 1.6f);
        feedbackText = CPRVRUI.MakeText(feedbackChip.transform, "Feedback", new Vector2(0.03f, 0f), new Vector2(0.97f, 1f), 32, TextAnchor.MiddleLeft, Color.white, FontStyle.Bold);

        // Progress bar
        CPRVRUI.MakeRounded(card, "Progress Track", new Vector2(0.06f, 0.235f), new Vector2(0.94f, 0.25f), Faint, 6f);
        var fillHolder = CPRVRUI.MakeRect(card, "Progress Fill Holder", new Vector2(0.06f, 0.235f), new Vector2(0.94f, 0.25f));
        progressFill = CPRVRUI.MakeRounded(fillHolder, "Fill", Vector2.zero, new Vector2(0f, 1f), Green, 6f);

        // Buttons
        primaryButton = CPRVRUI.MakeButton(card, "Start", new Vector2(0.56f, 0.06f), new Vector2(0.94f, 0.185f), Accent, OnPrimary, out primaryLabel);
        secondaryButton = CPRVRUI.MakeButton(card, "Recenter", new Vector2(0.31f, 0.06f), new Vector2(0.54f, 0.185f), Blue, Recenter, out secondaryLabel);
        CPRVRUI.MakeButton(card, "CPR Menu", new Vector2(0.06f, 0.06f), new Vector2(0.29f, 0.185f), Slate, () => { if (!IgnoreClick()) SceneManager.LoadScene(CPRScenes.Hub); }, out _);
    }

    private void BuildGauges(Transform card)
    {
        gauges = CPRVRUI.MakeRect(card, "Live Gauges", new Vector2(0.06f, 0.385f), new Vector2(0.94f, 0.545f)).gameObject;
        Transform g = gauges.transform;

        // Big counter
        var counterBox = CPRVRUI.MakeRounded(g, "Counter", new Vector2(0f, 0f), new Vector2(0.30f, 1f), new Color(1f, 1f, 1f, 0.06f)).transform;
        counterCaption = CPRVRUI.MakeText(counterBox, "Caption", new Vector2(0.08f, 0.66f), new Vector2(0.92f, 0.92f), 22, TextAnchor.MiddleLeft, Muted, FontStyle.Bold);
        counterValue = CPRVRUI.MakeText(counterBox, "Value", new Vector2(0.08f, 0.08f), new Vector2(0.98f, 0.70f), 72, TextAnchor.MiddleLeft, Color.white, FontStyle.Bold);
        counterValue.supportRichText = true;

        rateValue = BuildGauge(g, "RATE", "per minute", new Vector2(0.33f, 0f), new Vector2(0.655f, 1f), 60f, 160f, 100f, 120f, "60", "160", out rateNeedle);
        depthValue = BuildGauge(g, "DEPTH", "centimetres", new Vector2(0.675f, 0f), new Vector2(1f, 1f), 0f, 8f, 5f, 6f, "0", "8", out depthNeedle);
    }

    private static CPRText BuildGauge(Transform parent, string caption, string unit, Vector2 min, Vector2 max,
                                   float lo, float hi, float targetLo, float targetHi, string loLabel, string hiLabel, out RectTransform needle)
    {
        var box = CPRVRUI.MakeRounded(parent, caption + " Gauge", min, max, new Color(1f, 1f, 1f, 0.06f)).transform;
        CPRVRUI.MakeText(box, "Caption", new Vector2(0.07f, 0.66f), new Vector2(0.6f, 0.92f), 22, TextAnchor.MiddleLeft, Muted, FontStyle.Bold).text = caption;
        var value = CPRVRUI.MakeText(box, "Value", new Vector2(0.4f, 0.62f), new Vector2(0.93f, 0.95f), 34, TextAnchor.MiddleRight, Color.white, FontStyle.Bold);

        var track = CPRVRUI.MakeRounded(box, "Track", new Vector2(0.07f, 0.34f), new Vector2(0.93f, 0.48f), new Color(1f, 1f, 1f, 0.12f), 6f).rectTransform;
        float a = (targetLo - lo) / (hi - lo), b = (targetHi - lo) / (hi - lo);
        CPRVRUI.MakeRounded(track, "Target Zone", new Vector2(a, 0f), new Vector2(b, 1f), new Color(0.33f, 0.86f, 0.52f, 0.85f), 6f);
        var n = CPRVRUI.MakeRounded(track, "Needle", new Vector2(0f, -0.35f), new Vector2(0f, 1.35f), Color.white, 8f);
        needle = n.rectTransform;
        needle.sizeDelta = new Vector2(8f, 0f);
        needle.gameObject.SetActive(false);

        CPRVRUI.MakeText(box, "Low", new Vector2(0.07f, 0.06f), new Vector2(0.3f, 0.30f), 20, TextAnchor.MiddleLeft, Muted).text = loLabel;
        CPRVRUI.MakeText(box, "Target", new Vector2(0.2f, 0.06f), new Vector2(0.8f, 0.30f), 20, TextAnchor.MiddleCenter, new Color(0.33f, 0.86f, 0.52f)).text = $"target {targetLo:0}–{targetHi:0}";
        CPRVRUI.MakeText(box, "High", new Vector2(0.7f, 0.06f), new Vector2(0.93f, 0.30f), 20, TextAnchor.MiddleRight, Muted).text = hiLabel;
        return value;
    }

    // ------------------------------------------------------------------ audio

    private void SetupAudio()
    {
        audioSource = gameObject.AddComponent<AudioSource>();
        audioSource.playOnAwake = false;
        audioSource.spatialBlend = 0f;
        clickClip = MakeTone("Metronome", 0.035f, new[] { 1800f }, 60f);
        tapClip = MakeTone("Tap", 0.06f, new[] { 420f }, 40f);
        chimeClip = MakeTone("Chime", 0.45f, new[] { 880f, 1320f }, 6f);
    }

    private void Play(AudioClip clip, float scale = 1f)
    {
        if (audioSource != null && clip != null) audioSource.PlayOneShot(clip, volume * scale);
    }

    internal static AudioClip MakeTone(string name, float seconds, float[] freqs, float decay)
    {
        const int rate = 44100;
        int count = Mathf.CeilToInt(seconds * rate);
        var data = new float[count];
        for (int i = 0; i < count; i++)
        {
            float t = (float)i / rate;
            float v = 0f;
            for (int f = 0; f < freqs.Length; f++)
            {
                float start = f * seconds * 0.25f;
                if (t < start) continue;
                v += Mathf.Sin(2f * Mathf.PI * freqs[f] * (t - start)) * Mathf.Exp(-(t - start) * decay);
            }
            data[i] = v * 0.5f / freqs.Length;
        }
        var clip = AudioClip.Create(name, count, 1, rate, false);
        clip.SetData(data, 0);
        return clip;
    }
}
