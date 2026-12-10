using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Dreamrift.LevelEvents
{
    public enum LevelEventPlayerControlMode
    {
        Lock,
        Unlock
    }

    /// <summary>
    /// Mengunci/membuka kontrol Player selama event sinematik. Kunci selalu dibuka otomatis saat sequence
    /// selesai atau dibatalkan, walaupun langkah Unlock lupa ditambahkan.
    /// </summary>
    [Serializable]
    [LevelEventActionMenu("Player/Control")]
    public class PlayerControlAction : LevelEventAction
    {
        public const string CleanupKey = "LevelEvent.PlayerLock";

        [Tooltip("Lock: Player tidak bisa bergerak/menyerang. Unlock: kembalikan kontrol.")]
        [SerializeField] private LevelEventPlayerControlMode mode = LevelEventPlayerControlMode.Lock;
        [Tooltip("Player yang dikunci. Default: Player dari context.")]
        [SerializeField] private LevelEventTarget player = new LevelEventTarget(LevelEventTargetSource.Player);
        [Tooltip("Kunci gerakan dan kamera (move, look, jump, sprint, dash).")]
        [SerializeField] private bool lockMovement = true;
        [Tooltip("Kunci serangan (PlayerFight dan PlayerProjectileAttack).")]
        [SerializeField] private bool lockCombat = true;

        public LevelEventPlayerControlMode Mode
        {
            get => mode;
            set => mode = value;
        }

        public override IEnumerator Execute(LevelEventContext context)
        {
            if (mode == LevelEventPlayerControlMode.Unlock)
            {
                if (context.RunCleanups(CleanupKey) == 0)
                    context.Log(this, "Player tidak sedang dikunci oleh sequence ini.");
                yield break;
            }

            if (context.HasCleanup(CleanupKey))
            {
                context.Log(this, "Player sudah dikunci.");
                yield break;
            }

            GameObject target = player.Resolve(context);
            if (target == null)
            {
                context.Warn(this, $"Player '{player.Describe()}' tidak ditemukan. Lock dilewati.");
                yield break;
            }

            if (!LevelEventPlayerLock.HasLockableControls(target, lockMovement, lockCombat))
            {
                context.Warn(this, $"'{target.name}' tidak punya komponen kontrol Player yang dikenali (StarterAssetsInputs/PlayerInput/PlayerFight).");
                yield break;
            }

            // Kunci dihitung per sequence di komponen Player, jadi event yang berjalan bersamaan aman.
            LevelEventPlayerLock playerLock = LevelEventPlayerLock.GetOrAdd(target);
            var owner = new object();
            playerLock.Acquire(owner, lockMovement, lockCombat);
            context.AddCleanup(CleanupKey, () =>
            {
                if (playerLock != null) playerLock.Release(owner);
            });
        }

        public override void Validate(List<string> warnings)
        {
            if (mode == LevelEventPlayerControlMode.Lock && player.IsMisconfigured)
                warnings.Add("Target Player belum lengkap.");
            if (mode == LevelEventPlayerControlMode.Lock && !lockMovement && !lockCombat)
                warnings.Add("Tidak ada yang dikunci (Lock Movement dan Lock Combat mati).");
        }

        public override string GetSummary() => mode.ToString();
    }
}
