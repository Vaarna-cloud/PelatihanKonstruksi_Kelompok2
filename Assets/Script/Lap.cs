using UnityEngine;
using TMPro;

[RequireComponent(typeof(ItemEquip))] // Pastikan objek ini punya ItemEquip
public class Lap : MonoBehaviour
{
    [Header("Referensi")]
    public Inventaris inventaris; // Referensi ke script Inventaris di Figure
    public Camera kamera; // Kamera pemain untuk raycast
    public TMP_Text textPrompt; // UI teks opsional untuk instruksi

    [Header("Deteksi (sama seperti DeteksiInteraksi)")]
    public float jarakInteraksi = 3f; // Jarak maksimal raycast
    public float radiusDeteksi = 0.15f; // Radius SphereCast
    public LayerMask layerInteraksi = ~0; // Layer yang dideteksi
    public KeyCode tombolBersihkan = KeyCode.V; // Tombol untuk membersihkan

    // ===== State internal =====
    private ItemEquip itemEquip; // Komponen ItemEquip (otomatis)
    private EfekVisualKacamata kandidat; // Kacamata yang sedang ditatap

    void Awake()
    {
        itemEquip = GetComponent<ItemEquip>(); // Ambil komponen otomatis
    }

    void Update()
    {
        kandidat = null; // Reset kandidat setiap frame

        // Cek apakah lap ini sedang dipegang di tangan kanan
        if (inventaris == null || inventaris.peganganTanganKanan != itemEquip)
        {
            if (textPrompt != null) textPrompt.gameObject.SetActive(false); // Sembunyikan prompt
            return; // Hentikan logika jika tidak dipegang
        }

        if (kamera == null) return; // Hentikan jika tidak ada kamera

        Vector3 asal = kamera.transform.position; // Titik awal raycast
        Vector3 arah = kamera.transform.forward; // Arah raycast

        // Tembak SphereCast untuk mencari objek
        if (Physics.SphereCast(asal, radiusDeteksi, arah, out RaycastHit hit,
                               jarakInteraksi, layerInteraksi, QueryTriggerInteraction.Ignore))
        {
            // Cari script EfekVisualKacamata di objek yang terkena raycast
            EfekVisualKacamata k = hit.collider.GetComponentInParent<EfekVisualKacamata>();
            if (k != null) kandidat = k; // Simpan sebagai kandidat
        }

        // Logika UI Prompt
        if (textPrompt != null)
        {
            if (kandidat != null)
            {
                textPrompt.gameObject.SetActive(true); // Tampilkan prompt
                textPrompt.text = $"Tekan {tombolBersihkan} untuk membersihkan kacamata"; // Isi teks
            }
            else
            {
                textPrompt.gameObject.SetActive(false); // Sembunyikan jika tak ada kandidat
            }
        }

        // Eksekusi jika tombol ditekan dan ada kandidat
        if (kandidat != null && Input.GetKeyDown(tombolBersihkan))
        {
            kandidat.ResetEfek(); // Panggil fungsi reset di kacamata
        }
    }
}