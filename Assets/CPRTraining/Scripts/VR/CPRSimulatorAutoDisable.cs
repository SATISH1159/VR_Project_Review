using UnityEngine;
using UnityEngine.XR;

/// <summary>
/// Keeps the XR Interaction Simulator for desktop testing, but switches it off when a
/// real headset is running so it doesn't replace the real HMD and controllers.
/// Put this on the XR Interaction Simulator object.
/// </summary>
[DefaultExecutionOrder(-32000)]
public class CPRSimulatorAutoDisable : MonoBehaviour
{
    private void Awake()
    {
        bool headset = XRSettings.isDeviceActive || !string.IsNullOrEmpty(XRSettings.loadedDeviceName);
        if (headset) gameObject.SetActive(false);
    }
}
