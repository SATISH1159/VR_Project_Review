using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Lets the VR hands press world-space UI buttons by touching them with the index
/// fingertip (in addition to pointing the controller ray and pulling the trigger).
/// Added automatically to every canvas made by CPRVRUI.CreateWorldCanvas.
/// </summary>
[RequireComponent(typeof(Canvas))]
public class CPRTouchButtons : MonoBehaviour
{
    [Tooltip("How close (m) the fingertip must be to the panel surface to press.")]
    public float pressDistance = 0.02f;
    [Tooltip("How far (m) the fingertip must pull back before it can press again.")]
    public float releaseDistance = 0.05f;
    public float cooldown = 0.5f;

    private readonly Dictionary<CPRHand, bool> armed = new Dictionary<CPRHand, bool>();
    private readonly Dictionary<CPRHand, float> lastPress = new Dictionary<CPRHand, float>();
    private readonly List<Button> buttons = new List<Button>();

    private void Update()
    {
        GetComponentsInChildren(false, buttons);
        foreach (CPRHand hand in CPRHand.All)
        {
            if (hand.IndexTip == null) continue;
            Vector3 tip = hand.IndexTip.position;

            // Signed distance in front of the panel (canvas faces -forward toward the viewer).
            float front = Vector3.Dot(transform.position - tip, transform.forward);
            if (!armed.ContainsKey(hand)) armed[hand] = true;
            if (front > releaseDistance) armed[hand] = true;
            if (!armed[hand] || front > pressDistance || front < -0.04f) continue;
            if (lastPress.TryGetValue(hand, out float t) && Time.time - t < cooldown) continue;

            foreach (Button b in buttons)
            {
                if (!b.IsActive() || !b.interactable) continue;
                var rt = (RectTransform)b.transform;
                Vector3 local = rt.InverseTransformPoint(tip);
                if (!rt.rect.Contains(new Vector2(local.x, local.y))) continue;

                armed[hand] = false;
                lastPress[hand] = Time.time;
                hand.Pulse(0.6f, 0.06f);
                b.onClick.Invoke();
                break;
            }
        }
    }
}
