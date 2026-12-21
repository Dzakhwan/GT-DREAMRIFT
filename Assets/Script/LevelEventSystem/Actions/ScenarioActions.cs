using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Dreamrift.LevelEvents
{
    public enum LevelEventWeaponCommand
    {
        Give,
        Take
    }

    /// <summary>Memberi atau mengambil senjata Player lewat PlayerWeaponGate di scene.</summary>
    [Serializable]
    [LevelEventActionMenu("Player/Weapon")]
    public class PlayerWeaponAction : LevelEventAction
    {
        [SerializeField] private LevelEventWeaponCommand command = LevelEventWeaponCommand.Give;
        [Tooltip("PlayerWeaponGate di scene. Kosongkan untuk mencari otomatis.")]
        [SerializeField] private PlayerWeaponGate gate;

        public override IEnumerator Execute(LevelEventContext context)
        {
            PlayerWeaponGate target = gate != null ? gate : PlayerWeaponGate.Find();
            if (target == null)
            {
                context.Warn(this, "Tidak ada PlayerWeaponGate di scene.");
                yield break;
            }

            if (command == LevelEventWeaponCommand.Give) target.GiveWeapon();
            else target.TakeWeapon();
            context.Log(this, $"Senjata: {command}.");
        }

        public override string GetSummary() => $"{command} ({(gate != null ? gate.name : "otomatis")})";
    }

    /// <summary>Ubah kecepatan NavMeshAgent musuh, mis. supaya slime pengejar lebih cepat dari Player yang berjalan.</summary>
    [Serializable]
    [LevelEventActionMenu("Enemy/Set Speed")]
    public class EnemySpeedAction : LevelEventAction
    {
        [SerializeField] private LevelEventTarget enemies = new LevelEventTarget(LevelEventTargetSource.Explicit);
        [Tooltip("Ikutkan semua musuh di dalam target (mis. objek grup berisi beberapa slime).")]
        [SerializeField] private bool includeChildren = true;
        [Tooltip("Kecepatan (m/s). Player berjalan 5.3 m/s dan sprint 20 m/s.")]
        [SerializeField, Min(0f)] private float speed = 9f;
        [SerializeField, Min(0f)] private float acceleration = 24f;

        private readonly List<GameObject> resolved = new List<GameObject>();

        public override IEnumerator Execute(LevelEventContext context)
        {
            enemies.ResolveAll(context, resolved);
            int count = 0;
            foreach (GameObject enemy in resolved)
            {
                NavMeshAgent[] agents = includeChildren
                    ? enemy.GetComponentsInChildren<NavMeshAgent>(true)
                    : enemy.GetComponents<NavMeshAgent>();
                foreach (NavMeshAgent agent in agents)
                {
                    agent.speed = speed;
                    agent.acceleration = acceleration;
                    count++;
                }
            }

            if (count == 0) context.Warn(this, $"Tidak ada NavMeshAgent pada '{enemies.Describe()}'.");
            else context.Log(this, $"Kecepatan {speed} m/s diterapkan ke {count} musuh.");
            yield break;
        }

        public override void Validate(List<string> warnings)
        {
            if (enemies.IsNone || enemies.IsMisconfigured) warnings.Add("Target musuh belum diisi.");
        }

        public override string GetSummary() => $"{enemies.Describe()} → {speed:0.#} m/s";
    }

    /// <summary>Tunggu sampai semua musuh target kalah (mati, hancur, atau nonaktif), lalu lanjut ke langkah berikutnya.</summary>
    [Serializable]
    [LevelEventActionMenu("Enemy/Wait Until Defeated")]
    public class WaitForEnemiesDefeatedAction : LevelEventAction
    {
        [SerializeField] private LevelEventTarget enemies = new LevelEventTarget(LevelEventTargetSource.Explicit);
        [Tooltip("Ikutkan semua musuh di dalam target (mis. objek grup berisi beberapa slime).")]
        [SerializeField] private bool includeChildren = true;
        [Tooltip("Batas waktu (detik). 0 = tunggu tanpa batas.")]
        [SerializeField, Min(0f)] private float timeout;

        private readonly List<GameObject> resolved = new List<GameObject>();

        public override IEnumerator Execute(LevelEventContext context)
        {
            enemies.ResolveAll(context, resolved);
            var watched = new List<EnemyAIController>();
            foreach (GameObject enemy in resolved)
            {
                if (includeChildren) watched.AddRange(enemy.GetComponentsInChildren<EnemyAIController>(true));
                else if (enemy.TryGetComponent(out EnemyAIController controller)) watched.Add(controller);
            }

            if (watched.Count == 0)
            {
                context.Warn(this, $"Tidak ada musuh pada '{enemies.Describe()}'.");
                yield break;
            }

            float elapsed = 0f;
            while (true)
            {
                int alive = 0;
                foreach (EnemyAIController controller in watched)
                {
                    if (controller != null && controller.gameObject.activeInHierarchy && controller.CurrentState != EnemyAIController.EnemyState.Dead)
                        alive++;
                }

                if (alive == 0) break;
                if (timeout > 0f && elapsed >= timeout)
                {
                    context.Warn(this, $"Batas waktu {timeout:0.#}s habis, {alive} musuh masih hidup.");
                    yield break;
                }

                elapsed += context.DeltaTime;
                yield return null;
            }

            context.Log(this, $"{watched.Count} musuh sudah kalah.");
        }

        public override void Validate(List<string> warnings)
        {
            if (enemies.IsNone || enemies.IsMisconfigured) warnings.Add("Target musuh belum diisi.");
        }

        public override string GetSummary() => $"{enemies.Describe()}{(timeout > 0f ? $" (maks {timeout:0.#}s)" : string.Empty)}";
    }
}
