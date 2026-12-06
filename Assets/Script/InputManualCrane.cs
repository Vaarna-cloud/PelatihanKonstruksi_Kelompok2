using UnityEngine;

// Input keyboard biasa untuk crane (tahap uji, sebelum ada input AI).
// Memanggil perintah publik SistemCrane. Nanti input AI memanggil perintah yang sama,
// sedangkan keyboard ini tetap bisa dipakai sebagai "jalan lain".
public class InputManualCrane : MonoBehaviour
{
    [Header("Referensi")]
    public SistemCrane crane;                              // Script crane

    [Header("Tombol Perintah")]
    public KeyCode tombolMulai = KeyCode.Return;           // Mulai (sekali di awal)
    public KeyCode tombolSelanjutnya = KeyCode.RightBracket; // ]  Kolom selanjutnya
    public KeyCode tombolSebelumnya = KeyCode.LeftBracket;   // [  Kolom sebelumnya
    public KeyCode tombolUlang = KeyCode.Backspace;        // Reset (hanya setelah selesai)

    [Header("Info Layar (sementara)")]
    public bool tampilkanInfo = true;                      // Label status crane di pojok layar

    void Update()
    {
        if (crane == null) return;

        if (Input.GetKeyDown(tombolMulai)) crane.Mulai();
        if (Input.GetKeyDown(tombolSelanjutnya)) crane.KolomSelanjutnya();
        if (Input.GetKeyDown(tombolSebelumnya)) crane.KolomSebelumnya();
        if (Input.GetKeyDown(tombolUlang)) crane.Ulang();
    }

    private GUIStyle gaya;

    void OnGUI()
    {
        if (!tampilkanInfo || crane == null) return;
        if (gaya == null)
        {
            gaya = new GUIStyle(GUI.skin.label);
            gaya.fontSize = 18;
            gaya.normal.textColor = Color.white;
        }
        GUI.Label(new Rect(20, 70, 600, 30),
            "Crane: " + crane.StatusSekarang + " | kolom " + (crane.KolomSekarang + 1), gaya);
    }
}