using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Dreamrift.LevelEvents
{
    /// <summary>
    /// Data bersama selama satu kali eksekusi sequence: Player, pemicu, objek hasil spawn, dan cleanup.
    /// </summary>
    public sealed class LevelEventContext
    {
        private struct CleanupEntry
        {
            public object Key;
            public Action Callback;
        }

        private static readonly IReadOnlyList<GameObject> EmptyList = Array.Empty<GameObject>();

        private readonly Dictionary<string, List<GameObject>> spawnedById = new Dictionary<string, List<GameObject>>(StringComparer.Ordinal);
        private readonly List<GameObject> allSpawned = new List<GameObject>();
        private readonly List<CleanupEntry> cleanups = new List<CleanupEntry>();
        private readonly Dictionary<object, object> data = new Dictionary<object, object>();

        public LevelEventContext(LevelEventTrigger trigger, GameObject instigator, Transform player)
        {
            Trigger = trigger;
            Instigator = instigator;
            Player = player;
        }

        public LevelEventSequence Sequence { get; internal set; }
        public LevelEventTrigger Trigger { get; }
        public GameObject Instigator { get; }
        public Transform Player { get; set; }
        public GameObject LastSpawned { get; private set; }
        public bool UseUnscaledTime { get; internal set; }
        public IReadOnlyList<GameObject> AllSpawned => allSpawned;

        public float Time => UseUnscaledTime ? UnityEngine.Time.unscaledTime : UnityEngine.Time.time;
        public float DeltaTime => UseUnscaledTime ? UnityEngine.Time.unscaledDeltaTime : UnityEngine.Time.deltaTime;

        /// <summary>Transform asal event: trigger jika ada, jika tidak GameObject sequence.</summary>
        public Transform Origin
        {
            get
            {
                if (Trigger != null) return Trigger.transform;
                return Sequence != null ? Sequence.transform : null;
            }
        }

        public void RegisterSpawned(string spawnId, GameObject spawned)
        {
            if (spawned == null) return;

            LastSpawned = spawned;
            allSpawned.Add(spawned);

            if (string.IsNullOrEmpty(spawnId)) return;
            if (!spawnedById.TryGetValue(spawnId, out List<GameObject> list))
            {
                list = new List<GameObject>();
                spawnedById.Add(spawnId, list);
            }

            list.Add(spawned);
        }

        public IReadOnlyList<GameObject> GetSpawned(string spawnId)
        {
            if (string.IsNullOrEmpty(spawnId)) return EmptyList;
            return spawnedById.TryGetValue(spawnId, out List<GameObject> list) ? list : EmptyList;
        }

        /// <summary>Data bersama antar-action dalam satu eksekusi (mis. sesi kamera). Dibuat jika belum ada.</summary>
        public T GetOrCreateData<T>(object key) where T : class, new()
        {
            if (data.TryGetValue(key, out object existing) && existing is T typed) return typed;

            var created = new T();
            data[key] = created;
            return created;
        }

        public bool TryGetData<T>(object key, out T value) where T : class
        {
            if (data.TryGetValue(key, out object existing) && existing is T typed)
            {
                value = typed;
                return true;
            }

            value = null;
            return false;
        }

        /// <summary>Tunggu sejumlah detik mengikuti mode waktu sequence (scaled/unscaled).</summary>
        public IEnumerator Wait(float seconds)
        {
            if (seconds <= 0f) yield break;

            float end = Time + seconds;
            while (Time < end)
                yield return null;
        }

        /// <summary>
        /// Daftarkan aksi pemulihan (mis. kembalikan kamera, buka kunci Player). Dijalankan otomatis saat sequence
        /// selesai/dibatalkan, atau lebih awal lewat RunCleanups(key).
        /// </summary>
        public void AddCleanup(object key, Action callback)
        {
            if (callback == null) return;
            cleanups.Add(new CleanupEntry { Key = key, Callback = callback });
        }

        public bool HasCleanup(object key)
        {
            foreach (CleanupEntry entry in cleanups)
            {
                if (Equals(entry.Key, key)) return true;
            }

            return false;
        }

        /// <summary>Jalankan (LIFO) dan hapus semua cleanup dengan key ini. Mengembalikan jumlah yang dijalankan.</summary>
        public int RunCleanups(object key)
        {
            int count = 0;
            for (int i = cleanups.Count - 1; i >= 0; i--)
            {
                if (!Equals(cleanups[i].Key, key)) continue;

                Action callback = cleanups[i].Callback;
                cleanups.RemoveAt(i);
                InvokeSafe(callback);
                count++;
            }

            return count;
        }

        public void RemoveCleanups(object key)
        {
            cleanups.RemoveAll(entry => Equals(entry.Key, key));
        }

        internal void RunAllCleanups()
        {
            while (cleanups.Count > 0)
            {
                int last = cleanups.Count - 1;
                Action callback = cleanups[last].Callback;
                cleanups.RemoveAt(last);
                InvokeSafe(callback);
            }
        }

        public void Log(LevelEventAction action, string message)
        {
            if (Sequence != null)
                Sequence.LogInfo(action, message);
            else
                Debug.Log($"[LevelEvent] {message}");
        }

        public void Warn(LevelEventAction action, string message)
        {
            if (Sequence != null)
                Sequence.LogWarning(action, message);
            else
                Debug.LogWarning($"[LevelEvent] {message}");
        }

        private void InvokeSafe(Action callback)
        {
            try
            {
                callback();
            }
            catch (Exception exception)
            {
                Debug.LogException(exception, Sequence);
            }
        }
    }
}
