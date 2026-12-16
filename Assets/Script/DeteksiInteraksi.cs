using UnityEngine;
using TMPro;
using UnityEngine.UI;

public class DeteksiInteraksi : MonoBehaviour
{
    [Header("Referensi")]
    public Camera kamera; // Kamera pemain
    public Inventaris inventaris; // Script Inventaris
    public TMP_Text textPrompt; // UI prompt

    [Header("Titik Tengah (Crosshair)")]
    [Tooltip("Image kecil di tengah layar sebagai penanda arah raycast. Kosong = tidak ada titik.")]
    public Image titikTengah; // Image titik (atur ukurannya di Image sendiri)
    public Color warnaTitik = Color.white; // Warna titik (RGB)
    [Range(0f, 1f)] public float alphaTitik = 1f; // Opasitas titik

    [Header("Pengaturan Deteksi")]
    public float jarakInteraksi = 3f; // Jarak maksimal
    public float radiusDeteksi = 0.15f; // Radius bola
    public LayerMask layerInteraksi = ~0; // Layer deteksi
    public KeyCode tombolEquip = KeyCode.E; // Tombol ambil/lepas

    [Header("Tali Steel (raycast trigger)")]
    [Tooltip("Layer tali steel (collider trigger). Kosong (Nothing) = fitur mati.")]
    public LayerMask layerTali = 0; // Layer tali
    [Min(0.1f)] public float jarakTali = 6f; // Jarak maksimal menatap tali (terpisah dari jarak interaksi biasa)
    [Tooltip("Kosong = dicari otomatis di scene.")]
    public ManajerPemasangan manajer; // Pemilik tali steel

    private ItemEquip kandidatEquip; // Alat yang ditatap
    private Lifeline kandidatLifeline; // Lifeline yang ditatap (saat Sumber ada di tangan)
    private Vector3 titikTatapLifeline; // Titik di Lifeline yang ditatap
    private string pesanLanyard; // Pesan jika menatap Tujuan (null = tidak menatap Tujuan)
    private bool menatapTali; // Sedang menatap tali steel?

    void Start()
    {
        TerapkanTitik(); // Atur titik tengah di awal
        if (manajer == null) manajer = FindObjectOfType<ManajerPemasangan>(); // Cari manajer otomatis
        if (manajer != null && layerTali.value == 0) Debug.LogWarning("[DeteksiInteraksi] Layer Tali masih Nothing: tali steel tidak bisa ditatap.", this);
    }

    // Dipanggil juga saat nilai diubah di Inspector (saat Play, langsung terlihat)
    void OnValidate()
    {
        TerapkanTitik();
    }

    // Terapkan warna & alpha ke titik tengah
    void TerapkanTitik()
    {
        if (titikTengah == null) return; // Opsional
        Color c = warnaTitik; // Ambil warna
        c.a = alphaTitik; // Set alpha
        titikTengah.color = c; // Terapkan
        titikTengah.raycastTarget = false; // Titik tidak menghalangi klik UI
    }

    void Update()
    {
        if (kamera == null || inventaris == null) return; // Guard

        kandidatEquip = null; // Reset
        kandidatLifeline = null; // Reset
        pesanLanyard = null; // Reset
        menatapTali = false; // Reset

        Vector3 asal = kamera.transform.position; // Titik awal
        Vector3 arah = kamera.transform.forward; // Arah tembak

        bool adaHit = Physics.SphereCast(asal, radiusDeteksi, arah, out RaycastHit hit,
                               jarakInteraksi, layerInteraksi, QueryTriggerInteraction.Ignore);

        // Tali steel (trigger): dicek terpisah dengan jarak sendiri
        if (manajer != null && layerTali.value != 0 && manajer.TaliTerlihat &&
            Physics.Raycast(asal, arah, out RaycastHit hitTali, jarakTali, layerTali, QueryTriggerInteraction.Collide))
        {
            if (manajer.MilikTali(hitTali.collider.transform)) menatapTali = true; // Tali yang ditatap
        }

        if (adaHit)
        {
            // Cek Tujuan lanyard dulu (Tujuan bukan ItemEquip)
            pesanLanyard = SistemLanyard.PesanTatapSemua(hit.collider);

            if (pesanLanyard == null)
            {
                ItemEquip equip = hit.collider.GetComponentInParent<ItemEquip>(); // Cek ItemEquip
                if (equip != null)
                {
                    bool sedangDipakai = inventaris.SedangDipegang(equip); // Cek dipakai
                    bool slotPenuh = inventaris.SlotTerisi(equip.slot); // Cek slot penuh

                    if (!sedangDipakai && !slotPenuh) // Dua-duanya false
                        kandidatEquip = equip; // Jadi kandidat
                }
                else
                {
                    // Cek Lifeline: bisa dipasangi Sumber kalau Sumber sedang di tangan kanan
                    Lifeline lf = hit.collider.GetComponentInParent<Lifeline>();
                    if (lf != null && SistemLanyard.SumberDiTanganSemua())
                    {
                        kandidatLifeline = lf;
                        titikTatapLifeline = hit.point;
                    }
                }
            }
        }

        UpdatePrompt(); // Perbarui UI

        if (Input.GetKeyDown(tombolEquip) && !GamePasang.Aktif) // E ditekan (selama game, E jadi huruf password)
        {
            if (menatapTali) { manajer.CopotTali(); return; } // Lepas tali steel

            if (pesanLanyard != null)
                return; // Menatap Tujuan: E tidak melakukan apa-apa (Tujuan diatur lewat tombolnya sendiri)

            if (kandidatLifeline != null)
                SistemLanyard.PasangKeLifelineSemua(kandidatLifeline, titikTatapLifeline); // Pasang Sumber ke Lifeline
            else if (kandidatEquip != null)
            {
                if (kandidatEquip.slot == ItemEquip.JenisSlot.FullBodyHarness) PakaiFBH(kandidatEquip); // FBH lewat game
                else inventaris.Equip(kandidatEquip); // Ambil alat (termasuk Sumber yang terpasang di Lifeline)
            }
            else
                inventaris.Unequip(ItemEquip.JenisSlot.PeganganTanganKanan); // Lepas alat tangan
        }
    }

    // Pakai FBH: jalankan game dulu, FBH baru dipakai setelah game selesai
    void PakaiFBH(ItemEquip fbh)
    {
        GamePasang g = GamePasang.Instance;
        if (g == null) // Tanpa game: langsung dipakai, tidak rapat
        {
            Debug.LogWarning("[DeteksiInteraksi] Tidak ada GamePasang di scene: FBH dipakai langsung dan tidak rapat.", this);
            inventaris.Equip(fbh);
            SistemLanyard.AturRapatFBHSemua(false);
            return;
        }
        g.Mulai(GamePasang.Jenis.FBH, rapat =>
        {
            if (inventaris.SlotTerisi(fbh.slot)) return; // Slot sudah terisi selama game: batal
            inventaris.Equip(fbh);
            if (inventaris.fullBodyHarness == fbh) SistemLanyard.AturRapatFBHSemua(rapat); // Rapat hanya kalau password benar
        });
    }

    void UpdatePrompt()
    {
        if (textPrompt == null) return; // Guard
        if (GamePasang.Aktif) { textPrompt.gameObject.SetActive(false); return; } // Selama game, prompt disembunyikan

        if (menatapTali) // Menatap tali steel
        {
            textPrompt.gameObject.SetActive(true); // Muncul
            textPrompt.text = manajer.PesanTali(tombolEquip);
        }
        else if (pesanLanyard != null) // Menatap Tujuan
        {
            textPrompt.gameObject.SetActive(true); // Muncul
            textPrompt.text = pesanLanyard;
        }
        else if (kandidatLifeline != null) // Menatap Lifeline sambil memegang Sumber
        {
            textPrompt.gameObject.SetActive(true); // Muncul
            textPrompt.text = $"Tekan {tombolEquip} untuk pasang {inventaris.peganganTanganKanan.namaItem} ke Lifeline";
        }
        else if (kandidatEquip != null) // Menatap alat
        {
            textPrompt.gameObject.SetActive(true); // Muncul
            textPrompt.text = $"Tekan {tombolEquip} untuk ambil {kandidatEquip.namaItem}";
        }
        else textPrompt.gameObject.SetActive(false); // Sembunyi
    }
}