using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Events;

namespace Dreamrift.LevelEvents
{
    public enum LevelEventTriggerMode
    {
        Once,
        Repeatable
    }

    public enum LevelEventActivation
    {
        OnPlayerEnter,
        OnPlayerExit,
        ManualOnly
    }

    /// <summary>
    /// Area trigger reusable: mendeteksi Player lewat collider (Is Trigger) lalu memanggil UnityEvent.
    /// Bisa diaktifkan manual lewat Activate().
    /// </summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("Dreamrift/Level Events/Level Event Trigger")]
    public class LevelEventTrigger : MonoBehaviour
    {
        [Header("Deteksi Player")]
        [Tooltip("Tag yang menandai Player. Kosongkan untuk menerima objek apa pun yang lolos filter layer.")]
        [SerializeField] private string playerTag = "Player";
        [Tooltip("Hanya objek pada layer ini yang bisa mengaktifkan trigger.")]
        [SerializeField] private LayerMask playerLayers = ~0;
        [Tooltip("Jika collider yang masuk adalah child Player (mis. collider senjata), cek juga Rigidbody/root-nya.")]
        [SerializeField] private bool checkParentObjects = true;

        [Header("Aktivasi")]
        [Tooltip("Kapan trigger aktif: saat Player masuk, saat Player keluar, atau hanya lewat Activate() dari script/UnityEvent.")]
        [SerializeField] private LevelEventActivation activateOn = LevelEventActivation.OnPlayerEnter;
        [Tooltip("Once: hanya aktif sekali. Repeatable: bisa aktif berulang (lihat Cooldown).")]
        [SerializeField] private LevelEventTriggerMode triggerMode = LevelEventTriggerMode.Once;
        [Tooltip("Jeda minimum (detik) sebelum trigger Repeatable bisa aktif lagi.")]
        [SerializeField, Min(0f)] private float cooldown = 0f;
        [Tooltip("Jika mati, trigger tidak merespons sampai SetTriggerEnabled(true) dipanggil.")]
        [SerializeField] private bool startEnabled = true;
        [Tooltip("Referensi Player untuk Activate() manual. Jika kosong, Player dicari sekali lewat tag lalu di-cache.")]
        [SerializeField] private Transform playerOverride;

        [Header("Sequence")]
        [Tooltip("Rangkaian action yang dijalankan saat trigger aktif. Default: LevelEventSequence pada GameObject ini.")]
        [SerializeField] private LevelEventSequence sequence;
        [Tooltip("Tolak aktivasi baru selama sequence sebelumnya masih berjalan.")]
        [SerializeField] private bool blockWhileRunning = true;
        [Tooltip("Batalkan sequence yang sedang berjalan saat Player keluar area. Cleanup (kamera, kunci Player) tetap dijalankan.")]
        [SerializeField] private bool cancelSequenceOnExit;

        [Header("Events")]
        [Tooltip("Dipanggil setiap kali trigger berhasil aktif. Parameter: objek yang mengaktifkan (Player).")]
        [SerializeField] private UnityEvent<GameObject> onActivated = new UnityEvent<GameObject>();
        [Tooltip("Dipanggil saat Player masuk area (sebelum aturan Once/Cooldown dicek).")]
        [SerializeField] private UnityEvent<GameObject> onPlayerEnter = new UnityEvent<GameObject>();
        [Tooltip("Dipanggil saat Player keluar area.")]
        [SerializeField] private UnityEvent<GameObject> onPlayerExit = new UnityEvent<GameObject>();

        [Header("Debug")]
        [Tooltip("Tulis log ke Console saat trigger aktif atau ditolak.")]
        [SerializeField] private bool logEvents = true;
        [SerializeField] private Color gizmoColor = new Color(0.2f, 0.9f, 0.4f, 1f);

        private readonly Dictionary<Collider, GameObject> trackedColliders = new Dictionary<Collider, GameObject>();
        private readonly Dictionary<GameObject, int> occupants = new Dictionary<GameObject, int>();
        private readonly List<Collider> staleBuffer = new List<Collider>();
        private Collider[] ownColliders = Array.Empty<Collider>();
        private bool isTriggerEnabled;
        private bool hasFired;
        private int activationCount;
        private float lastActivationTime = float.NegativeInfinity;
        private Transform cachedPlayer;

        public event Action<LevelEventTrigger, GameObject> Activated;

        public bool IsTriggerEnabled => isTriggerEnabled;
        public bool HasFired => hasFired;
        public int ActivationCount => activationCount;
        public LevelEventTriggerMode TriggerMode => triggerMode;
        public LevelEventActivation ActivateOn => activateOn;
        public string PlayerTag => playerTag;
        public float CooldownRemaining => Mathf.Max(0f, lastActivationTime + cooldown - Time.time);
        public LevelEventSequence Sequence => sequence;
        public bool IsSequenceRunning => sequence != null && sequence.IsRunning;

        public bool IsPlayerInside => occupants.Count > 0;

        private void Reset()
        {
            if (GetComponent<Collider>() == null)
            {
                BoxCollider box = gameObject.AddComponent<BoxCollider>();
                box.size = new Vector3(4f, 3f, 4f);
                box.center = new Vector3(0f, 1.5f, 0f);
                box.isTrigger = true;
            }

            sequence = GetComponent<LevelEventSequence>();
            if (sequence == null)
                sequence = gameObject.AddComponent<LevelEventSequence>();
        }

        private void Awake()
        {
            isTriggerEnabled = startEnabled;
            if (sequence == null)
                sequence = GetComponent<LevelEventSequence>();
            EnsureTriggerColliders();
        }

        private void OnDisable()
        {
            trackedColliders.Clear();
            occupants.Clear();
        }

        private void Update()
        {
            if (trackedColliders.Count > 0)
                RemoveStaleColliders();
        }

        private void EnsureTriggerColliders()
        {
            ownColliders = GetComponents<Collider>();
            if (ownColliders.Length == 0)
            {
                Debug.LogWarning($"[LevelEventTrigger] '{name}' tidak punya Collider. Trigger hanya bisa diaktifkan manual lewat Activate().", this);
                return;
            }

            foreach (Collider col in ownColliders)
            {
                if (col.isTrigger) continue;
                col.isTrigger = true;
                Debug.LogWarning($"[LevelEventTrigger] Collider {col.GetType().Name} pada '{name}' belum Is Trigger. Diaktifkan otomatis.", this);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!TryGetPlayer(other, out GameObject player)) return;

            // Enter kedua dari collider yang sama berarti Exit-nya terlewat (mis. Player di-teleport/respawn).
            if (trackedColliders.ContainsKey(other))
                RemoveTrackedCollider(other);

            trackedColliders[other] = player;
            occupants.TryGetValue(player, out int count);
            occupants[player] = count + 1;
            if (count > 0 || !isTriggerEnabled) return;

            onPlayerEnter.Invoke(player);
            if (activateOn == LevelEventActivation.OnPlayerEnter)
                TryActivate(player, false);
        }

        private void OnTriggerExit(Collider other)
        {
            if (trackedColliders.ContainsKey(other))
                RemoveTrackedCollider(other);
        }

        private void RemoveTrackedCollider(Collider col)
        {
            GameObject player = trackedColliders[col];
            trackedColliders.Remove(col);

            if (!occupants.TryGetValue(player, out int count)) return;
            if (count > 1)
            {
                occupants[player] = count - 1;
                return;
            }

            occupants.Remove(player);
            if (!isTriggerEnabled || player == null) return;

            if (cancelSequenceOnExit && IsSequenceRunning)
            {
                if (logEvents)
                    Debug.Log($"[LevelEventTrigger] '{name}': Player keluar, sequence dibatalkan.", this);
                sequence.Stop();
            }

            onPlayerExit.Invoke(player);
            if (activateOn == LevelEventActivation.OnPlayerExit)
                TryActivate(player, false);
        }

        // Unity tidak mengirim OnTriggerExit jika collider Player dinonaktifkan/dihancurkan atau di-teleport
        // dengan CharacterController dimatikan, jadi collider yang sudah tidak overlap dibersihkan manual.
        private void RemoveStaleColliders()
        {
            staleBuffer.Clear();
            foreach (KeyValuePair<Collider, GameObject> pair in trackedColliders)
            {
                Collider col = pair.Key;
                if (col == null || !col.enabled || !col.gameObject.activeInHierarchy || !OverlapsOwnColliders(col))
                    staleBuffer.Add(col);
            }

            foreach (Collider stale in staleBuffer)
                RemoveTrackedCollider(stale);
        }

        private bool OverlapsOwnColliders(Collider other)
        {
            Bounds otherBounds = other.bounds;
            foreach (Collider own in ownColliders)
            {
                if (own != null && own.enabled && own.bounds.Intersects(otherBounds))
                    return true;
            }

            return false;
        }

        /// <summary>Aktifkan trigger secara manual dengan Player sebagai pemicu.</summary>
        public void Activate()
        {
            Transform player = ResolvePlayer();
            TryActivate(player != null ? player.gameObject : null, true);
        }

        /// <summary>Aktifkan trigger secara manual dengan pemicu tertentu.</summary>
        public void Activate(GameObject instigator)
        {
            TryActivate(instigator, true);
        }

        /// <summary>Coba aktifkan trigger. Mengembalikan false jika ditolak oleh aturan Once/Cooldown/Enabled.</summary>
        public bool TryActivate(GameObject instigator)
        {
            return TryActivate(instigator, true);
        }

        public void SetTriggerEnabled(bool value)
        {
            isTriggerEnabled = value;
        }

        public void EnableTrigger() => SetTriggerEnabled(true);

        public void DisableTrigger() => SetTriggerEnabled(false);

        /// <summary>Lupakan status "sudah aktif" dan cooldown sehingga trigger Once bisa aktif lagi.</summary>
        public void ResetTrigger()
        {
            hasFired = false;
            lastActivationTime = float.NegativeInfinity;
            if (ownColliders != null)
            {
                foreach (Collider col in ownColliders)
                {
                    if (col != null) col.enabled = true;
                }
            }
        }

        private bool TryActivate(GameObject instigator, bool manual)
        {
            string blockedReason = GetBlockedReason();
            if (blockedReason != null)
            {
                if (logEvents && manual)
                    Debug.Log($"[LevelEventTrigger] '{name}' ditolak: {blockedReason}.", this);
                return false;
            }

            hasFired = true;
            activationCount++;
            lastActivationTime = Time.time;

            // Cegah trigger berulang di frame pertama untuk mode Once (mis. BridgeCutsceneTrigger).
            if (triggerMode == LevelEventTriggerMode.Once && ownColliders != null)
            {
                foreach (Collider col in ownColliders)
                {
                    if (col != null) col.enabled = false;
                }
            }

            if (logEvents)
                Debug.Log($"[LevelEventTrigger] '{name}' aktif (#{activationCount}) oleh '{(instigator != null ? instigator.name : "manual")}'.", this);

            onActivated.Invoke(instigator);
            Activated?.Invoke(this, instigator);

            if (sequence != null)
                sequence.TryPlay(new LevelEventContext(this, instigator, ResolvePlayerFor(instigator)));

            return true;
        }

        private string GetBlockedReason()
        {
            if (!isActiveAndEnabled) return "komponen/GameObject nonaktif";
            if (!isTriggerEnabled) return "trigger sedang dinonaktifkan";
            if (blockWhileRunning && IsSequenceRunning) return "sequence sebelumnya masih berjalan";
            if (triggerMode == LevelEventTriggerMode.Once && hasFired) return "mode Once dan sudah pernah aktif";
            if (CooldownRemaining > 0f) return $"cooldown {CooldownRemaining:0.0} detik";
            return null;
        }

        private bool TryGetPlayer(Collider other, out GameObject player)
        {
            player = null;
            if (other == null) return false;

            if (IsPlayerObject(other.gameObject))
            {
                player = other.gameObject;
                return true;
            }

            if (!checkParentObjects) return false;

            Rigidbody body = other.attachedRigidbody;
            if (body != null && IsPlayerObject(body.gameObject))
            {
                player = body.gameObject;
                return true;
            }

            GameObject root = other.transform.root.gameObject;
            if (root != other.gameObject && IsPlayerObject(root))
            {
                player = root;
                return true;
            }

            return false;
        }

        private bool IsPlayerObject(GameObject candidate)
        {
            if ((playerLayers.value & (1 << candidate.layer)) == 0) return false;
            return string.IsNullOrEmpty(playerTag) || candidate.CompareTag(playerTag);
        }

        private Transform ResolvePlayerFor(GameObject instigator)
        {
            if (instigator != null && IsPlayerObject(instigator)) return instigator.transform;
            return ResolvePlayer();
        }

        private Transform ResolvePlayer()
        {
            if (playerOverride != null) return playerOverride;
            if (cachedPlayer != null) return cachedPlayer;
            if (string.IsNullOrEmpty(playerTag)) return null;

            GameObject found = GameObject.FindGameObjectWithTag(playerTag);
            cachedPlayer = found != null ? found.transform : null;
            return cachedPlayer;
        }

        private Color GetStateColor()
        {
            if (!Application.isPlaying) return gizmoColor;
            if (!isTriggerEnabled) return Color.gray;
            if (IsSequenceRunning) return Color.yellow;
            if (triggerMode == LevelEventTriggerMode.Once && hasFired) return new Color(0.9f, 0.3f, 0.3f, 1f);
            if (CooldownRemaining > 0f) return new Color(1f, 0.6f, 0.1f, 1f);
            return gizmoColor;
        }

        private void OnDrawGizmos()
        {
            Color color = GetStateColor();
            foreach (Collider col in GetComponents<Collider>())
                DrawColliderGizmo(col, color);

#if UNITY_EDITOR
            GUIStyle style = new GUIStyle(UnityEditor.EditorStyles.boldLabel) { normal = { textColor = color } };
            UnityEditor.Handles.Label(transform.position + Vector3.up * 0.5f, name, style);
#endif
        }

        private static void DrawColliderGizmo(Collider col, Color color)
        {
            if (col == null || !col.enabled) return;

            Color fill = new Color(color.r, color.g, color.b, 0.12f);
            Matrix4x4 previous = Gizmos.matrix;

            switch (col)
            {
                case BoxCollider box:
                    Gizmos.matrix = col.transform.localToWorldMatrix;
                    Gizmos.color = fill;
                    Gizmos.DrawCube(box.center, box.size);
                    Gizmos.color = color;
                    Gizmos.DrawWireCube(box.center, box.size);
                    break;

                case SphereCollider sphere:
                    Vector3 scale = col.transform.lossyScale;
                    float radius = sphere.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.y), Mathf.Abs(scale.z));
                    Vector3 center = col.transform.TransformPoint(sphere.center);
                    Gizmos.color = fill;
                    Gizmos.DrawSphere(center, radius);
                    Gizmos.color = color;
                    Gizmos.DrawWireSphere(center, radius);
                    break;

                default:
                    Bounds bounds = col.bounds;
                    Gizmos.color = fill;
                    Gizmos.DrawCube(bounds.center, bounds.size);
                    Gizmos.color = color;
                    Gizmos.DrawWireCube(bounds.center, bounds.size);
                    break;
            }

            Gizmos.matrix = previous;
        }
    }
}
