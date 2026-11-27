using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs;

/// <summary>
/// After a scene change the XR Input Modality Manager can start before the
/// controllers or hands report as tracked, and then leaves both switched off
/// even once they are available. The shared "current input mode" can still
/// show the previous scene's mode, so this checks this rig's own controller and
/// hand objects instead. While none of them is active, it restarts the manager
/// every few moments so it detects them again. It does nothing while
/// controllers or hands are working.
/// </summary>
[RequireComponent(typeof(XRInputModalityManager))]
public class InputModalityRecovery : MonoBehaviour
{
    [Tooltip("Time between checks (seconds)")]
    public float checkInterval = 1f;

    private XRInputModalityManager manager;
    private float nextCheck;

    private void Awake()
    {
        manager = GetComponent<XRInputModalityManager>();
    }

    private void LateUpdate()
    {
        if (Time.unscaledTime < nextCheck) return;
        nextCheck = Time.unscaledTime + checkInterval;

        if (AnyInputActive()) return;

        manager.enabled = false;
        manager.enabled = true;
        if (AnyInputActive())
            Debug.Log("[InputModalityRecovery] Controllers/hands re-detected after scene load: " + XRInputModalityManager.currentInputMode.Value);
    }

    private bool AnyInputActive()
    {
        return IsActive(manager.leftController) || IsActive(manager.rightController) ||
               IsActive(manager.leftHand) || IsActive(manager.rightHand);
    }

    private static bool IsActive(GameObject go)
    {
        return go != null && go.activeSelf;
    }
}
