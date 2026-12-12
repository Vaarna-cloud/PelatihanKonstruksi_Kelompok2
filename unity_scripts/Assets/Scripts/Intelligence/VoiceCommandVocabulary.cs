using System;
using System.Collections.Generic;
using System.Net.Sockets;
using System.Text;
using UnityEngine;

namespace Kelompok2.Intelligence
{
    /// <summary>
    /// Kosakata perintah suara yang bisa diatur manual dari Inspector.
    /// Contoh: kosongkan "Lower Words" lalu isi "left" -> mengucapkan "left" akan membuat objek TURUN.
    /// Daftar kata dikirim berkala ke lapis penghasil data (UDP, default port 5056) sehingga
    /// kata yang dikenali selalu mengikuti isi Inspector, termasuk saat diubah ketika Play.
    /// </summary>
    public class VoiceCommandVocabulary : MonoBehaviour
    {
        [Header("Kata Suara per Perintah (bahasa Inggris, huruf a-z)")]
        [Tooltip("Kata yang membuat objek NAIK (RaiseMaterial / CMD_1).")]
        [SerializeField] private string[] raiseWords = { "up", "lift", "hoist" };

        [Tooltip("Kata yang membuat objek TURUN (LowerMaterial / CMD_2).")]
        [SerializeField] private string[] lowerWords = { "down", "lower" };

        [Tooltip("Kata untuk BERHENTI / TAHAN (EmergencyHold / CMD_3).")]
        [SerializeField] private string[] holdWords = { "stop", "hold" };

        [Tooltip("Kata untuk BATAL (CancelAction / CMD_4).")]
        [SerializeField] private string[] cancelWords = { "cancel", "abort" };

        [Tooltip("Kata untuk KONFIRMASI perintah tertunda (ConfirmAction / CMD_5).")]
        [SerializeField] private string[] confirmWords = { "confirm", "yes" };

        [Header("Sinkronisasi ke Lapis Penghasil Data")]
        [SerializeField] private SignalReceiver signalReceiver;
        [SerializeField] private string generatorHost = "127.0.0.1";
        [SerializeField] private int generatorVocabPort = 5056;
        [Tooltip("Kirim ulang berkala supaya penghasil data yang baru dinyalakan tetap mendapat kosakata.")]
        [SerializeField] private float resendIntervalSeconds = 2f;

        [Header("Status Sinkronisasi (Read-Only)")]
        [SerializeField] private int localRevision = 1;
        [SerializeField] private int appliedRevision;
        [SerializeField] private bool isSynced;
        [SerializeField] private string rejectedWords = "";
        [SerializeField] private string validationMessage = "";

        private UdpClient _sender;
        private float _nextSendTime;
        private bool _dirty = true;
        private string _lastLoggedRejected = "";
        private int _lastLoggedSyncedRev;

        public bool IsSynced => isSynced;
        public string RejectedWords => rejectedWords;
        public string ValidationMessage => validationMessage;

        private void Awake()
        {
            if (signalReceiver == null)
            {
                signalReceiver = GetComponent<SignalReceiver>();
            }
        }

        private void OnEnable()
        {
            appliedRevision = 0;
            isSynced = false;
            rejectedWords = "";
            _lastLoggedSyncedRev = 0;
            _lastLoggedRejected = "";
            validationMessage = Validate();

            try
            {
                _sender = new UdpClient();
            }
            catch (Exception ex)
            {
                Debug.LogError($"[VoiceCommandVocabulary] Gagal membuat soket pengirim: {ex.Message}");
            }

            if (signalReceiver != null)
            {
                signalReceiver.onPacketReceived.AddListener(HandlePacketReceived);
            }

            _dirty = true;
        }

        private void OnDisable()
        {
            if (signalReceiver != null)
            {
                signalReceiver.onPacketReceived.RemoveListener(HandlePacketReceived);
            }

            if (_sender != null)
            {
                _sender.Close();
                _sender = null;
            }
        }

        private void OnValidate()
        {
            validationMessage = Validate();

            // Perubahan di Inspector saat Play langsung dikirim sebagai revisi baru
            if (Application.isPlaying)
            {
                localRevision++;
                isSynced = false;
                _dirty = true;
            }
        }

        private void Update()
        {
            if (_dirty || Time.unscaledTime >= _nextSendTime)
            {
                SendVocabulary();
            }
        }

        /// <summary>
        /// Mengambil daftar kata (sudah dirapikan) untuk satu perintah.
        /// </summary>
        public string[] GetWords(ConstructionIntent intent)
        {
            return Normalize(GetRawWords(intent)).ToArray();
        }

        /// <summary>
        /// Mengganti daftar kata satu perintah dari skrip lain (mis. menu pengaturan dalam game).
        /// </summary>
        public void SetWords(ConstructionIntent intent, string[] words)
        {
            switch (intent)
            {
                case ConstructionIntent.RaiseMaterial: raiseWords = words; break;
                case ConstructionIntent.LowerMaterial: lowerWords = words; break;
                case ConstructionIntent.EmergencyHold: holdWords = words; break;
                case ConstructionIntent.CancelAction: cancelWords = words; break;
                case ConstructionIntent.ConfirmAction: confirmWords = words; break;
                default: return;
            }

            validationMessage = Validate();
            localRevision++;
            isSynced = false;
            _dirty = true;
        }

        /// <summary>
        /// Mengirim kosakata saat ini ke lapis penghasil data.
        /// </summary>
        public void SendVocabulary()
        {
            _dirty = false;
            _nextSendTime = Time.unscaledTime + Mathf.Max(0.5f, resendIntervalSeconds);

            if (_sender == null)
            {
                return;
            }

            var entries = new List<VocabEntry>();
            foreach (ConstructionIntent intent in AllCommandIntents)
            {
                entries.Add(new VocabEntry
                {
                    token = TokenFor(intent),
                    aliases = Normalize(GetRawWords(intent)).ToArray()
                });
            }

            var packet = new VocabPacket { rev = localRevision, entries = entries.ToArray() };
            byte[] data = Encoding.UTF8.GetBytes(JsonUtility.ToJson(packet));

            try
            {
                _sender.Send(data, data.Length, generatorHost, generatorVocabPort);
            }
            catch (Exception ex)
            {
                // Penghasil data belum menyala: abaikan, akan dicoba lagi pada pengiriman berikutnya
                Debug.LogWarning($"[VoiceCommandVocabulary] Gagal mengirim kosakata: {ex.Message}");
            }
        }

        private void HandlePacketReceived(SignalPacket packet)
        {
            appliedRevision = packet.vocab_rev;
            rejectedWords = packet.vocab_rejected ?? "";
            isSynced = appliedRevision == localRevision;

            if (isSynced && appliedRevision != _lastLoggedSyncedRev)
            {
                _lastLoggedSyncedRev = appliedRevision;
                Debug.Log($"[VoiceCommandVocabulary] Kosakata revisi {appliedRevision} aktif di penghasil data.");
            }

            if (isSynced && rejectedWords != _lastLoggedRejected)
            {
                _lastLoggedRejected = rejectedWords;
                if (!string.IsNullOrEmpty(rejectedWords))
                {
                    Debug.LogWarning(
                        $"[VoiceCommandVocabulary] Kata berikut tidak bisa dikenali dan diabaikan: {rejectedWords}. " +
                        "Gunakan kata bahasa Inggris umum (huruf a-z).");
                }
            }
        }

        private static readonly ConstructionIntent[] AllCommandIntents =
        {
            ConstructionIntent.RaiseMaterial,
            ConstructionIntent.LowerMaterial,
            ConstructionIntent.EmergencyHold,
            ConstructionIntent.CancelAction,
            ConstructionIntent.ConfirmAction
        };

        /// <summary>
        /// Token netral harus sama dengan pemetaan di VoiceDecisionEngine (CMD_1..CMD_5).
        /// </summary>
        private static string TokenFor(ConstructionIntent intent)
        {
            return $"CMD_{(int)intent}";
        }

        private string[] GetRawWords(ConstructionIntent intent)
        {
            switch (intent)
            {
                case ConstructionIntent.RaiseMaterial: return raiseWords;
                case ConstructionIntent.LowerMaterial: return lowerWords;
                case ConstructionIntent.EmergencyHold: return holdWords;
                case ConstructionIntent.CancelAction: return cancelWords;
                case ConstructionIntent.ConfirmAction: return confirmWords;
                default: return Array.Empty<string>();
            }
        }

        private static List<string> Normalize(string[] words)
        {
            var result = new List<string>();
            if (words == null)
            {
                return result;
            }

            foreach (string w in words)
            {
                if (string.IsNullOrWhiteSpace(w))
                {
                    continue;
                }

                string cleaned = string.Join(" ",
                    w.Trim().ToLowerInvariant().Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
                if (!result.Contains(cleaned))
                {
                    result.Add(cleaned);
                }
            }

            return result;
        }

        private string Validate()
        {
            var owner = new Dictionary<string, ConstructionIntent>();
            var problems = new List<string>();

            foreach (ConstructionIntent intent in AllCommandIntents)
            {
                List<string> words = Normalize(GetRawWords(intent));
                if (words.Count == 0)
                {
                    problems.Add($"{intent} belum punya kata (hanya bisa lewat tombol 1-5).");
                }

                foreach (string w in words)
                {
                    if (owner.TryGetValue(w, out ConstructionIntent other) && other != intent)
                    {
                        problems.Add($"Kata '{w}' dipakai di {other} dan {intent}; yang dipakai {other}.");
                    }
                    else
                    {
                        owner[w] = intent;
                    }
                }
            }

            return problems.Count == 0 ? "OK" : string.Join(" | ", problems);
        }
    }
}
