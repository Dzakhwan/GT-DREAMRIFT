using System;
using System.Collections.Generic;
using UnityEngine;

namespace Dreamrift.LevelEvents
{
    public enum LevelEventTargetSource
    {
        None,
        Explicit,
        Player,
        Instigator,
        Trigger,
        LastSpawned,
        SpawnedById
    }

    /// <summary>
    /// Target yang dipilih designer: objek tertentu, atau referensi dari context (Player, objek hasil spawn, dsb.)
    /// sehingga action berikutnya tidak perlu dihubungkan ulang secara manual.
    /// </summary>
    [Serializable]
    public class LevelEventTarget
    {
        [SerializeField] private LevelEventTargetSource source;
        [SerializeField] private GameObject explicitObject;
        [SerializeField] private string spawnId;

        public LevelEventTarget() { }

        public LevelEventTarget(LevelEventTargetSource source)
        {
            this.source = source;
        }

        public LevelEventTarget(GameObject explicitObject)
        {
            source = LevelEventTargetSource.Explicit;
            this.explicitObject = explicitObject;
        }

        public LevelEventTargetSource Source
        {
            get => source;
            set => source = value;
        }

        public GameObject ExplicitObject
        {
            get => explicitObject;
            set => explicitObject = value;
        }

        public string SpawnId
        {
            get => spawnId;
            set => spawnId = value;
        }

        public bool IsNone => source == LevelEventTargetSource.None;

        /// <summary>True jika sumbernya Explicit/SpawnedById tetapi isiannya kosong.</summary>
        public bool IsMisconfigured =>
            (source == LevelEventTargetSource.Explicit && explicitObject == null) ||
            (source == LevelEventTargetSource.SpawnedById && string.IsNullOrEmpty(spawnId));

        public GameObject Resolve(LevelEventContext context)
        {
            switch (source)
            {
                case LevelEventTargetSource.Explicit:
                    return explicitObject;
                case LevelEventTargetSource.Player:
                    return context?.Player != null ? context.Player.gameObject : null;
                case LevelEventTargetSource.Instigator:
                    return context?.Instigator;
                case LevelEventTargetSource.Trigger:
                    return context?.Origin != null ? context.Origin.gameObject : null;
                case LevelEventTargetSource.LastSpawned:
                    return context?.LastSpawned;
                case LevelEventTargetSource.SpawnedById:
                    if (context == null) return null;
                    IReadOnlyList<GameObject> list = context.GetSpawned(spawnId);
                    for (int i = list.Count - 1; i >= 0; i--)
                    {
                        if (list[i] != null) return list[i];
                    }

                    return null;
                default:
                    return null;
            }
        }

        public Transform ResolveTransform(LevelEventContext context)
        {
            GameObject resolved = Resolve(context);
            return resolved != null ? resolved.transform : null;
        }

        /// <summary>Isi results dengan semua objek target (SpawnedById bisa lebih dari satu).</summary>
        public void ResolveAll(LevelEventContext context, List<GameObject> results)
        {
            results.Clear();
            if (source == LevelEventTargetSource.SpawnedById && context != null)
            {
                foreach (GameObject spawned in context.GetSpawned(spawnId))
                {
                    if (spawned != null) results.Add(spawned);
                }

                return;
            }

            GameObject single = Resolve(context);
            if (single != null) results.Add(single);
        }

        public string Describe()
        {
            switch (source)
            {
                case LevelEventTargetSource.None: return "(tidak ada)";
                case LevelEventTargetSource.Explicit: return explicitObject != null ? explicitObject.name : "(kosong)";
                case LevelEventTargetSource.SpawnedById: return $"Spawn '{spawnId}'";
                default: return source.ToString();
            }
        }
    }
}
