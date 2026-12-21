using System.Collections.Generic;
using StarterAssets;
using UnityEngine;

namespace Dreamrift.LevelEvents
{
    /// <summary>
    /// Mengatur apakah Player sudah memegang senjata di level ini.
    /// Selama belum punya senjata: model tongkat disembunyikan, PlayerFight/PlayerProjectileAttack dimatikan,
    /// dan UI serangan (tombol Attack, skill) disembunyikan. Senjata diberikan lewat langkah Player/Weapon atau GiveWeapon().
    /// </summary>
    [AddComponentMenu("Dreamrift/Level Events/Player Weapon Gate")]
    [DisallowMultipleComponent]
    public sealed class PlayerWeaponGate : MonoBehaviour
    {
        [Tooltip("Mati: Player mulai level tanpa senjata sampai diberi lewat event.")]
        [SerializeField] private bool startWithWeapon;
        [Tooltip("Player. Kosongkan untuk mencari objek ber-tag Player.")]
        [SerializeField] private GameObject player;
        [Tooltip("UI serangan yang ikut disembunyikan selama Player belum punya senjata.")]
        [SerializeField] private List<GameObject> combatUI = new List<GameObject>();
        [Tooltip("Nama socket tongkat yang dibuat PlayerFight di tangan kanan.")]
        [SerializeField] private string staffSocketName = "Staff_Socket";

        private bool hasWeapon;
        private bool pendingEnable;
        private PlayerFight fight;
        private PlayerProjectileAttack projectile;
        private StarterAssetsInputs inputs;
        private Transform staffSocket;

        public bool HasWeapon => hasWeapon;

        public static PlayerWeaponGate Find() => FindAnyObjectByType<PlayerWeaponGate>();

        private void Awake()
        {
            hasWeapon = startWithWeapon;
        }

        public void GiveWeapon()
        {
            hasWeapon = true;
            pendingEnable = true;
            if (!ResolvePlayer()) return;
            if (inputs != null)
            {
                inputs.fire = false;
                inputs.mageFire = false;
            }

            SetStaffVisible(true);
            SetUI(true);
            TryEnableCombat();
        }

        public void TakeWeapon()
        {
            hasWeapon = false;
            pendingEnable = false;
        }

        private void LateUpdate()
        {
            if (!ResolvePlayer()) return;
            if (!hasWeapon)
            {
                // Ditegakkan tiap frame: PlayerFight membuat socket tongkat di Start dan kunci event bisa memulihkan komponen.
                if (fight != null && fight.enabled) fight.enabled = false;
                if (projectile != null && projectile.enabled) projectile.enabled = false;
                SetStaffVisible(false);
                SetUI(false);
                return;
            }

            if (pendingEnable) TryEnableCombat();
        }

        private void TryEnableCombat()
        {
            // Saat event masih mengunci serangan, kunci itu memulihkan state lama ketika dilepas: tunggu sampai bebas.
            var playerLock = player.GetComponent<LevelEventPlayerLock>();
            if (playerLock != null && playerLock.IsCombatLocked) return;
            if (fight != null) fight.enabled = true;
            if (projectile != null) projectile.enabled = true;
            pendingEnable = false;
        }

        private bool ResolvePlayer()
        {
            if (player == null)
            {
                player = GameObject.FindGameObjectWithTag("Player");
                if (player == null) return false;
            }

            if (fight == null) fight = player.GetComponentInChildren<PlayerFight>(true);
            if (projectile == null) projectile = player.GetComponentInChildren<PlayerProjectileAttack>(true);
            if (inputs == null) inputs = player.GetComponentInChildren<StarterAssetsInputs>(true);
            return true;
        }

        private void SetStaffVisible(bool visible)
        {
            if (staffSocket == null) staffSocket = FindDeep(player.transform, staffSocketName);
            if (staffSocket != null && staffSocket.gameObject.activeSelf != visible) staffSocket.gameObject.SetActive(visible);
        }

        private void SetUI(bool visible)
        {
            foreach (GameObject ui in combatUI)
            {
                if (ui != null && ui.activeSelf != visible) ui.SetActive(visible);
            }
        }

        private static Transform FindDeep(Transform parent, string name)
        {
            if (parent.name == name) return parent;
            for (int i = 0; i < parent.childCount; i++)
            {
                Transform result = FindDeep(parent.GetChild(i), name);
                if (result != null) return result;
            }

            return null;
        }
    }
}
