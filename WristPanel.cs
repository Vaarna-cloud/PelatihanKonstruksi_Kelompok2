using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CanvasGroup))]
public class WristPanel : MonoBehaviour
{
    public enum Frame { HeadLocked, BodyLocked }

    public Frame frame = Frame.BodyLocked;
    public Transform head;         
    public Transform body;        
    public TMP_Text smallestText;
    public Vector3 headOffset = new Vector3(0f, -0.05f, 0.7f);   // ini yg relatif ke kepala
    public Vector3 bodyOffset = new Vector3(0f, 1.15f, 0.7f);    // kl ini yg relatif ke badan/tinggi dari lantai
    public float followSpeed = 4f; 
    public float animSpeed = 10f;

    CanvasGroup group;
    Vector3 shownScale;
    float bodyYaw;
    bool isOpen, reported;

    void Awake()
    {
        group = GetComponent<CanvasGroup>();
        shownScale = transform.localScale;
        if (body != null) bodyYaw = body.eulerAngles.y;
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

    void LateUpdate()
    {
        if (head == null) return;

        if (frame == Frame.HeadLocked)
        {
            transform.position = head.TransformPoint(headOffset);
            transform.rotation = head.rotation;
        }
        else if (body != null)
        {
            bodyYaw = Mathf.LerpAngle(bodyYaw, body.eulerAngles.y, Time.deltaTime * followSpeed);
            Quaternion yawRot = Quaternion.Euler(0f, bodyYaw, 0f);
            transform.position = body.position + yawRot * bodyOffset;
            Vector3 flat = transform.position - head.position;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.0001f)
                transform.rotation = Quaternion.LookRotation(flat, Vector3.up);
        }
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
        Debug.Log($"[Panel] {frame}: teks terkecil {sizeM * 1000f:F1} mm pada jarak {dist:F2} m = {deg:F2} derajat");
    }
}