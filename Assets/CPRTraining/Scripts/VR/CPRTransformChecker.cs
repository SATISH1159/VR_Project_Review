using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Development helper: during the first seconds of Play it looks for objects whose
/// position, rotation or scale is NaN/Infinity or extremely far away (the cause of
/// "Invalid worldAABB / Object transform is corrupt" errors) and names them in the
/// Console with a [CPR] prefix. Click the message to select the object.
/// Runs automatically in the Editor and development builds only.
/// </summary>
public class CPRTransformChecker : MonoBehaviour
{
    private const float FarLimit = 100000f;
    private readonly HashSet<int> reported = new HashSet<int>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Create()
    {
        if (!Debug.isDebugBuild) return;
        var go = new GameObject("[CPR Transform Checker]") { hideFlags = HideFlags.HideAndDontSave };
        DontDestroyOnLoad(go);
        go.AddComponent<CPRTransformChecker>();
    }

    private IEnumerator Start()
    {
        float until = Time.realtimeSinceStartup + 15f;
        int found = 0;
        while (Time.realtimeSinceStartup < until && found < 15)
        {
            foreach (Transform t in FindObjectsByType<Transform>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (reported.Contains(t.GetInstanceID())) continue;
                string problem = Check(t);
                if (problem == null) continue;
                reported.Add(t.GetInstanceID());
                found++;
                Debug.LogError($"[CPR] Bad transform on '{Path(t)}': {problem}  " +
                               $"localPos {t.localPosition}, localRot {t.localRotation.eulerAngles}, localScale {t.localScale}, " +
                               $"parent '{(t.parent != null ? t.parent.name : "none")}'", t);
            }
            yield return new WaitForSeconds(0.5f);
        }
    }

    private static string Check(Transform t)
    {
        if (!Finite(t.localPosition)) return "position is NaN/Infinity";
        Quaternion q = t.localRotation;
        if (!(Finite(q.x) && Finite(q.y) && Finite(q.z) && Finite(q.w))) return "rotation is NaN/Infinity";
        if (!Finite(t.localScale)) return "scale is NaN/Infinity";
        if (t.position.magnitude > FarLimit) return $"is {t.position.magnitude:0} m from the origin";
        if (t.lossyScale.magnitude > FarLimit) return $"world scale is huge ({t.lossyScale})";
        return null;
    }

    private static bool Finite(float f) => !float.IsNaN(f) && !float.IsInfinity(f);
    private static bool Finite(Vector3 v) => Finite(v.x) && Finite(v.y) && Finite(v.z);

    private static string Path(Transform t)
    {
        string p = t.name;
        while (t.parent != null) { t = t.parent; p = t.name + "/" + p; }
        return p;
    }
}
