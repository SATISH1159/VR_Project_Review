using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Draws an ECG (heartbeat) trace with a LineRenderer and sweeps a bright
/// pulse along it, like a patient monitor. The trace lies in local XY,
/// centred on the transform, running along local X.
/// </summary>
[ExecuteAlways]
[RequireComponent(typeof(LineRenderer))]
public class HeartbeatLine : MonoBehaviour
{
    public enum Style
    {
        [Tooltip("Repeating PQRST beats along the whole length.")]
        Continuous,
        [Tooltip("Flat line, one large beat, then a heart loop (wall-art style).")]
        HeartSignature
    }

    [Header("Shape")]
    public Style style = Style.Continuous;
    [Tooltip("Total length of the trace (metres).")]
    public float length = 6.8f;
    [Tooltip("Height of the main (R) spike (metres).")]
    public float amplitude = 0.22f;

    [Header("Continuous")]
    [Tooltip("Distance between heartbeats (metres).")]
    public float beatSpacing = 1.4f;
    [Tooltip("Points per beat. Higher = sharper spikes.")]
    public int samplesPerBeat = 160;

    [Header("Heart Signature")]
    [Tooltip("Where the first beat sits along the line (0 = left end, 1 = right end).")]
    [Range(0f, 1f)] public float beatPosition = 0.35f;
    [Tooltip("Number of beats before the heart. Spaced by Beat Spacing, with varying heights.")]
    [Min(0)] public int beatCount = 1;
    [Tooltip("Show the heart loop.")]
    public bool showHeart = true;
    [Tooltip("Where the heart loop sits along the line (0 = left end, 1 = right end).")]
    [Range(0f, 1f)] public float heartPosition = 0.7f;
    [Tooltip("Width of the heart loop (metres).")]
    public float heartSize = 0.3f;

    [Header("Look")]
    public Color baseColor = new Color(0.23f, 0.51f, 0.96f, 0.45f);
    public Color pulseColor = new Color(0.75f, 0.9f, 1f, 1f);
    [Tooltip("Length of the bright pulse tail (metres).")]
    public float pulseLength = 1.2f;
    [Tooltip("Pulse travel speed (metres per second).")]
    public float sweepSpeed = 1.8f;

    // Beat outline for the signature style: x in units of amplitude * 0.35, y in units of amplitude.
    private static readonly Vector2[] SignatureBeat =
    {
        new Vector2(-2.4f, 0f), new Vector2(-1.8f, 0.33f), new Vector2(-1.3f, -0.22f),
        new Vector2(-0.5f, 1f), new Vector2(0.3f, -0.8f), new Vector2(1.0f, 0.35f),
        new Vector2(1.5f, -0.05f), new Vector2(1.9f, 0.15f), new Vector2(2.3f, 0f)
    };

    // Height of each successive beat relative to Amplitude, so repeated beats fluctuate.
    private static readonly float[] BeatScale = { 0.75f, 1f, 0.6f, 0.9f, 0.7f, 1f };

    private const float ResampleStep = 0.02f;
    // Rebuilding a line's colours is expensive and the pulse moves slowly, so refresh at a low rate
    private const float PulseUpdateInterval = 1f / 15f;

    private LineRenderer line;
    private float sweep;
    private float pulseTimer;
    private readonly Gradient gradient = new Gradient();
    private readonly GradientColorKey[] colorKeys = new GradientColorKey[5];
    private readonly GradientAlphaKey[] alphaKeys = new GradientAlphaKey[5];

    private void OnEnable()
    {
        line = GetComponent<LineRenderer>();
        line.useWorldSpace = false;
        Build();
        ApplyGradient(Application.isPlaying ? 0f : 0.5f);
    }

    private void OnValidate()
    {
        if (line == null) line = GetComponent<LineRenderer>();
        if (line == null) return;
        Build();
        ApplyGradient(0.5f);
    }

    private void Update()
    {
        if (!Application.isPlaying) return;
        pulseTimer += Time.deltaTime;
        if (pulseTimer < PulseUpdateInterval) return;

        float w = pulseLength / length;
        sweep = Mathf.Repeat(sweep + pulseTimer * sweepSpeed / length, 1f + w);
        pulseTimer = 0f;
        ApplyGradient(sweep);
    }

    private void Build()
    {
        var points = style == Style.HeartSignature ? BuildSignature() : BuildContinuous();
        line.positionCount = points.Count;
        line.SetPositions(points.ToArray());
    }

    private List<Vector3> BuildContinuous()
    {
        int beats = Mathf.Max(1, Mathf.RoundToInt(length / beatSpacing));
        int count = beats * Mathf.Max(8, samplesPerBeat) + 1;
        var points = new List<Vector3>(count);
        float half = length * 0.5f;
        for (int i = 0; i < count; i++)
        {
            float u = (float)i / (count - 1);
            float beatPhase = Mathf.Repeat(u * beats, 1f);
            points.Add(new Vector3(-half + u * length, Wave(beatPhase) * amplitude, 0f));
        }
        return points;
    }

    private List<Vector3> BuildSignature()
    {
        float half = length * 0.5f;
        var path = new List<Vector3> { new Vector3(-half, 0f, 0f) };

        float firstBeatX = -half + beatPosition * length;
        for (int b = 0; b < beatCount; b++)
        {
            float beatX = firstBeatX + b * beatSpacing;
            float amp = amplitude * BeatScale[b % BeatScale.Length];
            float unit = amp * 0.35f;
            foreach (var p in SignatureBeat)
                path.Add(new Vector3(beatX + p.x * unit, p.y * amp, 0f));
        }

        if (!showHeart)
        {
            path.Add(new Vector3(half, 0f, 0f));
            return Resample(path, ResampleStep);
        }

        // Classic parametric heart, tip resting on the baseline. Starting at the tip
        // and sweeping a full turn draws the left lobe first, so the line loops through it.
        float heartX = -half + heartPosition * length;
        float k = heartSize / 32f;
        const int heartSamples = 120;
        for (int i = 0; i <= heartSamples; i++)
        {
            float t = Mathf.PI + 2f * Mathf.PI * i / heartSamples;
            float s = Mathf.Sin(t);
            float x = 16f * s * s * s;
            float y = 13f * Mathf.Cos(t) - 5f * Mathf.Cos(2f * t) - 2f * Mathf.Cos(3f * t) - Mathf.Cos(4f * t) + 17f;
            path.Add(new Vector3(heartX + x * k, y * k, 0f));
        }

        path.Add(new Vector3(half, 0f, 0f));
        return Resample(path, ResampleStep);
    }

    // Evenly spaced points so the colour gradient (and the pulse) moves at a constant speed.
    private static List<Vector3> Resample(List<Vector3> path, float step)
    {
        var result = new List<Vector3> { path[0] };
        float carry = 0f;
        for (int i = 1; i < path.Count; i++)
        {
            Vector3 a = path[i - 1], b = path[i];
            float seg = Vector3.Distance(a, b);
            float d = step - carry;
            while (d <= seg)
            {
                result.Add(Vector3.Lerp(a, b, d / seg));
                d += step;
            }
            carry = seg - (d - step);
        }
        result.Add(path[path.Count - 1]);
        return result;
    }

    // One PQRST complex over phase 0..1, R peak normalised to 1.
    private static float Wave(float u)
    {
        return 0.12f * Gauss(u, 0.18f, 0.025f)   // P
             - 0.15f * Gauss(u, 0.36f, 0.008f)   // Q
             + 1.00f * Gauss(u, 0.40f, 0.010f)   // R
             - 0.30f * Gauss(u, 0.44f, 0.010f)   // S
             + 0.25f * Gauss(u, 0.65f, 0.045f);  // T
    }

    private static float Gauss(float x, float mu, float sigma)
    {
        float d = (x - mu) / sigma;
        return Mathf.Exp(-0.5f * d * d);
    }

    private void ApplyGradient(float head)
    {
        float w = pulseLength / length;
        SetKey(0, 0f, head, w);
        SetKey(1, head - w, head, w);
        SetKey(2, head, head, w);
        SetKey(3, head + 0.004f, head, w);
        SetKey(4, 1f, head, w);

        gradient.SetKeys(colorKeys, alphaKeys);
        line.colorGradient = gradient;
    }

    private void SetKey(int index, float x, float head, float w)
    {
        x = Mathf.Clamp01(x);
        Color c = (x >= head - w && x <= head)
            ? Color.Lerp(baseColor, pulseColor, (x - (head - w)) / w)
            : baseColor;
        colorKeys[index] = new GradientColorKey(c, x);
        alphaKeys[index] = new GradientAlphaKey(c.a, x);
    }
}
