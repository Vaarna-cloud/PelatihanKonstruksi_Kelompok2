using UnityEngine;
using System.Collections.Generic;

// Class utama untuk mengatur semua inventaris (equip, lepas, lempar, tas/pouch).
public class Inventaris : MonoBehaviour
{
    [Header("Referensi Pemain")]
    public Transform figure; // Transform utama karakter (untuk arah lempar)
    public Collider colliderFigure; // Collider karakter (untuk abaikan tabrakan)
    public AudioSource audioSource; // Suara saat ambil/lepas item

    [Header("Titik Pegang Tunggal")]
    public Transform titikPegangPeganganTanganKanan; // Posisi barang di tangan kanan
    public Transform titikPegangMata; // Posisi barang di mata (kacamata)
    public Transform titikPegangHidungMulut; // Posisi barang di hidung/mulut (masker)
    public Transform titikPegangKepala; // Posisi barang di kepala (helm)
    public Transform titikPegangPouch; // Posisi tas di badan
    public Transform titikPegangFullBodyHarness; // Posisi rompi di badan

    [Header("Titik Pegang Berpasangan")]
    public Transform titikPegangKupingKiri; // Posisi earplug kiri
    public Transform titikPegangKupingKanan; // Posisi earplug kanan
    public Transform titikPegangTanganKeduaKiri; // Posisi sarung tangan kiri
    public Transform titikPegangTanganKeduaKanan; // Posisi sarung tangan kanan
    public Transform titikPegangKakiKiri; // Posisi sepatu kiri
    public Transform titikPegangKakiKanan; // Posisi sepatu kanan

    [Header("Isi Slot Tunggal (Runtime)")]
    public ItemEquip peganganTanganKanan; // Menyimpan data item yang sedang di tangan
    public ItemEquip mata; // Menyimpan data item yang sedang di mata
    public ItemEquip hidungMulut; // Menyimpan data item yang sedang di hidung
    public ItemEquip kepala; // Menyimpan data item yang sedang di kepala
    public ItemEquip pouch; // Menyimpan data tas yang sedang dipakai
    public ItemEquip fullBodyHarness; // Data rompi pengaman

    // ===== PENGATURAN POUCH =====
    [Header("Pengaturan Pouch")]
    [Min(1)] public int kapasitasPouch = 2; // Menentukan berapa banyak slot barang di dalam tas
    [Tooltip("Jarak pergeseran (X, Y, Z) untuk tiap slot tambahan. Slot 1 (indeks 0) tidak digeser.")]
    public Vector3 offsetAntarSlot = new Vector3(0f, 0f, 0.05f); // Jarak antar barang di dalam tas agar tidak tumpang tindih
    [Tooltip("Otomatis disesuaikan ukurannya oleh script saat game mulai.")]
    public List<ItemEquip> isiPouchList = new List<ItemEquip>(); // List yang menampung semua barang di dalam tas

    [Header("Isi Slot Berpasangan (Runtime)")]
    public ItemEquip kupingKiri; // Data item di kuping kiri
    public ItemEquip kupingKanan; // Data item di kuping kanan
    public ItemEquip tanganKeduaKiri; // Data item di tangan kedua kiri
    public ItemEquip tanganKeduaKanan; // Data item di tangan kedua kanan
    public ItemEquip kakiKiri; // Data item di kaki kiri
    public ItemEquip kakiKanan; // Data item di kaki kanan

    [Header("Tombol Lepas Slot Tunggal")]
    public KeyCode tombolLepasMata = KeyCode.Alpha1; // Tombol lepas kacamata
    public KeyCode tombolLepasHidungMulut = KeyCode.Alpha2; // Tombol lepas masker
    public KeyCode tombolLepasKepala = KeyCode.Alpha3; // Tombol lepas helm
    public KeyCode tombolLepasPouch = KeyCode.Alpha7; // Tombol lepas tas
    public KeyCode tombolLepasFBH = KeyCode.Alpha8; // Tombol lepas rompi

    [Header("Tombol Lepas Slot Berpasangan")]
    public KeyCode tombolLepasKuping = KeyCode.Alpha4; // Tombol lepas earplug
    public KeyCode tombolLepasTanganKedua = KeyCode.Alpha5; // Tombol lepas sarung tangan
    public KeyCode tombolLepasKaki = KeyCode.Alpha6; // Tombol lepas sepatu

    [Header("Tombol Swap Pouch")]
    public KeyCode tombolSwapPouch = KeyCode.R; // Tombol untuk memutar/menukar isi tas

    // Dipanggil di akhir LateUpdate, setelah semua item ditempelkan (dipakai SistemLanyard)
    public event System.Action SetelahTempel;

    private bool pouchTerlepas; // Status: true jika tas sedang dilempar ke tanah (tidak dipakai)

    // Fungsi yang dipanggil pertama kali saat game dimulai
    void Awake()
    {
        // Menyesuaikan jumlah slot di List dengan kapasitas yang diinput di Inspector
        while (isiPouchList.Count < kapasitasPouch) isiPouchList.Add(null); // Tambah slot kosong jika list kurang
        while (isiPouchList.Count > kapasitasPouch) isiPouchList.RemoveAt(isiPouchList.Count - 1); // Hapus slot jika list kelebihan
    }

    // ===== HELPER FISIKA =====
    // Fungsi untuk mengatur fisika item (dipegang atau dibuang)
    void SetFisika(ItemEquip item, bool dipegang)
    {
        if (item == null) return; // Jika item kosong, abaikan

        // Jika dipegang, matikan fisika (isKinematic = true). Jika dilepas, nyalakan fisika (false)
        if (item.rb != null) item.rb.isKinematic = dipegang;

        // Jika dipegang, matikan collider. Jika dilepas, nyalakan collider
        foreach (var c in item.ColliderValid()) c.enabled = !dipegang;
    }

    // ===== EQUIP =====
    // Fungsi untuk memakai/mengambil item
    public void Equip(ItemEquip item)
    {
        if (item == null) return; // Jika tidak ada item, keluar

        // Khusus Pouch: Jika tas yang diambil adalah tas yang tadinya dilempar, pasang lagi
        if (item.slot == ItemEquip.JenisSlot.Pouch && item == pouch && pouchTerlepas)
        {
            pouchTerlepas = false; // Tandai tas sudah dipakai lagi
            SetFisika(item, true); // Matikan fisika
            IgnoreCollisionPemain(item, true); // Abaikan tabrakan dengan pemain
            PutarSuara(item.suaraAmbil); // Mainkan suara ambil
            return;
        }

        // Khusus Kuping: Bisa menampung kiri dan kanan
        if (item.slot == ItemEquip.JenisSlot.Kuping)
        {
            if (kupingKanan == null) { kupingKanan = item; } // Taruh di kanan jika kosong
            else if (kupingKiri == null) { kupingKiri = item; } // Taruh di kiri jika kanan penuh
            else return; // Jika dua-duanya penuh, gagal equip
        }
        else
        {
            // Untuk slot tunggal (Mata, Kepala, FBH, dll)
            ref ItemEquip slotTujuan = ref AmbilFieldSlot(item.slot); // Ambil referensi slot tujuan
            if (slotTujuan != null) return; // Jika slot sudah terisi, gagal equip
            slotTujuan = item; // Taruh item di slot
        }

        SetFisika(item, true); // Matikan fisika karena dipegang
        IgnoreCollisionPemain(item, true); // Abaikan tabrakan dengan pemain
        PutarSuara(item.suaraAmbil); // Mainkan suara
    }

    // ===== UNEQUIP =====
    // Fungsi untuk melepas item dari slot
    public void Unequip(ItemEquip.JenisSlot slot)
    {
        // Jika yang dilepas adalah Pouch
        if (slot == ItemEquip.JenisSlot.Pouch)
        {
            if (pouch == null || pouchTerlepas) return; // Jika tidak ada tas, keluar
            LepasPouch(); // Panggil fungsi khusus lepas tas
            return;
        }

        // Jika yang dilepas adalah Kuping
        if (slot == ItemEquip.JenisSlot.Kuping)
        {
            if (kupingKiri != null) { LepasItem(kupingKiri); kupingKiri = null; } // Lepas kiri jika ada
            else if (kupingKanan != null) { LepasItem(kupingKanan); kupingKanan = null; } // Lepas kanan jika kiri kosong
            return;
        }

        // Jika yang dilepas adalah Tangan Kedua
        if (slot == ItemEquip.JenisSlot.TanganKeduaKiri || slot == ItemEquip.JenisSlot.TanganKeduaKanan)
        {
            if (tanganKeduaKiri != null) { LepasItem(tanganKeduaKiri); tanganKeduaKiri = null; }
            else if (tanganKeduaKanan != null) { LepasItem(tanganKeduaKanan); tanganKeduaKanan = null; }
            return;
        }

        // Jika yang dilepas adalah Kaki
        if (slot == ItemEquip.JenisSlot.KakiKiri || slot == ItemEquip.JenisSlot.KakiKanan)
        {
            if (kakiKiri != null) { LepasItem(kakiKiri); kakiKiri = null; }
            else if (kakiKanan != null) { LepasItem(kakiKanan); kakiKanan = null; }
            return;
        }

        // Untuk slot tunggal lainnya (Mata, Kepala, FBH, dll)
        ref ItemEquip field = ref AmbilFieldSlot(slot); // Ambil referensi slot
        if (field == null) return; // Jika kosong, keluar
        LepasItem(field); // Lempar item
        field = null; // Kosongkan slot
    }

    // Keluarkan item dari tangan kanan TANPA melempar (dipakai SistemLanyard saat Sumber dipasang
    // ke Lifeline / FBH). Fisika & collider item diatur oleh pemanggil.
    public void PindahkanDariTangan(ItemEquip item)
    {
        if (item == null || peganganTanganKanan != item) return; // Harus item yang ada di tangan
        peganganTanganKanan = null; // Kosongkan tangan
        PutarSuara(item.suaraLepas); // Suara lepas
    }

    // Fungsi khusus untuk melepas tas (karena isinya harus tetap menempel)
    void LepasPouch()
    {
        if (pouch == null || pouchTerlepas) return; // Pastikan tas ada dan belum dilepas

        ItemEquip p = pouch; // Simpan tas ke variabel sementara

        IgnoreCollisionPemain(p, false); // Nyalakan lagi tabrakan dengan pemain
        SetFisika(p, false); // Nyalakan fisika tas (jatuh bebas)

        // Tentukan titik keluar lemparan (titikKeluar kustom atau titik pegang tas)
        Transform acuan = p.titikKeluar != null ? p.titikKeluar : AmbilTitikPegang(p.slot);
        if (acuan != null)
        {
            // Pindahkan posisi tas ke titik keluar + offset rotasi/posisi
            p.transform.position = acuan.position + acuan.rotation * p.offsetLemparPosisi;
            p.transform.rotation = acuan.rotation * Quaternion.Euler(p.offsetLemparRotasi);
        }

        // Beri kecepatan lemparan ke depan
        if (p.rb != null)
        {
            Vector3 arah = figure != null ? figure.forward : Vector3.forward; // Arah hadap pemain
            p.rb.velocity = arah * p.kekuatanLempar; // Lempar
        }

        // Isi tas TETAP dimatikan fisikanya (tetap menempel di tas)
        foreach (var isi in isiPouchList)
        {
            if (isi != null) SetFisika(isi, true);
        }

        pouchTerlepas = true; // Tandai tas sedang dilepas
        PutarSuara(p.suaraLepas); // Suara lepas
    }

    // Fungsi umum untuk melempar item biasa
    void LepasItem(ItemEquip item)
    {
        if (item == null) return; // Jika kosong, keluar

        IgnoreCollisionPemain(item, false); // Nyalakan tabrakan pemain
        SetFisika(item, false); // Nyalakan fisika

        // Tentukan titik keluar
        Transform acuan = item.titikKeluar;
        if (acuan == null) acuan = AmbilTitikPegang(item.slot); // Jika kosong, pakai titik pegang normal

        if (acuan != null)
        {
            // Teleport posisi dan rotasi item ke luar
            item.transform.position = acuan.position + acuan.rotation * item.offsetLemparPosisi;
            item.transform.rotation = acuan.rotation * Quaternion.Euler(item.offsetLemparRotasi);
        }

        // Beri kecepatan lempar
        if (item.rb != null)
        {
            Vector3 arah = figure != null ? figure.forward : Vector3.forward;
            item.rb.velocity = arah * item.kekuatanLempar;
        }

        PutarSuara(item.suaraLepas); // Suara lepas
    }

    // ===== SWAP POUCH (SISTEM ROTASI ANTREAN) =====
    // Fungsi utama untuk menukar barang di tangan dengan barang di dalam tas
    public void SwapPouch()
    {
        // Pastikan tas ada, tidak terlepas, dan barang di tangan boleh masuk tas
        if (pouch == null || pouchTerlepas) return;
        if (peganganTanganKanan != null && !peganganTanganKanan.bolehMasukPouch) return;

        // 1. Satukan semua slot menjadi 1 antrean raksasa
        List<ItemEquip> antrean = new List<ItemEquip>();

        antrean.Add(peganganTanganKanan); // Posisi ke-0 (paling depan) = Tangan Kanan
        foreach (var isi in isiPouchList)
        {
            antrean.Add(isi); // Posisi ke-1, ke-2, dst = Isi Tas (meskipun kosong/null)
        }

        // 2. Ambil item dari urutan paling belakang
        ItemEquip palingBelakang = antrean[antrean.Count - 1];

        // 3. Geser semua item ke kanan sebanyak 1 langkah
        for (int i = antrean.Count - 1; i > 0; i--)
        {
            antrean[i] = antrean[i - 1]; // Posisi sekarang diisi oleh posisi di depannya
        }

        // 4. Taruh item paling belakang tadi ke posisi paling depan (tangan)
        antrean[0] = palingBelakang;

        // 5. Kembalikan data antrean ke slot masing-masing
        peganganTanganKanan = antrean[0]; // Tangan dapat barang baru
        for (int i = 0; i < isiPouchList.Count; i++)
        {
            isiPouchList[i] = antrean[i + 1]; // Sisa antrean dibagikan ke dalam tas
        }

        // 6. Pastikan semua item di tangan dan di tas dimatikan fisikanya (dipegang)
        if (peganganTanganKanan != null) SetFisika(peganganTanganKanan, true);
        foreach (var isi in isiPouchList)
        {
            if (isi != null) SetFisika(isi, true);
        }
    }

    // Fungsi untuk memutar suara
    void PutarSuara(AudioClip clip)
    {
        if (clip == null || audioSource == null) return; // Jika tidak ada suara, keluar
        audioSource.PlayOneShot(clip); // Putar suara sekali
    }

    // Fungsi untuk mengabaikan tabrakan antara item dan pemain
    void IgnoreCollisionPemain(ItemEquip item, bool abaikan)
    {
        if (item == null || colliderFigure == null) return; // Jika kosong, keluar
        foreach (var c in item.ColliderValid())
            Physics.IgnoreCollision(c, colliderFigure, abaikan); // Set abaikan tabrakan
    }

    // Fungsi helper untuk mendapatkan referensi variabel slot berdasarkan Enum
    ref ItemEquip AmbilFieldSlot(ItemEquip.JenisSlot slot)
    {
        switch (slot)
        {
            case ItemEquip.JenisSlot.PeganganTanganKanan: return ref peganganTanganKanan;
            case ItemEquip.JenisSlot.Mata: return ref mata;
            case ItemEquip.JenisSlot.HidungMulut: return ref hidungMulut;
            case ItemEquip.JenisSlot.Kepala: return ref kepala;
            case ItemEquip.JenisSlot.Pouch: return ref pouch;
            case ItemEquip.JenisSlot.FullBodyHarness: return ref fullBodyHarness;
            case ItemEquip.JenisSlot.TanganKeduaKiri: return ref tanganKeduaKiri;
            case ItemEquip.JenisSlot.TanganKeduaKanan: return ref tanganKeduaKanan;
            case ItemEquip.JenisSlot.KakiKiri: return ref kakiKiri;
            case ItemEquip.JenisSlot.KakiKanan: return ref kakiKanan;
            default: throw new System.Exception("Slot tidak dikenal");
        }
    }

    // Fungsi helper untuk mendapatkan titik pegang (Transform) berdasarkan Enum
    Transform AmbilTitikPegang(ItemEquip.JenisSlot slot)
    {
        switch (slot)
        {
            case ItemEquip.JenisSlot.PeganganTanganKanan: return titikPegangPeganganTanganKanan;
            case ItemEquip.JenisSlot.Mata: return titikPegangMata;
            case ItemEquip.JenisSlot.HidungMulut: return titikPegangHidungMulut;
            case ItemEquip.JenisSlot.Kepala: return titikPegangKepala;
            case ItemEquip.JenisSlot.Pouch: return titikPegangPouch;
            case ItemEquip.JenisSlot.FullBodyHarness: return titikPegangFullBodyHarness;
            case ItemEquip.JenisSlot.Kuping: return kupingKiri != null ? titikPegangKupingKiri : titikPegangKupingKanan;
            case ItemEquip.JenisSlot.TanganKeduaKiri: return titikPegangTanganKeduaKiri;
            case ItemEquip.JenisSlot.TanganKeduaKanan: return titikPegangTanganKeduaKanan;
            case ItemEquip.JenisSlot.KakiKiri: return titikPegangKakiKiri;
            case ItemEquip.JenisSlot.KakiKanan: return titikPegangKakiKanan;
            default: return null;
        }
    }

    // Fungsi untuk mengecek apakah sebuah slot sedang terisi atau tidak
    public bool SlotTerisi(ItemEquip.JenisSlot slot)
    {
        switch (slot)
        {
            case ItemEquip.JenisSlot.PeganganTanganKanan: return peganganTanganKanan != null;
            case ItemEquip.JenisSlot.Mata: return mata != null;
            case ItemEquip.JenisSlot.HidungMulut: return hidungMulut != null;
            case ItemEquip.JenisSlot.Kepala: return kepala != null;
            case ItemEquip.JenisSlot.Pouch: return pouch != null && !pouchTerlepas;
            case ItemEquip.JenisSlot.FullBodyHarness: return fullBodyHarness != null;
            case ItemEquip.JenisSlot.Kuping: return kupingKiri != null && kupingKanan != null;
            case ItemEquip.JenisSlot.TanganKeduaKiri: return tanganKeduaKiri != null;
            case ItemEquip.JenisSlot.TanganKeduaKanan: return tanganKeduaKanan != null;
            case ItemEquip.JenisSlot.KakiKiri: return kakiKiri != null;
            case ItemEquip.JenisSlot.KakiKanan: return kakiKanan != null;
            default: return false;
        }
    }

    // Fungsi yang dipanggil setiap frame setelah Update (untuk visual)
    void LateUpdate()
    {
        // Tempelkan semua item yang sedang dipegang ke titik pegangnya
        Tempel(peganganTanganKanan);
        Tempel(mata);
        Tempel(hidungMulut);
        Tempel(kepala);
        Tempel(kupingKiri);
        Tempel(kupingKanan);
        Tempel(tanganKeduaKiri);
        Tempel(tanganKeduaKanan);
        Tempel(kakiKiri);
        Tempel(kakiKanan);
        Tempel(fullBodyHarness); // Rompi pengaman di badan

        TempelPouch();        // Tempelkan tas ke badan (hanya jika dipakai)
        TempelIsiPouch();     // Tempelkan isi tas ke tas (selalu, meskipun tas dilempar)

        SetelahTempel?.Invoke(); // Beri kesempatan SistemLanyard bekerja setelah posisi final
    }

    // Fungsi umum untuk menempelkan item ke titik pegangnya
    void Tempel(ItemEquip item)
    {
        if (item == null) return; // Jika kosong, keluar

        Transform titik;
        // Tentukan titik pegang (khusus kuping, dicek kiri atau kanan)
        if (item.slot == ItemEquip.JenisSlot.Kuping)
            titik = (item == kupingKiri) ? titikPegangKupingKiri : titikPegangKupingKanan;
        else
            titik = AmbilTitikPegang(item.slot);

        if (titik == null) return; // Jika titik pegang tidak di-set, keluar

        // Atur posisi item = posisi titik pegang + offset (dikali rotasi titik pegang)
        item.transform.position = titik.position + titik.rotation * item.offsetPosisi;
        // Atur rotasi item = rotasi titik pegang + offset rotasi
        item.transform.rotation = titik.rotation * Quaternion.Euler(item.offsetRotasi);
    }

    // Fungsi untuk menempelkan tas ke badan (jika tidak terlepas)
    void TempelPouch()
    {
        if (pouch == null || pouchTerlepas) return; // Jika tidak ada tas atau terlepas, keluar
        Tempel(pouch); // Tempelkan tas
    }

    // Fungsi untuk menempelkan semua isi tas
    void TempelIsiPouch()
    {
        if (pouch == null) return; // Jika tidak ada tas, keluar

        // Loop semua slot di dalam list tas
        for (int i = 0; i < isiPouchList.Count; i++)
        {
            ItemEquip isi = isiPouchList[i]; // Ambil item
            if (isi == null) continue; // Skip jika slot kosong

            // Hitung pergeseran berdasarkan indeks slot (slot 0 tidak geser, slot 1 geser 1x, dst)
            Vector3 pergeseran = offsetAntarSlot * i;

            // Hitung posisi akhir: posisi tas + rotasi tas * (offset item + pergeseran antar slot)
            Vector3 posAkhir = pouch.transform.position + pouch.transform.rotation * (isi.offsetPosisiDiPouch + pergeseran);

            // Hitung rotasi akhir: rotasi tas * offset rotasi item
            Quaternion rotAkhir = pouch.transform.rotation * Quaternion.Euler(isi.offsetRotasiDiPouch);

            isi.transform.position = posAkhir; // Terapkan posisi
            isi.transform.rotation = rotAkhir; // Terapkan rotasi
        }
    }

    // Fungsi yang dipanggil setiap frame
    void Update()
    {
        // Cek input tombol lepas
        if (Input.GetKeyDown(tombolLepasMata)) Unequip(ItemEquip.JenisSlot.Mata);
        if (Input.GetKeyDown(tombolLepasHidungMulut)) Unequip(ItemEquip.JenisSlot.HidungMulut);
        if (Input.GetKeyDown(tombolLepasKepala)) Unequip(ItemEquip.JenisSlot.Kepala);
        if (Input.GetKeyDown(tombolLepasPouch)) Unequip(ItemEquip.JenisSlot.Pouch);
        if (Input.GetKeyDown(tombolLepasKuping)) Unequip(ItemEquip.JenisSlot.Kuping);
        if (Input.GetKeyDown(tombolLepasTanganKedua)) Unequip(ItemEquip.JenisSlot.TanganKeduaKiri);
        if (Input.GetKeyDown(tombolLepasKaki)) Unequip(ItemEquip.JenisSlot.KakiKiri);
        if (Input.GetKeyDown(tombolLepasFBH)) Unequip(ItemEquip.JenisSlot.FullBodyHarness);

        // Cek input tombol swap tas
        if (Input.GetKeyDown(tombolSwapPouch)) SwapPouch();
    }

    // Fungsi untuk mengecek apakah sebuah item sedang dipegang (untuk cegah ambil ganda)
    public bool SedangDipegang(ItemEquip item)
    {
        // Cek apakah item adalah tas yang dipakai
        bool pouchDiSlot = pouch != null && !pouchTerlepas && item == pouch;

        // Cek apakah item ada di dalam isi tas
        bool adaDiPouch = false;
        foreach (var isi in isiPouchList)
        {
            if (isi == item) { adaDiPouch = true; break; } // Jika ketemu, tandai true
        }

        // Kembalikan true jika item ada di tangan, slot mana pun, atau di dalam tas
        return pouchDiSlot || adaDiPouch
            || item == peganganTanganKanan || item == mata || item == hidungMulut || item == kepala
            || item == fullBodyHarness
            || item == kupingKiri || item == kupingKanan
            || item == tanganKeduaKiri || item == tanganKeduaKanan
            || item == kakiKiri || item == kakiKanan;
    }
}