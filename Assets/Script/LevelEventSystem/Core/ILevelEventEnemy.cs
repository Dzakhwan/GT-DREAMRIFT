using UnityEngine;

namespace Dreamrift.LevelEvents
{
    /// <summary>
    /// Implementasikan pada komponen AI musuh baru agar bisa dikontrol oleh action Enemy/Control.
    /// EnemyAIController yang sudah ada didukung otomatis lewat adapter internal.
    /// </summary>
    public interface ILevelEventEnemy
    {
        bool IsAlive { get; }

        /// <summary>Tahan musuh di tempat; selama ditahan musuh tidak mendeteksi/mengejar Player.</summary>
        void HoldForEvent(bool hold);

        /// <summary>Paksa musuh mengejar target selama forcedDuration detik (PositiveInfinity = selamanya).</summary>
        void ForceChase(Transform target, float forcedDuration);
    }
}
