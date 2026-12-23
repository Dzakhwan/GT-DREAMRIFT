using System.Collections.Generic;
using StarterAssets;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Dreamrift.LevelEvents
{
    /// <summary>
    /// Komponen runtime yang ditambahkan otomatis ke Player oleh langkah Player/Control.
    /// Kunci dihitung per pemilik, sehingga dua event yang berjalan bersamaan tidak saling membuka kunci:
    /// state awal Player diingat saat kunci pertama dan baru dipulihkan saat kunci terakhir dilepas.
    /// </summary>
    [AddComponentMenu("")]
    [DisallowMultipleComponent]
    public sealed class LevelEventPlayerLock : MonoBehaviour
    {
        private readonly HashSet<object> movementOwners = new HashSet<object>();
        private readonly HashSet<object> combatOwners = new HashSet<object>();
        private readonly List<(Behaviour behaviour, bool wasEnabled)> disabledCombat = new List<(Behaviour, bool)>();
        private StarterAssetsInputs inputs;
        private PlayerInput playerInput;
        private ThirdPersonController thirdPersonController;
        private bool inputWasActive;

        public bool IsMovementLocked => movementOwners.Count > 0;
        public bool IsCombatLocked => combatOwners.Count > 0;

        /// <summary>Apakah objek ini punya komponen kontrol Player yang bisa dikunci.</summary>
        public static bool HasLockableControls(GameObject player, bool movement, bool combat)
        {
            if (player == null) return false;
            if (movement && (player.GetComponentInChildren<StarterAssetsInputs>() != null || HasActiveInput(player))) return true;
            return combat && (player.GetComponentInChildren<PlayerFight>() != null || player.GetComponentInChildren<PlayerProjectileAttack>() != null);
        }

        public static LevelEventPlayerLock GetOrAdd(GameObject player)
        {
            var existing = player.GetComponent<LevelEventPlayerLock>();
            return existing != null ? existing : player.AddComponent<LevelEventPlayerLock>();
        }

        public void Acquire(object owner, bool movement, bool combat)
        {
            if (movement && movementOwners.Add(owner) && movementOwners.Count == 1) LockMovement();
            if (combat && combatOwners.Add(owner) && combatOwners.Count == 1) LockCombat();
        }

        public void Release(object owner)
        {
            if (movementOwners.Remove(owner) && movementOwners.Count == 0) UnlockMovement();
            if (combatOwners.Remove(owner) && combatOwners.Count == 0) UnlockCombat();
        }

        private void LateUpdate()
        {
            // Menutup celah input virtual/mobile yang menulis langsung ke StarterAssetsInputs.
            if (IsMovementLocked) ZeroInputs();
        }

        private void LockMovement()
        {
            inputs = GetComponentInChildren<StarterAssetsInputs>();
            playerInput = GetComponentInChildren<PlayerInput>();
            thirdPersonController = GetComponentInChildren<ThirdPersonController>();
            inputWasActive = playerInput != null && playerInput.isActiveAndEnabled && playerInput.inputIsActive;
            if (inputWasActive) playerInput.DeactivateInput();
            if (thirdPersonController != null) thirdPersonController.CancelDashAndStopMotion();
            ZeroInputs();
        }

        private void UnlockMovement()
        {
            ZeroInputs();
            if (inputWasActive && playerInput != null && playerInput.isActiveAndEnabled)
                playerInput.ActivateInput();
            inputWasActive = false;
        }

        private void LockCombat()
        {
            disabledCombat.Clear();
            Disable(GetComponentInChildren<PlayerFight>());
            Disable(GetComponentInChildren<PlayerProjectileAttack>());
        }

        private void UnlockCombat()
        {
            foreach ((Behaviour behaviour, bool wasEnabled) in disabledCombat)
            {
                if (behaviour != null) behaviour.enabled = wasEnabled;
            }

            disabledCombat.Clear();
        }

        private void Disable(Behaviour behaviour)
        {
            if (behaviour == null) return;
            disabledCombat.Add((behaviour, behaviour.enabled));
            behaviour.enabled = false;
        }

        private void ZeroInputs()
        {
            if (inputs == null) return;
            inputs.move = Vector2.zero;
            inputs.look = Vector2.zero;
            inputs.jump = false;
            inputs.sprint = false;
            inputs.dash = false;
            inputs.fire = false;
            inputs.mageFire = false;
        }

        private static bool HasActiveInput(GameObject player)
        {
            var input = player.GetComponentInChildren<PlayerInput>();
            return input != null && input.isActiveAndEnabled;
        }
    }
}
