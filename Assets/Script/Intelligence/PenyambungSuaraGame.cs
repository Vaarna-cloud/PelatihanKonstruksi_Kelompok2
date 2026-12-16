using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;
using TMPro;
using UnityEngine;

namespace Kelompok2.Intelligence
{
    /// <summary>
    /// TITIK SAMBUNG antara lapis kecerdasan dan dua penangkap suara milik tim:
    /// ManajemenSuaraCrane dan ManajemenSuaraPeriksa.
    ///
    /// Pembagian tugas:
    /// - Lapis penghasil data (Python): mengubah suara jadi teks + menghitung keyakinan, margin, SNR.
    /// - Script INI (kecerdasan di Unity): memutuskan kapan bertindak / menahan diri
    ///   (batas keyakinan, margin, kebisingan, zona ragu, perilaku saat terputus).
    /// - ManajemenSuaraCrane / ManajemenSuaraPeriksa: hanya mencocokkan teks ke daftar kata
    ///   lalu menjalankan crane / pemeriksaan. Keduanya tidak perlu diubah.
    ///
    /// Daftar kata dibaca langsung dari Inspector kedua script tim, lalu dikirim ke penghasil data
    /// agar kata yang bisa dikenali selalu sama dengan isi Inspector mereka.
    /// </summary>
    public class PenyambungSuaraGame : MonoBehaviour
    {
        // Token netral. CMD_C1..CMD_C4 mengikuti urutan enum ManajemenSuaraCrane.Perintah
        // (Mulai, Kiri, Kanan, Ulang). CMD_P1 = perintah periksa.
        public const string PrefixCrane = "CMD_C";
        public const string TokenPeriksa = "CMD_P1";

        [Header("Referensi (kosong = dicari otomatis)")]
        [SerializeField] private SignalReceiver signalReceiver;
        [SerializeField] private ManajemenSuaraCrane suaraCrane;
        [SerializeField] private ManajemenSuaraPeriksa suaraPeriksa;

        [Header("Batas Bertindak (keputusan kecerdasan)")]
        [Tooltip("Keyakinan >= nilai ini langsung diteruskan.")]
        [Range(0f, 1f)] [SerializeField] private float batasLangsung = 0.75f;
        [Tooltip("Keyakinan di bawah nilai ini ditolak. Di antara batasRagu dan batasLangsung = zona ragu.")]
        [Range(0f, 1f)] [SerializeField] private float batasRagu = 0.55f;
        [Tooltip("Selisih minimum dengan kandidat kata lain. Di bawah ini dianggap ambigu.")]
        [Range(0f, 1f)] [SerializeField] private float minMargin = 0.15f;
        [Tooltip("Rasio sinyal terhadap bising minimum (dB). Di bawah ini dianggap terlalu bising.")]
        [SerializeField] private float minSnrDb = 6f;

        [Header("Kestabilan Zona Ragu")]
        [Tooltip("Di zona ragu, perintah baru diteruskan bila perintah yang sama terdengar lagi dalam jendela ini (detik).")]
        [Min(0.5f)] [SerializeField] private float jendelaUlangDetik = 4f;

        [Header("Sinkron Kosakata ke Penghasil Data")]
        [SerializeField] private bool kirimKosakata = true;
        [SerializeField] private string generatorHost = "127.0.0.1";
        [SerializeField] private int generatorVocabPort = 5056;
        [Min(0.5f)] [SerializeField] private float resendIntervalSeconds = 2f;

        [Header("UI (opsional)")]
        [SerializeField] private TMP_Text textKeputusan;

        [Header("Status (Read-Only)")]
        [SerializeField] private bool terhubung;
        [SerializeField] private int revisiLokal;
        [SerializeField] private int revisiDipakai;
        [SerializeField] private bool kosakataSinkron;
        [SerializeField] private string kataDitolak = "";
        [SerializeField] private string keputusanTerakhir = "Menunggu suara...";

        private UdpClient _sender;
        private float _nextSendTime;
        private string _signature = "";
        private string _lastLoggedRejected = "";

        private string _tokenRagu;
        private float _yakinRagu;
        private float _waktuRagu = -999f;

        public bool Terhubung => terhubung;
        public bool KosakataSinkron => kosakataSinkron;
        public string KataDitolak => kataDitolak;
        public string KeputusanTerakhir => keputusanTerakhir;

        private void Awake()
        {
            if (signalReceiver == null) signalReceiver = GetComponent<SignalReceiver>();
            if (signalReceiver == null) signalReceiver = FindObjectOfType<SignalReceiver>();
            if (suaraCrane == null) suaraCrane = FindObjectOfType<ManajemenSuaraCrane>();
            if (suaraPeriksa == null) suaraPeriksa = FindObjectOfType<ManajemenSuaraPeriksa>();

            if (signalReceiver == null)
                Debug.LogError("[PenyambungSuaraGame] SignalReceiver tidak ditemukan. Pasang SignalReceiver di GameObject yang sama.", this);
            if (suaraCrane == null && suaraPeriksa == null)
                Debug.LogWarning("[PenyambungSuaraGame] ManajemenSuaraCrane maupun ManajemenSuaraPeriksa tidak ditemukan.", this);
        }

        private void OnEnable()
        {
            terhubung = false;
            kosakataSinkron = false;
            revisiDipakai = 0;
            _signature = "";
            _tokenRagu = null;

            if (kirimKosakata)
            {
                try { _sender = new UdpClient(); }
                catch (Exception ex) { Debug.LogError($"[PenyambungSuaraGame] Gagal membuat soket pengirim: {ex.Message}", this); }
            }

            if (signalReceiver != null)
            {
                signalReceiver.onPacketReceived.AddListener(HandlePacket);
                signalReceiver.onLinkStatusChanged.AddListener(HandleLinkStatus);
            }
        }

        private void OnDisable()
        {
            if (signalReceiver != null)
            {
                signalReceiver.onPacketReceived.RemoveListener(HandlePacket);
                signalReceiver.onLinkStatusChanged.RemoveListener(HandleLinkStatus);
            }

            if (_sender != null)
            {
                _sender.Close();
                _sender = null;
            }
        }

        private void Start()
        {
            if (!kirimKosakata) return;

            foreach (MonoBehaviour mb in FindObjectsOfType<MonoBehaviour>())
            {
                if (mb != null && mb.GetType().Name == "VoiceCommandVocabulary")
                {
                    Debug.LogWarning(
                        "[PenyambungSuaraGame] Ada VoiceCommandVocabulary di scene ini. Keduanya mengirim kosakata dan akan saling menimpa. " +
                        "Hapus VoiceCommandVocabulary atau matikan 'Kirim Kosakata' di salah satunya.", this);
                    break;
                }
            }
        }

        private void Update()
        {
            if (kirimKosakata && Time.unscaledTime >= _nextSendTime)
            {
                SendVocabulary();
            }
        }

        // ===================== KEPUTUSAN =====================

        private void HandlePacket(SignalPacket packet)
        {
            revisiDipakai = packet.vocab_rev;
            kataDitolak = packet.vocab_rejected ?? "";
            kosakataSinkron = revisiLokal > 0 && revisiDipakai == revisiLokal;
            LaporKataDitolak();

            // Detak jantung hanya menandai koneksi hidup, bukan perintah
            if (packet.heartbeat) return;

            string token = packet.token ?? "";
            string teks = packet.utterance ?? "";
            bool keCrane = token.StartsWith(PrefixCrane, StringComparison.Ordinal);
            bool kePeriksa = token == TokenPeriksa;

            if (!keCrane && !kePeriksa)
            {
                Catat($"\"{teks}\" bukan perintah game; menahan diri.");
                return;
            }

            if (packet.signal_to_noise_db < minSnrDb)
            {
                Catat($"\"{teks}\" terlalu bising (SNR {packet.signal_to_noise_db:F1} dB < {minSnrDb:F1} dB); menahan diri.");
                return;
            }

            if (packet.margin < minMargin)
            {
                Catat($"\"{teks}\" ambigu (margin {packet.margin:F2} < {minMargin:F2}); menahan diri.");
                return;
            }

            if (packet.confidence < batasRagu)
            {
                Catat($"\"{teks}\" kurang yakin ({packet.confidence:P0} < {batasRagu:P0}); menahan diri.");
                return;
            }

            float yakinDiteruskan = packet.confidence;

            if (packet.confidence < batasLangsung)
            {
                // Zona ragu: minta perintah yang sama terdengar sekali lagi sebelum bertindak
                bool ulanganCocok = _tokenRagu == token && Time.unscaledTime - _waktuRagu <= jendelaUlangDetik;
                if (!ulanganCocok)
                {
                    _tokenRagu = token;
                    _yakinRagu = packet.confidence;
                    _waktuRagu = Time.unscaledTime;
                    Catat($"\"{teks}\" kurang jelas ({packet.confidence:P0}); ucapkan sekali lagi untuk memastikan.");
                    return;
                }

                // Dua bukti searah digabung: peluang keduanya salah = (1 - y1)(1 - y2)
                yakinDiteruskan = 1f - (1f - _yakinRagu) * (1f - packet.confidence);
            }

            _tokenRagu = null;

            bool dijalankan;
            if (keCrane)
            {
                if (suaraCrane == null) { Catat("ManajemenSuaraCrane belum dipasang."); return; }
                dijalankan = suaraCrane.TerimaTeks(teks, yakinDiteruskan);
            }
            else
            {
                if (suaraPeriksa == null) { Catat("ManajemenSuaraPeriksa belum dipasang."); return; }
                dijalankan = suaraPeriksa.TerimaTeks(teks, yakinDiteruskan);
            }

            Catat($"\"{teks}\" ({yakinDiteruskan:P0}) diteruskan ke {(keCrane ? "crane" : "pemeriksa")}: " +
                  (dijalankan ? "dijalankan." : "ditolak oleh game (lihat log penangkap)."));
        }

        private void HandleLinkStatus(bool alive)
        {
            terhubung = alive;
            if (suaraCrane != null) suaraCrane.AturStatusKoneksi(alive);
            if (suaraPeriksa != null) suaraPeriksa.AturStatusKoneksi(alive);

            if (!alive)
            {
                // Saat terputus: buang perintah ragu yang tertunda, jangan menebak
                _tokenRagu = null;
                kosakataSinkron = false;
                Catat("Koneksi penghasil data terputus; tidak ada perintah suara yang dijalankan. Gunakan keyboard.");
            }
            else
            {
                Catat("Koneksi penghasil data tersambung.");
            }
        }

        // ===================== KOSAKATA =====================

        /// <summary>
        /// Mengirim daftar kata dari Inspector kedua script tim ke penghasil data.
        /// </summary>
        public void SendVocabulary()
        {
            _nextSendTime = Time.unscaledTime + resendIntervalSeconds;
            if (_sender == null) return;

            VocabEntry[] entries = BangunKosakata();
            string signature = BuatTandaTangan(entries);
            if (signature != _signature)
            {
                // Isi Inspector berubah (atau pertama kali): naikkan revisi
                _signature = signature;
                revisiLokal++;
                kosakataSinkron = false;
            }

            var packet = new VocabPacket { rev = revisiLokal, entries = entries };
            byte[] data = Encoding.UTF8.GetBytes(JsonUtility.ToJson(packet));
            try
            {
                _sender.Send(data, data.Length, generatorHost, generatorVocabPort);
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[PenyambungSuaraGame] Gagal mengirim kosakata: {ex.Message}", this);
            }
        }

        private VocabEntry[] BangunKosakata()
        {
            var list = new List<VocabEntry>();
            if (suaraCrane != null)
            {
                // Urutan harus sama dengan enum ManajemenSuaraCrane.Perintah
                string[][] semua = { suaraCrane.kataMulai, suaraCrane.kataKiri, suaraCrane.kataKanan, suaraCrane.kataUlang };
                for (int i = 0; i < semua.Length; i++)
                {
                    list.Add(new VocabEntry { token = PrefixCrane + (i + 1), aliases = Rapikan(semua[i]) });
                }
            }

            if (suaraPeriksa != null)
            {
                list.Add(new VocabEntry { token = TokenPeriksa, aliases = Rapikan(suaraPeriksa.kataPeriksa) });
            }

            return list.ToArray();
        }

        private static string BuatTandaTangan(VocabEntry[] entries)
        {
            var sb = new StringBuilder();
            foreach (VocabEntry e in entries)
            {
                sb.Append(e.token).Append('=').Append(string.Join("|", e.aliases)).Append(';');
            }
            return sb.ToString();
        }

        // Sama dengan normalisasi di script tim: huruf kecil, tanda baca jadi spasi
        private static string[] Rapikan(string[] daftar)
        {
            var hasil = new List<string>();
            if (daftar == null) return hasil.ToArray();

            foreach (string kata in daftar)
            {
                if (string.IsNullOrEmpty(kata)) continue;
                var sb = new StringBuilder();
                bool spasi = true;
                foreach (char c in kata.ToLowerInvariant())
                {
                    if (char.IsLetterOrDigit(c)) { sb.Append(c); spasi = false; }
                    else if (!spasi) { sb.Append(' '); spasi = true; }
                }
                string bersih = sb.ToString().Trim();
                if (bersih.Length > 0 && !hasil.Contains(bersih)) hasil.Add(bersih);
            }

            return hasil.ToArray();
        }

        private void LaporKataDitolak()
        {
            if (!kosakataSinkron || kataDitolak == _lastLoggedRejected) return;
            _lastLoggedRejected = kataDitolak;
            if (!string.IsNullOrEmpty(kataDitolak))
            {
                Debug.LogWarning(
                    $"[PenyambungSuaraGame] Kata berikut tidak bisa dikenali penghasil data dan diabaikan: {kataDitolak}. " +
                    "Ganti katanya di Inspector ManajemenSuaraCrane / ManajemenSuaraPeriksa, atau pakai mesin pengenal yang mendukung bahasa Indonesia.",
                    this);
            }
        }

        // ===================== UI =====================

        private void Catat(string teks)
        {
            keputusanTerakhir = teks;
            Debug.Log("[PenyambungSuaraGame] " + teks, this);
            if (textKeputusan != null) textKeputusan.text = teks;
        }
    }
}
