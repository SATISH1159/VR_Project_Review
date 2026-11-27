using UnityEngine;
using UnityEngine.Serialization;
using TMPro;

/// <summary>
/// Live scoreboard for a rehabilitation exercise. Reads the exercise state
/// every frame and shows reps, an exercise-specific stat, time, hand and
/// the latest feedback message. Text is only rebuilt when a value changes,
/// so it creates no per-frame garbage (important for smooth VR).
/// </summary>
public class Scoreboard : MonoBehaviour
{
    [Tooltip("Exercise component that implements IExerciseProgress (TargetZone, TargetReach)")]
    public MonoBehaviour exercise;

    [Header("Values")]
    public TMP_Text subtitleText;
    public TMP_Text repetitionsValue;
    [FormerlySerializedAs("accuracyValue")]
    public TMP_Text statValue;
    public TMP_Text timeValue;
    public TMP_Text handValue;
    public TMP_Text feedbackText;

    [Tooltip("Bar that grows from left to right as repetitions are completed")]
    public RectTransform progressFill;

    [TextArea] public string idleFeedback = "Pick up the block and place it on the green zone.";

    private IExerciseProgress progress;
    private int lastReps = -1;
    private int lastTarget = -1;
    private int lastSeconds = -1;
    private string lastStat;
    private string lastHand;
    private string lastFeedback;

    private void Awake()
    {
        progress = exercise as IExerciseProgress;
        if (exercise != null && progress == null)
            Debug.LogWarning("Scoreboard: " + exercise.name + " does not implement IExerciseProgress.", this);

        if (subtitleText != null)
            subtitleText.text = "Motor Rehabilitation  •  Level: " + RehabSettings.DifficultyName;
    }

    private void Update()
    {
        if (progress == null) return;

        int reps = progress.Repetitions;
        int target = Mathf.Max(1, progress.TargetRepetitions);
        if (reps != lastReps || target != lastTarget)
        {
            lastReps = reps;
            lastTarget = target;
            if (repetitionsValue != null) repetitionsValue.text = reps + " / " + target;
            if (progressFill != null)
                progressFill.anchorMax = new Vector2((float)reps / target, progressFill.anchorMax.y);
        }

        int seconds = Mathf.FloorToInt(progress.ElapsedSeconds);
        if (seconds != lastSeconds)
        {
            lastSeconds = seconds;
            if (timeValue != null) timeValue.text = (seconds / 60) + ":" + (seconds % 60).ToString("00");
            RefreshStat();
        }

        string hand = progress.HandName;
        if (hand != lastHand)
        {
            lastHand = hand;
            if (handValue != null) handValue.text = hand;
        }

        string feedback = progress.LastFeedback;
        if (feedback != lastFeedback)
        {
            lastFeedback = feedback;
            if (feedbackText != null)
                feedbackText.text = string.IsNullOrEmpty(feedback) ? idleFeedback : feedback;
            RefreshStat();
        }
    }

    // The stat builds a string, so it is refreshed on events and once a second rather than every frame
    private void RefreshStat()
    {
        string stat = progress.StatValue;
        if (stat == lastStat) return;
        lastStat = stat;
        if (statValue != null) statValue.text = stat;
    }
}
