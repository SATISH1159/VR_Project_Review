/// <summary>
/// Live exercise state that the Scoreboard reads. Implemented by each
/// rehabilitation exercise (Object Placement, Target Reach).
/// </summary>
public interface IExerciseProgress
{
    int Repetitions { get; }
    int TargetRepetitions { get; }
    float ElapsedSeconds { get; }
    string HandName { get; }
    string LastFeedback { get; }

    /// <summary>Exercise-specific figure shown on the scoreboard (e.g. accuracy or reach).</summary>
    string StatValue { get; }
}
