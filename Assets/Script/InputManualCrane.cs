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

    void Update()
    {
        if (crane == null) return;

        if (Input.GetKeyDown(tombolMulai)) crane.Mulai();
        if (Input.GetKeyDown(tombolSelanjutnya)) crane.KolomSelanjutnya();
        if (Input.GetKeyDown(tombolSebelumnya)) crane.KolomSebelumnya();
        if (Input.GetKeyDown(tombolUlang)) crane.Ulang();
    }
}