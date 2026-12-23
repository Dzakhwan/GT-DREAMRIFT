using UnityEngine;

namespace Dreamrift.Tutorial
{
    public enum Level1ZoneTriggerKind
    {
        MovementZoneA = 0,
        MeetLioraApproach = 1
    }

    /// <summary>
    /// Trigger ringan untuk menandai zona tutorial Level 1 (Trigger Zone A untuk Movement,
    /// dan zona pendekatan NPC Placeholder Liora).
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public sealed class Level1TutorialZoneTrigger : MonoBehaviour
    {
        [SerializeField] private Level1ZoneTriggerKind triggerKind = Level1ZoneTriggerKind.MovementZoneA;
        [SerializeField] private string playerTag = "Player";
        [SerializeField] private bool triggerOnce = true;

        private bool hasTriggered;
        private Collider ownCollider;

        private void Awake()
        {
            ownCollider = GetComponent<Collider>();
            if (ownCollider != null)
                ownCollider.isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (triggerOnce && hasTriggered) return;
            if (!IsPlayer(other)) return;

            hasTriggered = true;
            if (triggerOnce && ownCollider != null)
                ownCollider.enabled = false;

            if (Level1TutorialController.Instance == null) return;

            switch (triggerKind)
            {
                case Level1ZoneTriggerKind.MovementZoneA:
                    Level1TutorialController.Instance.NotifyMovementZoneReached();
                    break;
                case Level1ZoneTriggerKind.MeetLioraApproach:
                    Level1TutorialController.Instance.NotifyLioraApproached();
                    break;
            }
        }

        private bool IsPlayer(Collider other)
        {
            if (other == null) return false;
            if (string.IsNullOrEmpty(playerTag)) return true;
            return other.CompareTag(playerTag) || other.transform.root.CompareTag(playerTag);
        }
    }
}
