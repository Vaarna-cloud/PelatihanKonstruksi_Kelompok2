using UnityEngine;
using UnityEngine.InputSystem;

public class PerfHUD : MonoBehaviour
{
    public float budgetMs = 11.1f;       // 90 Hz
    public Key toggleKey = Key.F3;

    bool show = true;
    float smoothMs;
    float worstMs;
    float worstTimer;
    GUIStyle style;

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && kb[toggleKey].wasPressedThisFrame) show = !show;

        float ms = Time.unscaledDeltaTime * 1000f;
        smoothMs = smoothMs <= 0f ? ms : Mathf.Lerp(smoothMs, ms, 0.05f);

        worstTimer -= Time.unscaledDeltaTime;
        if (ms > worstMs || worstTimer <= 0f) { worstMs = ms; worstTimer = 3f; }
    }

    void OnGUI()
    {
        if (!show) return;
        if (style == null)
        {
            style = new GUIStyle(GUI.skin.label) { fontSize = 10, alignment = TextAnchor.UpperRight };
        }
        bool ok = smoothMs <= budgetMs;
        style.normal.textColor = ok ? Color.green : Color.red;
        float fps = smoothMs > 0f ? 1000f / smoothMs : 0f;
        GUI.Label(new Rect(Screen.width - 320, 5, 315, 110),
            $"Frame: {smoothMs:F1} ms (anggaran {budgetMs:F1})\nFPS: {fps:F0}\nTerburuk 3 dtk: {worstMs:F1} ms\nF3: tampil/sembunyi", style);
    }
}