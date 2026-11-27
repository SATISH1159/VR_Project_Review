using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Shows the correct CPR hand position on the patient's chest: two glowing, see-through
/// guide hands (heel of the bottom hand on the centre of the chest, other hand on top
/// with fingers interlocked and pointing away from the rescuer), a vertical line for
/// "shoulders over hands", and a short label. Created by the guided tutorial.
/// </summary>
public class CPRHandPositionGuide : MonoBehaviour
{
    public enum Mode { Hidden, Placement, Compressions }

    public Color ghostColor = new Color(0.35f, 0.9f, 1f, 0.5f);
    public float shoulderLineHeight = 0.28f;

    private Mode mode;
    private Vector3 chest, headDir;
    private Transform handsRoot;
    private GameObject shoulderLine;
    private Canvas label;
    private CPRText labelText;
    private Material ghostMat, lineMat;
    private float alpha;

    public static CPRHandPositionGuide Create(Transform parent, Vector3 chestPosition, Vector3 headDirection)
    {
        var go = new GameObject("Hand Position Guide");
        go.transform.SetParent(parent, false);
        var guide = go.AddComponent<CPRHandPositionGuide>();
        guide.chest = chestPosition;
        guide.headDir = headDirection.sqrMagnitude > 0.001f ? headDirection.normalized : Vector3.forward;
        guide.Build();
        guide.SetMode(Mode.Hidden);
        return guide;
    }

    public void SetMode(Mode newMode)
    {
        mode = newMode;
        if (label == null) return;
        label.gameObject.SetActive(mode != Mode.Hidden);
        shoulderLine.SetActive(mode == Mode.Placement);
        labelText.text = mode == Mode.Placement
            ? "<b>Heel of hand on the centre of the chest</b>\nOther hand on top, fingers interlocked\nShoulders straight above your hands"
            : "<b>Push straight down 5–6 cm</b>\nLet the chest rise fully each time";
    }

    // ------------------------------------------------------------------ build

    private void Build()
    {
        transform.position = chest;
        ghostMat = CPRVRUI.MakeGhostMaterial(ghostColor);
        lineMat = CPRVRUI.MakeGhostMaterial(new Color(1f, 1f, 1f, 0.55f));

        handsRoot = new GameObject("Guide Hands").transform;
        handsRoot.SetParent(transform, false);
        handsRoot.localPosition = new Vector3(0f, 0.014f, 0f);

        // Bottom hand: palm down, heel on the chest point, fingers pointing away from the rescuer.
        BuildFlatHand("Bottom Hand", 1f, 8f, Vector3.zero);
        // Top hand: on the back of the bottom hand, fingers curled down between them (interlocked).
        BuildFlatHand("Top Hand", -1f, 38f, new Vector3(0.009f, 0.026f, 0.008f));

        // "Shoulders over hands" line straight up from the chest
        shoulderLine = new GameObject("Shoulder Line");
        shoulderLine.transform.SetParent(transform, false);
        var line = CPRVRUI.MakePrimitive(PrimitiveType.Cylinder, "Line", shoulderLine.transform, lineMat).transform;
        line.localPosition = new Vector3(0f, shoulderLineHeight * 0.5f + 0.03f, 0f);
        line.localScale = new Vector3(0.007f, shoulderLineHeight * 0.5f, 0.007f);
        var dot = CPRVRUI.MakePrimitive(PrimitiveType.Sphere, "Shoulder Dot", shoulderLine.transform, lineMat).transform;
        dot.localPosition = new Vector3(0f, shoulderLineHeight + 0.03f, 0f);
        dot.localScale = Vector3.one * 0.03f;

        // Small label beside the chest, toward the head
        label = CPRVRUI.CreateWorldCanvas("Hand Guide Label", new Vector2(640f, 170f), 0.0005f);
        label.transform.SetParent(transform, true);
        label.transform.position = chest + headDir * 0.32f + Vector3.up * 0.16f;
        var bg = CPRVRUI.MakeRounded(label.transform, "Background", Vector2.zero, Vector2.one, new Color(0.04f, 0.09f, 0.13f, 0.9f), 1.4f);
        labelText = CPRVRUI.MakeText(bg.transform, "Text", new Vector2(0.05f, 0.06f), new Vector2(0.95f, 0.94f), 30, TextAnchor.MiddleCenter, new Color(0.75f, 0.95f, 1f));
        labelText.supportRichText = true;
        labelText.lineSpacing = 1.05f;
    }

    private void BuildFlatHand(string name, float mirror, float curl, Vector3 offset)
    {
        var hand = new GameObject(name).transform;
        hand.SetParent(handsRoot, false);
        hand.localPosition = offset;

        Part(PrimitiveType.Sphere, "Heel", hand, new Vector3(0f, 0f, 0.012f), new Vector3(0.066f, 0.028f, 0.05f));
        Part(PrimitiveType.Sphere, "Palm", hand, new Vector3(0f, 0f, 0.052f), new Vector3(0.082f, 0.026f, 0.098f));

        float[] xs = { -0.027f, -0.009f, 0.009f, 0.026f };       // index -> pinky
        float[] lengths = { 0.070f, 0.078f, 0.073f, 0.058f };
        for (int i = 0; i < 4; i++)
            Finger(hand, new Vector3(xs[i] * mirror, 0f, 0.094f - (i == 3 ? 0.006f : 0f)), lengths[i], 0.0175f, curl, 0f);
        Finger(hand, new Vector3(-0.043f * mirror, 0f, 0.035f), 0.056f, 0.021f, curl * 0.3f, -mirror * 40f);
    }

    private void Finger(Transform hand, Vector3 basePos, float length, float width, float curl, float yaw)
    {
        var joint = new GameObject("Finger").transform;
        joint.SetParent(hand, false);
        joint.localPosition = basePos;
        joint.localRotation = Quaternion.Euler(curl, yaw, 0f);
        var bone = CPRVRUI.MakePrimitive(PrimitiveType.Capsule, "Bone", joint, ghostMat).transform;
        bone.localRotation = Quaternion.Euler(90f, 0f, 0f);
        bone.localPosition = new Vector3(0f, 0f, length * 0.5f);
        bone.localScale = new Vector3(width, length * 0.5f + width * 0.5f, width);
    }

    private void Part(PrimitiveType type, string name, Transform parent, Vector3 pos, Vector3 scale)
    {
        var t = CPRVRUI.MakePrimitive(type, name, parent, ghostMat).transform;
        t.localPosition = pos;
        t.localScale = scale;
    }

    // ------------------------------------------------------------------ update

    private void Update()
    {
        Camera cam = Camera.main;
        if (cam != null)
        {
            // Fingers point across the chest, away from the rescuer.
            Vector3 across = chest - cam.transform.position; across.y = 0f;
            across -= Vector3.Project(across, headDir);
            if (across.sqrMagnitude < 0.0004f) across = Vector3.Cross(Vector3.up, headDir);
            transform.rotation = Quaternion.LookRotation(across.normalized, Vector3.up);

            if (label != null && label.gameObject.activeSelf)
            {
                label.transform.position = chest + headDir * 0.32f + Vector3.up * 0.16f;
                Vector3 look = label.transform.position - cam.transform.position;
                if (look.sqrMagnitude > 0.0001f) label.transform.rotation = Quaternion.LookRotation(look.normalized, Vector3.up);
            }
        }

        // Hands show while placing; during compressions only when the player's hands are off the chest.
        var detector = CPRCompressionDetector.Instance;
        bool handsOn = detector != null && detector.HandsOnChest;
        bool show = mode == Mode.Placement || (mode == Mode.Compressions && !handsOn);
        alpha = Mathf.MoveTowards(alpha, show ? 1f : 0f, Time.deltaTime * 3f);
        handsRoot.gameObject.SetActive(alpha > 0.01f);

        float pulse = 0.75f + 0.25f * Mathf.Sin(Time.time * 3f);
        Color c = ghostColor; c.a = ghostColor.a * alpha * pulse;
        ghostMat.color = c;
        if (ghostMat.HasProperty("_BaseColor")) ghostMat.SetColor("_BaseColor", c);
    }
}
