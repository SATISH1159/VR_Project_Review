using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Removes editor-only testing objects from player builds. The XR Interaction
/// Simulator removes real HMD devices and adds fake ones, which would break
/// tracking on a headset, so it must only exist in the editor. The sign backlights
/// are also removed: each is a per-pixel light across the whole wall, and the
/// letters keep their own glow without them.
/// </summary>
public class StripSimulatorFromBuild : IProcessSceneWithReport
{
    public int callbackOrder => 0;

    public void OnProcessScene(Scene scene, BuildReport report)
    {
        if (!BuildPipeline.isBuildingPlayer) return;

        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name == "XR Interaction Simulator")
            {
                Object.DestroyImmediate(root);
                continue;
            }

            if (root.name == "RoomSign")
            {
                var backlights = root.transform.Find("Backlights");
                if (backlights != null) Object.DestroyImmediate(backlights.gameObject);
            }
        }
    }
}
