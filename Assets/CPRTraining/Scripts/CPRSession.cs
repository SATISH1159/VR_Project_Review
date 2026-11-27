using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

public class CPRSession : MonoBehaviour
{
    // Practice targets used for feedback (adult CPR guidance: 100-120/min, 5-6 cm).
    public const float TargetRateMin = 100f;
    public const float TargetRateMax = 120f;
    public const float TargetDepthMin = 0.05f;
    public const float TargetDepthMax = 0.06f;

    public struct CompressionInfo
    {
        public int Count;
        public float Rate;       // compressions per minute, 0 for the first one
        public float Depth;      // metres, only valid when HasDepth
        public bool HasDepth;
        public bool FullRecoil;
    }

    public static CPRSession Instance { get; private set; }
    public event Action<int, float> CompressionRegistered;
    public event Action<CompressionInfo> CompressionDetailed;

    public int CompressionCount { get; private set; }
    public float CurrentRate { get; private set; }
    public float SessionSeconds { get; private set; }
    public bool IsActive { get; private set; }
    public bool IsTutorial => SceneManager.GetActiveScene().name == CPRScenes.Tutorial;

    public float LastDepth { get; private set; } = -1f;
    public int RateSamples { get; private set; }
    public int RateInTargetCount { get; private set; }
    public int DepthSamples { get; private set; }
    public int DepthInTargetCount { get; private set; }
    public int RecoilGoodCount { get; private set; }
    public float AverageRate => RateSamples > 0 ? rateSum / RateSamples : 0f;
    public float AverageDepth => DepthSamples > 0 ? depthSum / DepthSamples : 0f;

    private float lastCompression = -1f;
    private float rateSum;
    private float depthSum;

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (IsActive) SessionSeconds += Time.deltaTime;
        // Desktop compression key. (Space is the XR Interaction Simulator's trigger key, so P is used instead.)
        if (IsActive && CPRKeys.Down(Key.P)) RegisterCompression();
        if (IsActive && SceneManager.GetActiveScene().name == CPRScenes.Testing && SessionSeconds >= 60f)
            FinishTest();
    }

    public void Begin()
    {
        CompressionCount = 0; SessionSeconds = 0; CurrentRate = 0; LastDepth = -1f;
        lastCompression = -1; rateSum = 0; depthSum = 0;
        RateSamples = 0; RateInTargetCount = 0; DepthSamples = 0; DepthInTargetCount = 0; RecoilGoodCount = 0;
        IsActive = true;
    }

    /// <summary>Stops the session without saving a test result (used by the tutorial).</summary>
    public void End()
    {
        IsActive = false;
    }

    /// <summary>Registers a compression with no depth information (keyboard or trigger input).</summary>
    public void RegisterCompression()
    {
        RegisterCompression(-1f, true);
    }

    /// <summary>Registers a compression. Pass depth in metres, or a negative value when unknown.</summary>
    public void RegisterCompression(float depthMeters, bool fullRecoil)
    {
        if (!IsActive) return;
        CompressionCount++;
        float rate = 0f;
        if (lastCompression >= 0)
        {
            float interval = Time.time - lastCompression;
            if (interval > 0.1f)
            {
                rate = 60f / interval;
                CurrentRate = rate;
                RateSamples++;
                rateSum += rate;
                if (rate >= TargetRateMin && rate <= TargetRateMax) RateInTargetCount++;
            }
        }
        lastCompression = Time.time;

        bool hasDepth = depthMeters >= 0f;
        LastDepth = hasDepth ? depthMeters : -1f;
        if (hasDepth)
        {
            DepthSamples++;
            depthSum += depthMeters;
            if (depthMeters >= TargetDepthMin && depthMeters <= TargetDepthMax) DepthInTargetCount++;
        }
        if (fullRecoil) RecoilGoodCount++;

        CompressionRegistered?.Invoke(CompressionCount, CurrentRate);
        CompressionDetailed?.Invoke(new CompressionInfo
        {
            Count = CompressionCount, Rate = rate, Depth = depthMeters, HasDepth = hasDepth, FullRecoil = fullRecoil
        });
    }

    public void FinishTest()
    {
        if (!IsActive) return;
        IsActive = false;
        float score = CalculateScore();
        PlayerPrefs.SetInt("CPR_Practices", PlayerPrefs.GetInt("CPR_Practices", 0) + 1);
        PlayerPrefs.SetFloat("CPR_BestScore", Mathf.Max(score, PlayerPrefs.GetFloat("CPR_BestScore", 0f)));
        PlayerPrefs.Save();
    }

    public float CalculateScore()
    {
        // Demo metric: share of compressions at the target rate, blended with depth when depth was measured.
        if (CompressionCount < 2 || RateSamples == 0) return 0f;
        float rateScore = 100f * RateInTargetCount / RateSamples;
        if (DepthSamples == 0) return rateScore;
        float depthScore = 100f * DepthInTargetCount / DepthSamples;
        return Mathf.Clamp(rateScore * 0.6f + depthScore * 0.4f, 0f, 100f);
    }
}
