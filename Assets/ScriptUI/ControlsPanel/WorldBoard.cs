using TMPro;
using UnityEngine;

public class WorldBoard : MonoBehaviour
{
    [Header("Objek teks")]
    public TMP_Text titleText;
    public TMP_Text leftText;
    public TMP_Text rightText;

    [Header("Isi (ubah di sini)")]
    [TextArea(1, 3)]  public string title = "SELAMAT DATANG!";
    [TextArea(5, 20)] public string leftBody = "";
    [TextArea(5, 20)] public string rightBody = "";

    [Header("Perilaku")]
    public bool alwaysFaceViewer = false;
    public Transform viewer;

    void OnValidate() { Refresh(); }
    void Start()      { Refresh(); }

    public void Refresh()
    {
        if (titleText != null) titleText.text = title;
        if (leftText != null)  leftText.text  = leftBody;
        if (rightText != null) rightText.text = rightBody;
    }

    void LateUpdate()
    {
        if (!alwaysFaceViewer || viewer == null) return;
        Vector3 dir = transform.position - viewer.position;
        dir.y = 0f;
        if (dir.sqrMagnitude > 0.0001f)
            transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
    }
}