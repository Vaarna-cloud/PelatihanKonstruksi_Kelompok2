using System.Reflection;
using UnityEngine;
using UnityEngine.UI;

public class HeartHealthUI : MonoBehaviour
{
    [Header("Sumber HP: komponen di objek Figure")]
    public MonoBehaviour source;          // buat drag komponen script Figure 
    public string currentHpField = "hp";  // nama variabel HP sekarang
    public string maxHpField = "maxHp";   // nama variabel HP maksimum 
    public float fallbackMax = 100f;      // dipakai kalau maxHpField kosong

    [Header("Tampilan")]
    public int heartCount = 10;
    public float heartSize = 48f;
    public float spacing = 6f;
    public Sprite heartSprite;
    public Color fullColor = new Color(0.9f, 0.1f, 0.15f, 1f);
    public Color emptyColor = new Color(0.25f, 0.25f, 0.25f, 0.6f);

    Image[] hearts;
    float testCurrent = -1f;
    MemberInfo curMember, maxMember;

    void Awake()
    {
        if (heartSprite == null) heartSprite = MakeHeartSprite();

        var rt = (RectTransform)transform;
        rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0f, 1f);
        rt.anchoredPosition = new Vector2(20f, -15f);
        rt.sizeDelta = new Vector2(heartCount * (heartSize + spacing), heartSize);

        hearts = new Image[heartCount];
        for (int i = 0; i < heartCount; i++)
        {
            var go = new GameObject("Heart" + (i + 1), typeof(RectTransform), typeof(Image));
            go.transform.SetParent(transform, false);
            var r = (RectTransform)go.transform;
            r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
            r.sizeDelta = new Vector2(heartSize, heartSize);
            r.anchoredPosition = new Vector2(i * (heartSize + spacing), 0f);
            var img = go.GetComponent<Image>();
            img.sprite = heartSprite;
            img.raycastTarget = false;
            hearts[i] = img;
        }

        if (source != null)
        {
            curMember = Find(source.GetType(), currentHpField);
            maxMember = string.IsNullOrEmpty(maxHpField) ? null : Find(source.GetType(), maxHpField);
            if (curMember == null)
                Debug.LogWarning("[Hati] variabel '" + currentHpField + "' tidak ditemukan di " + source.GetType().Name);
        }
    }

    void Update()
    {
        float cur, max;
        if (testCurrent >= 0f) { cur = testCurrent; max = fallbackMax; }
        else if (!ReadHp(out cur, out max)) return;

        float perHeart = max / heartCount;
        int full = Mathf.Clamp(Mathf.CeilToInt(cur / perHeart - 0.001f), 0, heartCount);
        for (int i = 0; i < heartCount; i++)
            hearts[i].color = i < full ? fullColor : emptyColor;
    }

    bool ReadHp(out float cur, out float max)
    {
        cur = 0f; max = fallbackMax;
        if (source == null || curMember == null) return false;
        cur = ToFloat(Get(curMember));
        if (maxMember != null) max = ToFloat(Get(maxMember));
        return max > 0f;
    }

    MemberInfo Find(System.Type t, string name)
    {
        var f = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        for (var type = t; type != null; type = type.BaseType)
        {
            var fi = type.GetField(name, f | BindingFlags.DeclaredOnly);
            if (fi != null) return fi;
            var pi = type.GetProperty(name, f | BindingFlags.DeclaredOnly);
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
    [ContextMenu("Tes: HP 70")]  void T70()  { testCurrent = fallbackMax * 0.7f; }
    [ContextMenu("Tes: HP 30")]  void T30()  { testCurrent = fallbackMax * 0.3f; }
    [ContextMenu("Tes: HP 0")]   void T0()   { testCurrent = 0f; }
    [ContextMenu("Tes: matikan (pakai HP asli)")] void TOff() { testCurrent = -1f; }

    static Sprite MakeHeartSprite()
    {
        int n = 128;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, false);
        tex.filterMode = FilterMode.Bilinear;
        tex.wrapMode = TextureWrapMode.Clamp;
        for (int py = 0; py < n; py++)
            for (int px = 0; px < n; px++)
            {
                float x = (px / (float)(n - 1) * 2f - 1f) * 1.25f;
                float y = (py / (float)(n - 1) * 2f - 1f) * 1.25f + 0.1f;
                float a = x * x + y * y - 1f;
                float v = a * a * a - x * x * y * y * y;
                float alpha = Mathf.Clamp01(0.5f - v * 25f);
                tex.SetPixel(px, py, new Color(1f, 1f, 1f, alpha));
            }
        tex.Apply();
        return Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
    }
}