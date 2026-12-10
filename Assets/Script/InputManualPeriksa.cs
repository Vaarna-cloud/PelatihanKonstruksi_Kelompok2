using UnityEngine;

// Input keyboard untuk pemeriksaan kerapatan (tahap uji). Hanya membaca tombol,
// lalu memanggil PemeriksaKerapatan.Mulai(). Nanti bisa diganti/ditambah input lain.
public class InputManualPeriksa : MonoBehaviour
{
    [Header("Referensi")]
    public PemeriksaKerapatan pemeriksa;                   // Script pemeriksa

    [Header("Tombol")]
    public KeyCode tombolPeriksa = KeyCode.P;              // Periksa: minta rekan memeriksa

    void Update()
    {
        if (pemeriksa == null) return;
        if (Input.GetKeyDown(tombolPeriksa)) pemeriksa.Mulai();
    }
}
