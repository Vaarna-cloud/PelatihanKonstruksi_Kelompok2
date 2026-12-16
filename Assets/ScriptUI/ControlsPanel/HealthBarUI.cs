using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

public class HealthBarUI : MonoBehaviour
{
    [Header("Sumber HP (komponen Nyawa_Figur di Figure)")]
    public MonoBehaviour source;
    public string currentHpField = "healthSaatIni";
    public string maxHpField = "healthMaks";
    public float fallbackMax = 100f;

    [Header("Tampilan")]
    public Vector2 position = new Vector2(20f, -15f);   // dari pojok kiri atas
    public Vector2 size = new Vector2(300f, 26f);
    public Color fillColor = new Color(0.9f, 0.1f, 0.15f, 1f);
    public Color emptyColor = new Color(0.15f, 0.05f, 0.05f, 0.9f);
    public bool showNumber = true;
    public int fontSize = 16;

    RectTransform fill;
    Text label;
    MemberInfo curMember, maxMember;
    float testCurrent = -1f;

    void Awake()
    {
        var rt = (RectTransform)transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = position;
        rt.sizeDelta = size;

        // latar gelap (bagian yang hilang)
        var bg = new GameObject("Background", typeof(RectTransform), typeof(Image));
        bg.transform.SetParent(transform, false);
        Stretch((RectTransform)bg.transform);
        var bgImg = bg.GetComponent<Image>();
        bgImg.color = emptyColor;
        bgImg.raycastTarget = false;

        // isi merah (lebarnya mengikuti HP)
        var f = new GameObject("Fill", typeof(RectTransform), typeof(Image));
        f.transform.SetParent(transform, false);
        fill = (RectTransform)f.transform;
        fill.anchorMin = new Vector2(0f, 0f);
        fill.anchorMax = new Vector2(1f, 1f);
        fill.pivot = new Vector2(0f, 0.5f);
        fill.offsetMin = fill.offsetMax = Vector2.zero;
        var fImg = f.GetComponent<Image>();
        fImg.color = fillColor;
        fImg.raycastTarget = false;

        if (showNumber)
        {
            var t = new GameObject("Angka", typeof(RectTransform), typeof(Text));
            t.transform.SetParent(transform, false);
            Stretch((RectTransform)t.transform);
            label = t.GetComponent<Text>();
            label.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            label.fontSize = fontSize;
            label.alignment = TextAnchor.MiddleCenter;
            label.color = Color.white;
            label.raycastTarget = false;
        }

        if (source != null)
        {
            curMember = Find(source.GetType(), currentHpField);
            maxMember = string.IsNullOrEmpty(maxHpField) ? null : Find(source.GetType(), maxHpField);
            if (curMember == null)
                Debug.LogWarning("[Bar HP] variabel '" + currentHpField + "' tidak ditemukan di " + source.GetType().Name);
        }
    }

    void Update()
    {
        float cur, max = fallbackMax;
        if (testCurrent >= 0f) cur = testCurrent;
        else
        {
            if (source == null || curMember == null) return;
            cur = ToFloat(Get(curMember));
            if (maxMember != null) max = ToFloat(Get(maxMember));
        }
        if (max <= 0f) return;

        float pct = Mathf.Clamp01(cur / max);
        fill.anchorMax = new Vector2(pct, 1f);

        if (label != null)
            label.text = Mathf.CeilToInt(cur) + " / " + Mathf.RoundToInt(max);
    }

    static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero; r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
    }

    MemberInfo Find(System.Type t, string name)
    {
        var fl = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        for (var type = t; type != null; type = type.BaseType)
        {
            var fi = type.GetField(name, fl | BindingFlags.DeclaredOnly);
            if (fi != null) return fi;
            var pi = type.GetProperty(name, fl | BindingFlags.DeclaredOnly);
            if (pi != null) return pi;
        }
        return null;
    }

    object Get(MemberInfo m)
    {
        if (m is FieldInfo fi) return fi.GetValue(source);
        if (m is PropertyInfo pi) return pi.GetValue(source);
        return null;
    }

    static float ToFloat(object o) { return o == null ? 0f : System.Convert.ToSingle(o); }

    [ContextMenu("Tes: HP 100")] void T100() { testCurrent = fallbackMax; }
    [ContextMenu("Tes: HP 97")]  void T97()  { testCurrent = fallbackMax * 0.97f; }
    [ContextMenu("Tes: HP 63")]  void T63()  { testCurrent = fallbackMax * 0.63f; }
    [ContextMenu("Tes: HP 0")]   void T0()   { testCurrent = 0f; }
    [ContextMenu("Tes: matikan (pakai HP asli)")] void TOff() { testCurrent = -1f; }
}