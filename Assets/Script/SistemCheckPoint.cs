using UnityEngine;

public class SistemCheckpoint : MonoBehaviour
{
    [System.Serializable]
    public class CheckpointData
    {
        public Collider areaCheckpoint; // Collider (Box/Sphere) yang jadi area
        public Renderer visualCheckpoint; // Mesh bendera/lampu yang diubah warnanya
        public Transform titikTeleport; // Transform titik kemunculan player
    }

    [Header("Referensi")]
    public Penggerak_Figur penggerak;
    public KeyCode tombolTeleport = KeyCode.C; // Tombol untuk teleport
    public float cooldownTeleport = 5f; // Jeda waktu sebelum bisa teleport lagi
    [Tooltip("Centang = teleport hanya bisa saat pemain menggantung di lanyard (semua rapat, tertahan tali).")]
    public bool wajibMenggantung = true; // Syarat menggantung dari SistemLanyard
    [Tooltip("Centang = teleport hanya bisa kalau pemain sudah di udara terus-menerus selama Durasi Minimal Di Udara (kaki tidak menyentuh tanah).")]
    public bool wajibDiUdara = true; // Syarat di udara
    [Min(0f)] public float durasiMinimalDiUdara = 1f; // Berapa detik harus di udara dulu (menahan kedipan isGrounded)

    [Header("Teleport Offset (Berlaku ke semua)")]
    public Vector3 offsetTeleportPosisi = Vector3.zero; // Geser posisi dari titik teleport
    public Vector3 offsetTeleportRotasi = Vector3.zero; // Rotasi tambahan dari titik teleport

    [Header("Daftar Checkpoint")]
    public CheckpointData[] daftarCheckpoint;

    [Header("Pengaturan Visual")]
    public bool aktifkanVisual = true; // Jika dimatikan, warna tidak akan berubah
    public Color warnaAktif = Color.green; // Warna untuk checkpoint yang sedang aktif (terdekat)
    [Range(0f, 1f)] public float alphaAktif = 1f; // Opasitas checkpoint aktif

    public string namaPropertyWarna = "_Color"; // Standar = _Color, URP = _BaseColor

    [Header("Debugging")]
    public bool tampilkanDebugLog = true; // Centang untuk lihat log di Console

    // ===== State internal =====
    private int indeksCheckpointAktif = -1; // Menyimpan indeks checkpoint yang sedang aktif (untuk visual)
    private float timerCooldown = 0f; // Timer cooldown
    private float waktuDiUdara = 0f; // Lama pemain terus-menerus di udara
    private MaterialPropertyBlock mpb; // Untuk mengubah warna tanpa instansiasi

    // Warna asli tiap checkpoint (diambil dari material saat Start), dipakai sebagai warna "belum aktif"
    private Color[] warnaAsliCheckpoint;
    private float[] alphaAsliCheckpoint;

    void Start()
    {
        mpb = new MaterialPropertyBlock();

        // Simpan warna asli tiap checkpoint dari material mesh-nya
        warnaAsliCheckpoint = new Color[daftarCheckpoint.Length];
        alphaAsliCheckpoint = new float[daftarCheckpoint.Length];

        for (int i = 0; i < daftarCheckpoint.Length; i++)
        {
            CheckpointData cp = daftarCheckpoint[i];
            if (cp.visualCheckpoint == null) continue;

            string prop = namaPropertyWarna;
            if (cp.visualCheckpoint.sharedMaterial != null && !cp.visualCheckpoint.sharedMaterial.HasProperty(prop))
            {
                if (cp.visualCheckpoint.sharedMaterial.HasProperty("_BaseColor")) prop = "_BaseColor";
            }

            if (cp.visualCheckpoint.sharedMaterial != null && cp.visualCheckpoint.sharedMaterial.HasProperty(prop))
            {
                Color asli = cp.visualCheckpoint.sharedMaterial.GetColor(prop);
                warnaAsliCheckpoint[i] = asli;
                alphaAsliCheckpoint[i] = asli.a;
            }
            else
            {
                // Fallback kalau material tidak punya property warna
                warnaAsliCheckpoint[i] = Color.white;
                alphaAsliCheckpoint[i] = 1f;
            }
        }

        indeksCheckpointAktif = -1; // Pastikan di awal tidak ada yang aktif
        UpdateSemuaWarnaVisual();
    }

    void Update()
    {
        if (penggerak == null || penggerak.figure == null) return; // Guard jika referensi kosong

        // 1. Kurangi cooldown
        if (timerCooldown > 0f) timerCooldown -= Time.deltaTime;

        // 1b. Hitung lama di udara (reset begitu kaki menyentuh tanah)
        if (penggerak.DiUdaraSekarang) waktuDiUdara += Time.deltaTime; // Pakai status terkini (setelah tarikan tali), bukan DiTanah
        else waktuDiUdara = 0f;

        // 2. Cek posisi pemain (untuk visual checkpoint terdekat)
        CekPosisiPemain();

        // 3. Logika Teleport
        if (Input.GetKeyDown(tombolTeleport))
        {
            if (timerCooldown <= 0f)
            {
                if (wajibMenggantung && !SistemLanyard.SedangMenggantungSemua()) // Belum menggantung = ditolak
                {
                    if (tampilkanDebugLog) Debug.Log("[Checkpoint] Teleport ditolak: pemain tidak sedang menggantung.");
                }
                else if (wajibDiUdara && waktuDiUdara < durasiMinimalDiUdara) // Belum cukup lama di udara = ditolak
                {
                    if (tampilkanDebugLog) Debug.Log("[Checkpoint] Teleport ditolak: pemain belum cukup lama di udara.");
                }
                else TeleportKeCheckpoint();
            }
        }
    }

    void CekPosisiPemain()
    {
        Vector3 posisiPemain = penggerak.figure.position; // Ambil posisi asli (tanpa offset)
        int checkpointBaru = -1;
        float jarakTerdekat = float.MaxValue;

        for (int i = 0; i < daftarCheckpoint.Length; i++)
        {
            Collider col = daftarCheckpoint[i].areaCheckpoint;
            if (col == null) continue;

            // Cek apakah posisi pemain ada di dalam kotak Collider
            if (col.bounds.Contains(posisiPemain))
            {
                // Pilih yang paling dekat dengan titik teleport (deterministik, tidak bergantung urutan array)
                Transform titik = daftarCheckpoint[i].titikTeleport;
                float jarak = (titik != null)
                    ? Vector3.SqrMagnitude(titik.position - posisiPemain)
                    : Vector3.SqrMagnitude(col.ClosestPoint(posisiPemain) - posisiPemain);

                if (jarak < jarakTerdekat)
                {
                    jarakTerdekat = jarak;
                    checkpointBaru = i;
                }
            }
        }

        // Jika masuk ke area checkpoint baru
        if (checkpointBaru != -1 && indeksCheckpointAktif != checkpointBaru)
        {
            indeksCheckpointAktif = checkpointBaru;
            if (aktifkanVisual) UpdateSemuaWarnaVisual();

            if (tampilkanDebugLog)
                Debug.Log($"[Checkpoint] Player menyentuh Checkpoint indeks ke-{indeksCheckpointAktif}");
        }
    }

    void TeleportKeCheckpoint()
    {
        // Cari checkpoint terdekat dari posisi pemain saat ini (berdasarkan titikTeleport)
        Vector3 posisiPemain = penggerak.figure.position;
        int indeksTerdekat = -1;
        float jarakTerdekat = float.MaxValue;

        for (int i = 0; i < daftarCheckpoint.Length; i++)
        {
            CheckpointData cp = daftarCheckpoint[i];
            if (cp.titikTeleport == null) continue;

            float jarak = Vector3.SqrMagnitude(cp.titikTeleport.position - posisiPemain);
            if (jarak < jarakTerdekat)
            {
                jarakTerdekat = jarak;
                indeksTerdekat = i;
            }
        }

        if (indeksTerdekat == -1)
        {
            if (tampilkanDebugLog) Debug.LogWarning("[Checkpoint] Tidak ada checkpoint dengan titikTeleport yang valid!");
            return;
        }

        CheckpointData cpTarget = daftarCheckpoint[indeksTerdekat];

        // Hitung posisi & rotasi target
        Vector3 targetPosisi = cpTarget.titikTeleport.position + offsetTeleportPosisi;
        Quaternion targetRotasi = cpTarget.titikTeleport.rotation * Quaternion.Euler(offsetTeleportRotasi);

        CharacterController cc = penggerak.figure.GetComponent<CharacterController>();

        // Matikan CC sementara agar perpindahan posisi tidak ditolak fisika
        if (cc != null) cc.enabled = false;

        penggerak.figure.position = targetPosisi;
        penggerak.figure.rotation = targetRotasi;

        // Paksa Unity update fisika saat ini juga
        Physics.SyncTransforms();

        // Nyalakan CC lagi
        if (cc != null) cc.enabled = true;

        timerCooldown = cooldownTeleport;

        if (tampilkanDebugLog)
            Debug.Log($"[Checkpoint] Berhasil Teleport ke checkpoint terdekat indeks ke-{indeksTerdekat} (jarak {Mathf.Sqrt(jarakTerdekat):F2})");
    }

    void UpdateSemuaWarnaVisual()
    {
        if (!aktifkanVisual) return;

        for (int i = 0; i < daftarCheckpoint.Length; i++)
        {
            CheckpointData cp = daftarCheckpoint[i];
            if (cp.visualCheckpoint == null) continue;

            // Semua checkpoint pakai warna aktif, disentuh ataupun tidak
            Color finalColor = warnaAktif;
            finalColor.a = alphaAktif;

            Renderer r = cp.visualCheckpoint;

            // Pengecekan nama property shader
            string prop = namaPropertyWarna;
            if (r.sharedMaterial != null && !r.sharedMaterial.HasProperty(prop))
            {
                if (r.sharedMaterial.HasProperty("_BaseColor")) prop = "_BaseColor";
            }

            r.GetPropertyBlock(mpb); // Ambil property block
            mpb.SetColor(prop, finalColor); // Set warna
            r.SetPropertyBlock(mpb); // Terapkan ke renderer
        }
    }
}