using UnityEngine;

public class ItemEquip : MonoBehaviour
{
    public enum JenisSlot // Slot tujuan item ini
    {
        PeganganTanganKanan, // Alat yang dipegang tangan kanan (juga dipakai Sumber lanyard)
        Mata, // Kacamata
        HidungMulut, // Masker
        Kepala, // Helm
        Kuping, // Earplug
        TanganKeduaKiri, // Sarung tangan kiri
        TanganKeduaKanan, // Sarung tangan kanan
        KakiKiri, // Sepatu kiri
        KakiKanan, // Sepatu kanan
        Pouch, // Tas kecil
        FullBodyHarness // Slot untuk rompi pengaman
    }

    [Header("Identitas Item")]
    public JenisSlot slot = JenisSlot.PeganganTanganKanan; // Item masuk slot mana
    public string namaItem = "Palu"; // Nama untuk prompt UI

    [Header("Offset Saat Dipegang")]
    public Vector3 offsetPosisi = Vector3.zero; // Geser posisi relatif titik pegang
    public Vector3 offsetRotasi = Vector3.zero; // Rotasi relatif titik pegang

    [Header("Isi Pouch (Hanya untuk item yang disimpan di pouch)")]
    public Vector3 offsetPosisiDiPouch = Vector3.zero; // Offset item menempel ke pouch
    public Vector3 offsetRotasiDiPouch = Vector3.zero; // Rotasi item menempel ke pouch
    public bool bolehMasukPouch = false; // Centang kalau item ini boleh disimpan di pouch

    [Header("Lempar Saat Lepas")]
    [Min(0f)] public float kekuatanLempar = 2f; // Kecepatan lempar ke depan
    public Transform titikKeluar; // Titik asal lempar
    public Vector3 offsetLemparPosisi = Vector3.zero; // Teleport posisi relatif titik keluar
    public Vector3 offsetLemparRotasi = Vector3.zero; // Teleport rotasi relatif titik keluar

    [Header("Suara (Opsional)")]
    public AudioClip suaraAmbil; // Suara saat diambil
    [Range(0f, 1f)] public float volumeSuaraAmbil = 1f; // Volume suara ambil
    public AudioClip suaraLepas; // Suara saat dilepas
    [Range(0f, 1f)] public float volumeSuaraLepas = 1f; // Volume suara lepas

    [Header("Referensi Fisika")]
    public Rigidbody rb; // Rigidbody item (kosong = dicari otomatis)

    [Tooltip("Collider item. Minimal 1. Bisa ditambah kalau objek punya banyak collider.")]
    public Collider[] daftarCollider = new Collider[1]; // Array collider

    void Awake()
    {
        if (rb == null) rb = GetComponent<Rigidbody>(); // Cari Rigidbody otomatis

        if (daftarCollider == null || daftarCollider.Length == 0)
            daftarCollider = new Collider[1]; // Pastikan array tidak null

        var semuaCollider = GetComponents<Collider>(); // Ambil semua collider di objek
        int idx = 0;
        for (int i = 0; i < daftarCollider.Length; i++)
        {
            if (daftarCollider[i] == null && idx < semuaCollider.Length)
                daftarCollider[i] = semuaCollider[idx++]; // Auto-fill slot kosong
        }
    }

    public System.Collections.Generic.IEnumerable<Collider> ColliderValid()
    {
        if (daftarCollider == null) yield break; // Jika null, berhenti
        foreach (var c in daftarCollider)
            if (c != null) yield return c; // Kembalikan collider valid
    }

    public bool PunyaCollider
    {
        get
        {
            if (daftarCollider == null) return false; // Jika null, false
            foreach (var c in daftarCollider)
                if (c != null) return true; // Ketemu 1, return true
            return false;
        }
    }
}