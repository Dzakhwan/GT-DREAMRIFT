using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Dreamrift.LevelEvents
{
    public enum LevelEventSpawnRotation
    {
        SpawnPoint,
        Prefab,
        FacePlayer,
        Custom
    }

    [Serializable]
    [LevelEventActionMenu("Spawn/Prefab")]
    public class SpawnPrefabAction : LevelEventAction
    {
        [Tooltip("Prefab yang dimunculkan (mis. monster, efek, item).")]
        [SerializeField] private GameObject prefab;
        [Tooltip("Titik spawn. Kosongkan untuk memakai posisi trigger.")]
        [SerializeField] private Transform spawnPoint;
        [Tooltip("Geser posisi spawn (relatif terhadap rotasi Spawn Point).")]
        [SerializeField] private Vector3 positionOffset;
        [Tooltip("Arah hadap hasil spawn.")]
        [SerializeField] private LevelEventSpawnRotation rotation = LevelEventSpawnRotation.SpawnPoint;
        [Tooltip("Rotasi (derajat) jika Rotation = Custom.")]
        [SerializeField] private Vector3 customEulerAngles;
        [Tooltip("Parent hasil spawn. Kosong = root scene.")]
        [SerializeField] private Transform parent;

        [Header("Jumlah")]
        [SerializeField, Min(1)] private int count = 1;
        [Tooltip("Sebar posisi secara acak dalam radius ini (meter) jika Count lebih dari 1.")]
        [SerializeField, Min(0f)] private float spreadRadius = 2f;

        [Header("NavMesh")]
        [Tooltip("Tempelkan posisi ke NavMesh terdekat. Penting untuk musuh dengan NavMeshAgent.")]
        [SerializeField] private bool snapToNavMesh = true;
        [SerializeField, Min(0.1f)] private float navMeshSearchRadius = 3f;

        [Header("Context")]
        [Tooltip("ID untuk mereferensikan hasil spawn di langkah lain (Target: SpawnedById). Hasil spawn terakhir juga selalu tersedia sebagai LastSpawned.")]
        [SerializeField] private string spawnId = string.Empty;
        [Tooltip("Hancurkan hasil spawn jika sequence dibatalkan sebelum selesai.")]
        [SerializeField] private bool destroyIfCancelled;

        public GameObject Prefab
        {
            get => prefab;
            set => prefab = value;
        }

        public Transform SpawnPoint
        {
            get => spawnPoint;
            set => spawnPoint = value;
        }

        public string SpawnId
        {
            get => spawnId;
            set => spawnId = value;
        }

        public int Count
        {
            get => count;
            set => count = Mathf.Max(1, value);
        }

        public override IEnumerator Execute(LevelEventContext context)
        {
            if (prefab == null)
            {
                context.Warn(this, "Prefab belum diisi. Spawn dilewati.");
                yield break;
            }

            Transform origin = spawnPoint != null ? spawnPoint : context.Origin;
            if (origin == null)
            {
                context.Warn(this, "Spawn Point kosong dan tidak ada trigger sebagai posisi cadangan. Spawn dilewati.");
                yield break;
            }

            if (spawnPoint == null)
                context.Warn(this, "Spawn Point kosong; memakai posisi trigger.");

            bool missingNavMesh = false;
            LevelEventSequence sequence = context.Sequence;

            for (int i = 0; i < count; i++)
            {
                Vector3 position = origin.position + origin.rotation * positionOffset;
                if (count > 1 && spreadRadius > 0f)
                {
                    Vector2 circle = UnityEngine.Random.insideUnitCircle * spreadRadius;
                    position += new Vector3(circle.x, 0f, circle.y);
                }

                if (snapToNavMesh)
                {
                    if (NavMesh.SamplePosition(position, out NavMeshHit hit, navMeshSearchRadius, NavMesh.AllAreas))
                        position = hit.position;
                    else
                        missingNavMesh = true;
                }

                GameObject instance = UnityEngine.Object.Instantiate(prefab, position, GetRotation(origin, position, context), parent);
                context.RegisterSpawned(spawnId, instance);

                if (destroyIfCancelled)
                {
                    context.AddCleanup(this, () =>
                    {
                        if (instance != null && (sequence == null || sequence.State != LevelEventState.Completed))
                            UnityEngine.Object.Destroy(instance);
                    });
                }
            }

            if (missingNavMesh)
                context.Warn(this, $"Tidak ada NavMesh dalam radius {navMeshSearchRadius} m dari titik spawn. Musuh dengan NavMeshAgent mungkin tidak bisa bergerak.");

            context.Log(this, $"{count}x '{prefab.name}' muncul di '{origin.name}'.");
        }

        private Quaternion GetRotation(Transform origin, Vector3 position, LevelEventContext context)
        {
            switch (rotation)
            {
                case LevelEventSpawnRotation.Prefab:
                    return prefab.transform.rotation;
                case LevelEventSpawnRotation.Custom:
                    return Quaternion.Euler(customEulerAngles);
                case LevelEventSpawnRotation.FacePlayer:
                    if (context.Player != null)
                    {
                        Vector3 direction = context.Player.position - position;
                        direction.y = 0f;
                        if (direction.sqrMagnitude > 0.001f) return Quaternion.LookRotation(direction);
                    }

                    return origin.rotation;
                default:
                    return origin.rotation;
            }
        }

        public override void Validate(List<string> warnings)
        {
            if (prefab == null) warnings.Add("Prefab belum diisi.");
            if (spawnPoint == null) warnings.Add("Spawn Point kosong: akan memakai posisi trigger.");
        }

        public override string GetSummary()
        {
            string amount = count > 1 ? $"{count}x " : string.Empty;
            string id = string.IsNullOrEmpty(spawnId) ? string.Empty : $" [id: {spawnId}]";
            return $"{amount}{NameOf(prefab)} @ {(spawnPoint != null ? spawnPoint.name : "trigger")}{id}";
        }

        public override void DrawGizmos(Transform owner)
        {
            if (spawnPoint == null) return;

            DrawGizmoLine(owner, spawnPoint, new Color(1f, 0.35f, 0.35f));
            Gizmos.color = new Color(1f, 0.35f, 0.35f, 0.5f);
            Gizmos.DrawRay(spawnPoint.position, spawnPoint.forward * 1.5f);
            if (count > 1 && spreadRadius > 0f)
                Gizmos.DrawWireSphere(spawnPoint.position, spreadRadius);
        }
    }

    [Serializable]
    [LevelEventActionMenu("Spawn/Destroy")]
    public class DestroyObjectAction : LevelEventAction
    {
        [Tooltip("Objek yang dihapus. Default: objek terakhir yang di-spawn.")]
        [SerializeField] private LevelEventTarget target = new LevelEventTarget(LevelEventTargetSource.LastSpawned);
        [Tooltip("Jeda (detik) sebelum objek dihapus. Langkah berikutnya tidak menunggu jeda ini.")]
        [SerializeField, Min(0f)] private float destroyDelay;
        [Tooltip("Nonaktifkan saja (SetActive false), tidak dihancurkan. Cocok untuk objek scene yang dipakai lagi.")]
        [SerializeField] private bool deactivateOnly;

        private readonly List<GameObject> resolved = new List<GameObject>();

        public override IEnumerator Execute(LevelEventContext context)
        {
            target.ResolveAll(context, resolved);
            if (resolved.Count == 0)
            {
                context.Warn(this, $"Target '{target.Describe()}' tidak ditemukan.");
                yield break;
            }

            foreach (GameObject obj in resolved)
            {
                if (context.Player != null && obj == context.Player.gameObject)
                {
                    context.Warn(this, "Target adalah Player; Player tidak akan dihapus.");
                    continue;
                }

                if (deactivateOnly)
                {
                    if (destroyDelay <= 0f)
                        obj.SetActive(false);
                    else if (context.Sequence != null && context.Sequence.isActiveAndEnabled)
                        context.Sequence.StartCoroutine(DeactivateLater(obj, destroyDelay));
                    else
                        obj.SetActive(false);
                }
                else
                {
                    UnityEngine.Object.Destroy(obj, destroyDelay);
                }
            }
        }

        private static IEnumerator DeactivateLater(GameObject obj, float delay)
        {
            yield return new WaitForSeconds(delay);
            if (obj != null) obj.SetActive(false);
        }

        public override void Validate(List<string> warnings)
        {
            if (target.IsNone || target.IsMisconfigured) warnings.Add("Target belum diisi.");
            if (target.Source == LevelEventTargetSource.Player) warnings.Add("Player tidak bisa dihapus.");
        }

        public override string GetSummary() => $"{(deactivateOnly ? "Deactivate" : "Destroy")} {target.Describe()}{(destroyDelay > 0f ? $" (+{destroyDelay:0.#}s)" : string.Empty)}";
    }
}
