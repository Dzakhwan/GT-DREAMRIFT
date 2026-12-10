using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Dreamrift.LevelEvents
{
    public enum LevelEventEnemyCommand
    {
        HoldInPlace,
        StartChase,
        Release
    }

    /// <summary>Menghubungkan EnemyAIController yang sudah ada ke ILevelEventEnemy tanpa mengubah prefab.</summary>
    internal sealed class EnemyAIControllerAdapter : ILevelEventEnemy
    {
        private readonly EnemyAIController controller;

        public EnemyAIControllerAdapter(EnemyAIController controller)
        {
            this.controller = controller;
        }

        public bool IsAlive => controller != null && controller.CurrentState != EnemyAIController.EnemyState.Dead;

        public void HoldForEvent(bool hold)
        {
            if (controller != null) controller.HoldForEvent(hold);
        }

        public void ForceChase(Transform target, float forcedDuration)
        {
            if (controller != null) controller.ForceChase(target, forcedDuration);
        }
    }

    [Serializable]
    [LevelEventActionMenu("Enemy/Control")]
    public class EnemyControlAction : LevelEventAction
    {
        public const string HoldCleanupKey = "LevelEvent.EnemyHold";

        [Tooltip("HoldInPlace: musuh diam (mis. saat mengaum). StartChase: musuh mengejar target. Release: lepas Hold, kembali ke AI normal.")]
        [SerializeField] private LevelEventEnemyCommand command = LevelEventEnemyCommand.StartChase;
        [Tooltip("Musuh yang dikontrol. Default: objek terakhir yang di-spawn. Pilih SpawnedById untuk semua musuh dengan Spawn ID tertentu.")]
        [SerializeField] private LevelEventTarget enemies = new LevelEventTarget(LevelEventTargetSource.LastSpawned);
        [Tooltip("Target yang dikejar. Default: Player.")]
        [SerializeField] private LevelEventTarget chaseTarget = new LevelEventTarget(LevelEventTargetSource.Player);
        [Tooltip("Lama (detik) musuh dipaksa terus mengejar walau Player jauh. Setelah itu kembali ke aturan radius deteksi biasa.")]
        [SerializeField, Min(0f)] private float forcedChaseDuration = 15f;
        [Tooltip("Musuh tidak pernah berhenti mengejar.")]
        [SerializeField] private bool chaseForever;

        private readonly List<GameObject> resolved = new List<GameObject>();

        public LevelEventEnemyCommand Command
        {
            get => command;
            set => command = value;
        }

        public LevelEventTarget Enemies => enemies;

        public float ForcedChaseDuration
        {
            get => forcedChaseDuration;
            set => forcedChaseDuration = Mathf.Max(0f, value);
        }

        public override IEnumerator Execute(LevelEventContext context)
        {
            enemies.ResolveAll(context, resolved);
            if (resolved.Count == 0)
            {
                context.Warn(this, $"Musuh '{enemies.Describe()}' tidak ditemukan (belum di-spawn?).");
                yield break;
            }

            Transform target = null;
            if (command == LevelEventEnemyCommand.StartChase)
            {
                target = chaseTarget.ResolveTransform(context);
                if (target == null)
                    context.Warn(this, $"Target kejar '{chaseTarget.Describe()}' tidak ditemukan; musuh memakai pencarian Player bawaannya.");
            }

            float duration = chaseForever ? float.PositiveInfinity : forcedChaseDuration;
            int controlled = 0;

            foreach (GameObject enemyObject in resolved)
            {
                if (!TryGetEnemy(enemyObject, out ILevelEventEnemy enemy))
                {
                    context.Warn(this, $"'{enemyObject.name}' tidak punya AI musuh yang dikenali (EnemyAIController atau ILevelEventEnemy).");
                    continue;
                }

                if (!enemy.IsAlive) continue;

                switch (command)
                {
                    case LevelEventEnemyCommand.HoldInPlace:
                        enemy.HoldForEvent(true);
                        context.AddCleanup(HoldCleanupKey, () =>
                        {
                            if (enemy.IsAlive) enemy.HoldForEvent(false);
                        });
                        break;
                    case LevelEventEnemyCommand.StartChase:
                        enemy.ForceChase(target, duration);
                        break;
                    case LevelEventEnemyCommand.Release:
                        enemy.HoldForEvent(false);
                        break;
                }

                controlled++;
            }

            context.Log(this, $"{command} diterapkan ke {controlled} musuh.");
        }

        public static bool TryGetEnemy(GameObject enemyObject, out ILevelEventEnemy enemy)
        {
            enemy = null;
            if (enemyObject == null) return false;

            enemy = enemyObject.GetComponentInChildren<ILevelEventEnemy>();
            if (enemy != null) return true;

            EnemyAIController controller = enemyObject.GetComponentInChildren<EnemyAIController>();
            if (controller == null) return false;

            enemy = new EnemyAIControllerAdapter(controller);
            return true;
        }

        public override void Validate(List<string> warnings)
        {
            if (enemies.IsNone || enemies.IsMisconfigured) warnings.Add("Target musuh belum diisi.");
            if (command == LevelEventEnemyCommand.StartChase && chaseTarget.IsMisconfigured) warnings.Add("Chase Target belum lengkap.");
        }

        public override string GetSummary()
        {
            string suffix = command == LevelEventEnemyCommand.StartChase
                ? $" → {chaseTarget.Describe()} ({(chaseForever ? "selamanya" : $"{forcedChaseDuration:0.#}s")})"
                : string.Empty;
            return $"{command} {enemies.Describe()}{suffix}";
        }
    }
}
