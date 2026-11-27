using UnityEngine;
using TMPro;

/// <summary>
/// Shows the player's CPR practice results on the CPR Training menu.
/// The values are saved by CPRSession when a 60-second practice test ends.
/// </summary>
public class CPRHubInfo : MonoBehaviour
{
    public TMP_Text resultsText;

    private void Start()
    {
        if (resultsText == null) return;
        int tests = PlayerPrefs.GetInt("CPR_Practices", 0);
        if (tests == 0)
        {
            resultsText.text = "Start with the Guided Tutorial, then try the 60-second Practice Test.";
            return;
        }
        float best = PlayerPrefs.GetFloat("CPR_BestScore", 0f);
        resultsText.text = string.Format("Practice tests: {0}   •   Best rhythm score: {1:F0} / 100", tests, best);
    }
}
