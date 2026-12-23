using CandyLoader.Logic;
using UnityEngine;

namespace CandyLoader;

/// <summary>The sound timing row both F8 screens show. Local to this device; it never sends a setting.</summary>
internal static class AudioLeadRow
{
    internal static void Draw(float x, float y, float w, float h, string label)
    {
        var oldColor = GUI.color;
        bool oldEnabled = GUI.enabled;
        int lead = StudioTimeline.LeadMs;
        GUI.Label(new Rect(x, y, 185f, h), label);
        GUI.enabled = oldEnabled && lead > 0;
        bool reduce = GUI.Button(new Rect(x + 188f, y, 65f, h), "-10 ms");
        GUI.enabled = oldEnabled;
        GUI.color = Color.cyan;
        GUI.Label(new Rect(x + 268f, y, 66f, h), lead + " ms");
        GUI.color = oldColor;
        GUI.enabled = oldEnabled && lead < 150;
        bool increase = GUI.Button(new Rect(x + 340f, y, 65f, h), "+10 ms");
        GUI.enabled = oldEnabled && lead > 0;
        bool reset = GUI.Button(new Rect(x + 415f, y, w - 415f, h), "0 ms");
        GUI.enabled = oldEnabled;
        if (reset) StudioTimeline.LeadMs = 0;
        else if (reduce || increase) StudioTimeline.LeadMs = Math.Clamp(lead + (increase ? 10 : -10), 0, 150);
    }
}
