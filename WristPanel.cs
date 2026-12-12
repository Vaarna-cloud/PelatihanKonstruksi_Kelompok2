using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CanvasGroup))]
public class WristPanel : MonoBehaviour
{
    public Transform head;
    public TMP_Text smallestText;
    public float animSpeed = 10f;

    CanvasGroup group;
    Vector3 shownScale;
    bool isOpen, reported;

    void Awake()
    {
        group = GetComponent<CanvasGroup>();
        shownScale = transform.localScale;
        Apply(0f);
    }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && kb.equalsKey.wasPressedThisFrame)
        {
            isOpen = !isOpen;
            reported = false;
        }
        float t = Mathf.MoveTowards(group.alpha, isOpen ? 1f : 0f, Time.deltaTime * animSpeed);
        Apply(t);
        if (isOpen && t >= 1f && !reported) { ReportAngle(); reported = true; }
    }

    void Apply(float t)
    {
        group.alpha = t;
        group.blocksRaycasts = false;
        transform.localScale = shownScale * Mathf.Lerp(0.8f, 1f, t);
    }

    void ReportAngle()
    {
        if (smallestText == null || head == null) return;
        float sizeM = smallestText.fontSize * smallestText.transform.lossyScale.y;
        float dist = Vector3.Distance(head.position, smallestText.transform.position);
        float deg = 2f * Mathf.Atan(sizeM / (2f * dist)) * Mathf.Rad2Deg;
        Debug.Log($"[Panel] teks terkecil {sizeM * 1000f:F1} mm pada jarak {dist:F2} m = {deg:F2} derajat"); //ini kode buat jarak jarak panel
    }
}