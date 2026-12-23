using System.Collections;
using System.Collections.Generic;
using Dreamrift.LevelEvents;
using Dreamrift.QuestSystem;
using StarterAssets;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Dreamrift.Tutorial
{
    public enum Level1TutorialState
    {
        IntroWakeup = 0,
        TutorMovement = 1,
        MonsterChase_TutorDash = 2,
        BridgeCutscene = 3,
        MeetLiora = 4,
        Phase1Completed = 5
    }

    /// <summary>
    /// Controller State Machine Tutorial Fase 1 (Pra-Liora) untuk Level 1 (Alam Mirum) di Android.
    ///
    /// Alur State:
    ///   [STATE 0: INTRO_WAKEUP]
    ///       -> [STATE 1: TUTOR_MOVEMENT]
    ///       -> [STATE 2: MONSTER_CHASE & TUTOR_DASH]
    ///       -> [STATE 3: BRIDGE_CUTSCENE] (dengan perbaikan bug input/velocity/AI/UI/invisible wall)
    ///       -> [STATE 4: MEET_LIORA (Placeholder)]
    ///       -> [END OF PHASE 1 / SIAP FASE 2]
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Level1TutorialController : MonoBehaviour
    {
        public static Level1TutorialController Instance { get; private set; }

        [Header("=== STATUS STATE MACHINE ===")]
        [SerializeField] private Level1TutorialState currentState = Level1TutorialState.IntroWakeup;
        [SerializeField] private bool runOnStart = true;

        [Header("=== PLAYER & LEVEL EVENTS REFERENCES ===")]
        [SerializeField] private GameObject playerObject;
        [SerializeField] private LevelEventSequence monsterChaseSequence;   // EV1_SlimeMuncul
        [SerializeField] private LevelEventSequence bridgeCutsceneSequence; // EV2_Penghadang
        [SerializeField] private List<EnemyAIController> chaseMonsters = new List<EnemyAIController>();

        [Header("=== ANDROID UI REFERENCES (PROGRESSIVE DISCLOSURE) ===")]
        [SerializeField] private Canvas mainCanvas;
        [SerializeField] private QuestTrackerUI questTrackerUI;
        [SerializeField] private GameObject joystickMoveUI;
        [SerializeField] private GameObject dashButtonUI;           // UI_Virtual_Button_Sprint
        [SerializeField] private GameObject jumpButtonUI;           // UI_Virtual_Button_Jump
        [SerializeField] private GameObject basicAttackButtonUI;    // UI_Virtual_Button_Fire
        [SerializeField] private GameObject projectileButtonUI;     // UI_Virtual_Button_MageProjectile
        [SerializeField] private GameObject healthBarUI;            // UI_Health
        [SerializeField] private GameObject coinCounterUI;          // CoinCounter_Panel
        [SerializeField] private GameObject questBookButtonUI;      // Open_QuestBook_Button
        [SerializeField] private GameObject bagButtonUI;            // Open_Inventory_Button

        [Header("=== SCENE PLACEHOLDERS & BUGFIX OBJECTS ===")]
        [Tooltip("Trigger Zone A di jalan setapak sebelum monster muncul.")]
        [SerializeField] private GameObject movementTriggerZoneA;
        [Tooltip("Tembok tak terlihat yang diaktifkan setelah cutscene jembatan selesai agar Player tidak jatuh mundur.")]
        [SerializeField] private GameObject bridgeInvisibleWall;
        [Tooltip("NPC Placeholder Liora di seberang jembatan (aktif saat STATE 4: MEET_LIORA).")]
        [SerializeField] private GameObject lioraPlaceholderNPC;

        [Header("=== STEP 1.1: INTRO WAKEUP SETTINGS ===")]
        [SerializeField, Min(0.2f)] private float fadeInDuration = 1.2f;
        [SerializeField] private string introMonologText = "Di mana ini...? Aku tidak membawa tongkatku...";
        [SerializeField] private bool requireTapToDismissIntro = true;

        [Header("=== STEP 1.2: MOVEMENT TUTORIAL SETTINGS ===")]
        [SerializeField, Min(0.5f)] private float requiredMoveDuration = 2.0f;
        [SerializeField] private string movementTitle = "Alam Mirum";
        [SerializeField] private string movementObjective = "Jelajahi sekitar (Geser Joystick)";

        [Header("=== STEP 1.3: MONSTER CHASE & DASH SETTINGS ===")]
        [SerializeField] private string chaseTitle = "Bahaya!";
        [SerializeField] private string chaseObjective = "Lari dari Monster! (Tekan tombol Dash)";

        [Header("=== STEP 1.5: MEET LIORA SETTINGS ===")]
        [SerializeField] private string meetLioraTitle = "Sosok Misterius";
        [SerializeField] private string meetLioraObjective = "Temui sosok misterius di depanmu";
        [SerializeField, TextArea(2, 4)] private string lioraGreetingText =
            "Liora: \"Kau selamat! Selamat datang di Alam Mirum. Monster-monster ini berkeliaran sejak kabut turun. Ayo ambil tongkatmu di depan sana agar kau bisa membela diri!\"";

        [Header("=== EVENTS ===")]
        [SerializeField] private UnityEvent onPhase1Completed;

        // Cached player components
        private StarterAssetsInputs playerInputs;
        private ThirdPersonController thirdPersonController;
        private PlayerHealth playerHealth;
        private PlayerInput playerInput;
        private Animator playerAnimator;

        // UI Highlights
        private TutorialUIHighlight joystickHighlight;
        private TutorialUIHighlight dashHighlight;

        // Runtime Overlay UI (Fade + Monolog / Dialog tap-to-continue)
        private CanvasGroup fadeOverlayGroup;
        private GameObject dialogOverlayRoot;
        private TextMeshProUGUI dialogOverlayText;
        private bool waitingForTap;
        private bool tapReceived;

        // Tracking
        private float joystickMoveAccumulated;
        private bool movementTutorialSatisfied;
        private bool lioraDialogShown;
        private Coroutine bridgeCutsceneWatchRoutine;
        private readonly List<(EnemyAIController enemy, Vector3 startPos, Quaternion startRot)> monsterSnapshots =
            new List<(EnemyAIController, Vector3, Quaternion)>();

        public Level1TutorialState CurrentState => currentState;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }
            Instance = this;

            ResolveReferences();
            PrepareAndroidButtonsCleanState();
            SnapshotMonsters();

            if (bridgeInvisibleWall != null)
                bridgeInvisibleWall.SetActive(false);

            if (lioraPlaceholderNPC != null)
                lioraPlaceholderNPC.SetActive(false);
        }

        private void OnEnable()
        {
            if (monsterChaseSequence != null)
                monsterChaseSequence.Started += HandleMonsterChaseStarted;

            if (bridgeCutsceneSequence != null)
            {
                bridgeCutsceneSequence.Started += HandleBridgeCutsceneStarted;
                bridgeCutsceneSequence.Finished += HandleBridgeCutsceneFinished;
            }
        }

        private void OnDisable()
        {
            if (monsterChaseSequence != null)
                monsterChaseSequence.Started -= HandleMonsterChaseStarted;

            if (bridgeCutsceneSequence != null)
            {
                bridgeCutsceneSequence.Started -= HandleBridgeCutsceneStarted;
                bridgeCutsceneSequence.Finished -= HandleBridgeCutsceneFinished;
            }
        }

        private void Start()
        {
            if (!runOnStart) return;
            StartCoroutine(RunIntroWakeupRoutine());
        }

        private void Update()
        {
            // Deteksi tap layar / klik untuk melanjutkan monolog atau dialog Liora
            if (waitingForTap && WasTapOrClickPressedThisFrame())
            {
                tapReceived = true;
            }

            // STATE 1: Hitung durasi gerak joystick > 2 detik
            if (currentState == Level1TutorialState.TutorMovement && !movementTutorialSatisfied)
            {
                if (playerInputs != null && playerInputs.move.sqrMagnitude > 0.04f)
                {
                    joystickMoveAccumulated += Time.deltaTime;
                    if (joystickMoveAccumulated >= requiredMoveDuration)
                    {
                        CompleteMovementHint();
                    }
                }
            }
        }

        // =====================================================================
        // STATE 0: INTRO WAKEUP
        // =====================================================================

        private IEnumerator RunIntroWakeupRoutine()
        {
            currentState = Level1TutorialState.IntroWakeup;
            EnsureOverlayUI();

            // Sembunyikan seluruh tombol kontrol & HUD saat bangun
            SetAllGameplayHUDVisible(false);
            LockPlayerForIntro(true);

            // Pastikan karakter tidak T-Pose/A-Pose (paksa update animator idle frame pertama)
            if (playerAnimator != null)
            {
                playerAnimator.SetFloat("Speed", 0f);
                playerAnimator.SetFloat("MotionSpeed", 0f);
                playerAnimator.SetBool("Grounded", true);
                playerAnimator.Update(0f);
            }

            // Simpan checkpoint awal di titik bangun
            if (playerHealth != null && playerObject != null)
            {
                playerHealth.SetCheckpoint(playerObject.transform.position, playerObject.transform.rotation);
            }

            // Fade-in dari layar hitam
            if (fadeOverlayGroup != null)
            {
                fadeOverlayGroup.gameObject.SetActive(true);
                fadeOverlayGroup.alpha = 1f;
                float elapsed = 0f;
                while (elapsed < fadeInDuration)
                {
                    elapsed += Time.unscaledDeltaTime;
                    fadeOverlayGroup.alpha = Mathf.Lerp(1f, 0f, elapsed / fadeInDuration);
                    yield return null;
                }
                fadeOverlayGroup.alpha = 0f;
                fadeOverlayGroup.gameObject.SetActive(false);
            }

            // Monolog singkat: "Di mana ini...?" (Tap layar di mana saja untuk lanjut)
            if (!string.IsNullOrWhiteSpace(introMonologText))
            {
                yield return ShowTapDialogRoutine(introMonologText, requireTapToDismissIntro);
            }

            LockPlayerForIntro(false);
            EnterState_TutorMovement();
        }

        // =====================================================================
        // STATE 1: TUTOR MOVEMENT
        // =====================================================================

        public void EnterState_TutorMovement()
        {
            currentState = Level1TutorialState.TutorMovement;
            joystickMoveAccumulated = 0f;
            movementTutorialSatisfied = false;

            // Tampilkan HUD dasar: Joystick Move + Health + Coin + QuestTracker
            if (joystickMoveUI != null) joystickMoveUI.SetActive(true);
            if (healthBarUI != null) healthBarUI.SetActive(true);
            if (coinCounterUI != null) coinCounterUI.SetActive(true);

            // Sembunyikan Dash, Jump, Attack, Projectile, Quest/Bag selama tutorial awal
            if (dashButtonUI != null) dashButtonUI.SetActive(false);
            if (jumpButtonUI != null) jumpButtonUI.SetActive(false);
            if (basicAttackButtonUI != null) basicAttackButtonUI.SetActive(false);
            if (projectileButtonUI != null) projectileButtonUI.SetActive(false);
            SetMenuButtonsInteractableAndVisible(false);

            // Highlight Virtual Joystick dengan animasi drag pointer
            if (joystickHighlight != null)
                joystickHighlight.SetHighlight(true, enableDragHint: true);

            if (questTrackerUI != null)
                questTrackerUI.SetTutorialObjective(movementTitle, movementObjective);

            if (movementTriggerZoneA != null)
                movementTriggerZoneA.SetActive(true);
        }

        /// <summary>
        /// Dipanggil oleh TriggerZoneA_Movement saat Player melangkah di jalan setapak.
        /// </summary>
        public void NotifyMovementZoneReached()
        {
            if (currentState != Level1TutorialState.TutorMovement) return;
            CompleteMovementHint();
        }

        private void CompleteMovementHint()
        {
            movementTutorialSatisfied = true;
            if (joystickHighlight != null)
                joystickHighlight.SetHighlight(false);

            if (questTrackerUI != null)
                questTrackerUI.SetTutorialObjective(movementTitle, "Lanjutkan perjalanan ke depan!");
        }

        // =====================================================================
        // STATE 2: MONSTER CHASE & TUTOR DASH
        // =====================================================================

        private void HandleMonsterChaseStarted(LevelEventSequence sequence)
        {
            EnterState_MonsterChase();
        }

        public void EnterState_MonsterChase()
        {
            if (currentState == Level1TutorialState.BridgeCutscene ||
                currentState == Level1TutorialState.MeetLiora ||
                currentState == Level1TutorialState.Phase1Completed)
                return;

            currentState = Level1TutorialState.MonsterChase_TutorDash;

            // Matikan highlight joystick, nyalakan tombol Dash (>>) dengan highlight
            if (joystickHighlight != null)
                joystickHighlight.SetHighlight(false);

            if (joystickMoveUI != null) joystickMoveUI.SetActive(true);
            if (dashButtonUI != null) dashButtonUI.SetActive(true);
            if (dashHighlight != null)
                dashHighlight.SetHighlight(true, enableDragHint: false);

            // Pastikan Attack, Projectile, dan tombol Quest/Bag tetap tersembunyi (cegah misclick saat dikejar)
            if (basicAttackButtonUI != null) basicAttackButtonUI.SetActive(false);
            if (projectileButtonUI != null) projectileButtonUI.SetActive(false);
            SetMenuButtonsInteractableAndVisible(false);

            // Simpan checkpoint tepat sebelum kejaran agar instant respawn jika tertangkap
            if (playerHealth != null && playerObject != null)
            {
                playerHealth.SetCheckpoint(playerObject.transform.position, playerObject.transform.rotation);
            }

            if (questTrackerUI != null)
                questTrackerUI.SetTutorialObjective(chaseTitle, chaseObjective);
        }

        // =====================================================================
        // STATE 3: BRIDGE CUTSCENE (BUGFIX CHECKLIST)
        // =====================================================================

        private void HandleBridgeCutsceneStarted(LevelEventSequence sequence)
        {
            EnterState_BridgeCutscene();
        }

        public void EnterState_BridgeCutscene()
        {
            currentState = Level1TutorialState.BridgeCutscene;

            // [BUGFIX A] Segera hentikan Dash, reset velocity, dan kunci input agar tidak jatuh ke jurang
            if (thirdPersonController != null)
                thirdPersonController.CancelDashAndStopMotion();

            if (playerInputs != null)
            {
                playerInputs.move = Vector2.zero;
                playerInputs.look = Vector2.zero;
                playerInputs.dash = false;
                playerInputs.sprint = false;
                playerInputs.jump = false;
            }

            // [BUGFIX C2] Sembunyikan seluruh HUD gameplay agar layar bersih (cinematic)
            if (joystickHighlight != null) joystickHighlight.SetHighlight(false);
            if (dashHighlight != null) dashHighlight.SetHighlight(false);
            SetAllGameplayHUDVisible(false);

            // [BUGFIX C1] Hentikan AI & NavMeshAgent seluruh monster pengejar agar tidak menyerang saat cutscene
            PauseChasingMonsters(true);

            // Pantau kapan kontrol Player dibuka kembali (mis. EV2_Penghadang langkah 7: Player/Control -> Unlock)
            // karena sequence bisa lanjut menunggu combat (Wait Until Defeated) setelah cutscene kamera selesai.
            if (bridgeCutsceneWatchRoutine != null)
                StopCoroutine(bridgeCutsceneWatchRoutine);
            bridgeCutsceneWatchRoutine = StartCoroutine(WatchBridgeCutsceneResumeRoutine());
        }

        private IEnumerator WatchBridgeCutsceneResumeRoutine()
        {
            // Tunggu 2 frame agar langkah 1 (Player/Control -> Lock) sudah memasang LevelEventPlayerLock
            yield return null;
            yield return null;

            LevelEventPlayerLock playerLock = playerObject != null
                ? playerObject.GetComponent<LevelEventPlayerLock>()
                : null;

            // Tunggu selama Player masih dikunci oleh cutscene (dengan batas aman 15 detik)
            float safetyTimer = 0f;
            while (currentState == Level1TutorialState.BridgeCutscene && safetyTimer < 15f)
            {
                if (playerLock == null && playerObject != null)
                    playerLock = playerObject.GetComponent<LevelEventPlayerLock>();

                bool isStillLocked = playerLock != null && playerLock.IsMovementLocked;
                if (!isStillLocked)
                    break;

                safetyTimer += Time.unscaledDeltaTime;
                yield return null;
            }

            bridgeCutsceneWatchRoutine = null;
            if (currentState == Level1TutorialState.BridgeCutscene)
            {
                CompleteBridgeCutsceneTransition();
            }
        }

        private void HandleBridgeCutsceneFinished(LevelEventSequence sequence, LevelEventState endState)
        {
            if (currentState != Level1TutorialState.BridgeCutscene) return;
            CompleteBridgeCutsceneTransition();
        }

        private void CompleteBridgeCutsceneTransition()
        {
            if (bridgeCutsceneWatchRoutine != null)
            {
                StopCoroutine(bridgeCutsceneWatchRoutine);
                bridgeCutsceneWatchRoutine = null;
            }

            // [BUGFIX B2] Aktifkan Invisible Wall di tepi jembatan rusak agar Player tidak bisa mundur & jatuh OOB
            if (bridgeInvisibleWall != null)
                bridgeInvisibleWall.SetActive(true);

            // Kembalikan HUD setelah kamera cutscene selesai dan kontrol Player kembali aktif
            EnterState_MeetLiora();
        }

        // =====================================================================
        // STATE 4: MEET LIORA (PLACEHOLDER)
        // =====================================================================

        public void EnterState_MeetLiora()
        {
            currentState = Level1TutorialState.MeetLiora;

            // Aktifkan kembali kontrol gerak + Dash + Jump + Health + Coin + Quest/Bag Android
            if (joystickMoveUI != null) joystickMoveUI.SetActive(true);
            if (dashButtonUI != null) dashButtonUI.SetActive(true);
            if (jumpButtonUI != null) jumpButtonUI.SetActive(true);
            if (healthBarUI != null) healthBarUI.SetActive(true);
            if (coinCounterUI != null) coinCounterUI.SetActive(true);
            SetMenuButtonsInteractableAndVisible(true);

            // Tombol Attack & Projectile tetap diatur oleh PlayerWeaponGate (terbuka saat ambil tongkat di Fase 2)
            if (lioraPlaceholderNPC != null)
                lioraPlaceholderNPC.SetActive(true);

            if (questTrackerUI != null)
                questTrackerUI.SetTutorialObjective(meetLioraTitle, meetLioraObjective);
        }

        /// <summary>
        /// Dipanggil saat Player mendekati NPC Placeholder Liora di seberang jembatan.
        /// </summary>
        public void NotifyLioraApproached()
        {
            if (lioraDialogShown) return;
            if (currentState != Level1TutorialState.MeetLiora) return;

            lioraDialogShown = true;
            StartCoroutine(RunLioraGreetingRoutine());
        }

        private IEnumerator RunLioraGreetingRoutine()
        {
            LockPlayerForIntro(true);
            SetAllGameplayHUDVisible(false);

            yield return ShowTapDialogRoutine(lioraGreetingText, true);

            LockPlayerForIntro(false);
            currentState = Level1TutorialState.Phase1Completed;

            // Tampilkan HUD kembali (siap masuk Fase 2: ambil tongkat & combat)
            if (joystickMoveUI != null) joystickMoveUI.SetActive(true);
            if (dashButtonUI != null) dashButtonUI.SetActive(true);
            if (jumpButtonUI != null) jumpButtonUI.SetActive(true);
            if (healthBarUI != null) healthBarUI.SetActive(true);
            if (coinCounterUI != null) coinCounterUI.SetActive(true);
            SetMenuButtonsInteractableAndVisible(true);

            if (questTrackerUI != null)
                questTrackerUI.SetTutorialObjective("Fase 2: Persiapan", "Ambil tongkat bercahaya di depanmu!");

            onPhase1Completed?.Invoke();
        }

        // =====================================================================
        // HELPERS
        // =====================================================================

        private void ResolveReferences()
        {
            if (playerObject == null)
                playerObject = GameObject.FindGameObjectWithTag("Player");

            if (playerObject != null)
            {
                playerInputs = playerObject.GetComponentInChildren<StarterAssetsInputs>(true);
                thirdPersonController = playerObject.GetComponentInChildren<ThirdPersonController>(true);
                playerHealth = playerObject.GetComponentInChildren<PlayerHealth>(true);
                playerInput = playerObject.GetComponentInChildren<PlayerInput>(true);
                playerAnimator = playerObject.GetComponent<Animator>();
            }

            if (mainCanvas == null)
            {
                GameObject canvasObj = GameObject.Find("UI_Canvas");
                if (canvasObj != null) mainCanvas = canvasObj.GetComponent<Canvas>();
            }

            if (questTrackerUI == null)
                questTrackerUI = FindFirstObjectByType<QuestTrackerUI>(FindObjectsInactive.Include);

            if (joystickMoveUI != null)
            {
                joystickHighlight = joystickMoveUI.GetComponent<TutorialUIHighlight>();
                if (joystickHighlight == null)
                    joystickHighlight = joystickMoveUI.AddComponent<TutorialUIHighlight>();
            }

            if (dashButtonUI != null)
            {
                dashHighlight = dashButtonUI.GetComponent<TutorialUIHighlight>();
                if (dashHighlight == null)
                    dashHighlight = dashButtonUI.AddComponent<TutorialUIHighlight>();
            }
        }

        private void PrepareAndroidButtonsCleanState()
        {
            // Hapus teks PC "[J]" pada tombol Quest Book jika masih ada
            if (questBookButtonUI != null)
            {
                TextMeshProUGUI tmp = questBookButtonUI.GetComponentInChildren<TextMeshProUGUI>(true);
                if (tmp != null && tmp.text.Contains("[J]"))
                {
                    tmp.text = "Quest";
                }
            }

            // Pastikan QuestTracker_Panel menyesuaikan Safe Area Android
            if (questTrackerUI != null && questTrackerUI.GetComponent<AndroidSafeAreaAdapter>() == null)
            {
                // Hanya pasang di container jika panel full-stretch; untuk panel anchored pojok kiri atas,
                // cukup jaga posisi agar tidak rusak.
            }
        }

        private void SnapshotMonsters()
        {
            monsterSnapshots.Clear();
            foreach (EnemyAIController enemy in chaseMonsters)
            {
                if (enemy != null)
                    monsterSnapshots.Add((enemy, enemy.transform.position, enemy.transform.rotation));
            }
        }

        private void PauseChasingMonsters(bool pause)
        {
            foreach (EnemyAIController enemy in chaseMonsters)
            {
                if (enemy == null) continue;
                enemy.HoldForEvent(pause);
                NavMeshAgent agent = enemy.GetComponent<NavMeshAgent>();
                if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
                {
                    agent.isStopped = pause;
                    if (pause) agent.ResetPath();
                }
            }
        }

        private void SetAllGameplayHUDVisible(bool visible)
        {
            if (joystickMoveUI != null) joystickMoveUI.SetActive(visible);
            if (dashButtonUI != null) dashButtonUI.SetActive(visible);
            if (jumpButtonUI != null) jumpButtonUI.SetActive(visible);
            if (basicAttackButtonUI != null && !visible) basicAttackButtonUI.SetActive(false);
            if (projectileButtonUI != null && !visible) projectileButtonUI.SetActive(false);
            if (healthBarUI != null) healthBarUI.SetActive(visible);
            if (coinCounterUI != null) coinCounterUI.SetActive(visible);
            if (questTrackerUI != null) questTrackerUI.gameObject.SetActive(visible);
            SetMenuButtonsInteractableAndVisible(visible);
        }

        private void SetMenuButtonsInteractableAndVisible(bool visible)
        {
            if (questBookButtonUI != null) questBookButtonUI.SetActive(visible);
            if (bagButtonUI != null) bagButtonUI.SetActive(visible);
        }

        private void LockPlayerForIntro(bool locked)
        {
            if (locked)
            {
                if (thirdPersonController != null)
                    thirdPersonController.CancelDashAndStopMotion();
                if (playerInput != null && playerInput.isActiveAndEnabled)
                    playerInput.DeactivateInput();
            }
            else
            {
                if (playerInput != null && playerInput.isActiveAndEnabled)
                    playerInput.ActivateInput();
            }
        }

        private void EnsureOverlayUI()
        {
            if (mainCanvas == null) return;

            if (fadeOverlayGroup == null)
            {
                GameObject fadeObj = new GameObject("Tutorial_FadeOverlay", typeof(RectTransform), typeof(Image), typeof(CanvasGroup));
                fadeObj.transform.SetParent(mainCanvas.transform, false);
                RectTransform rt = fadeObj.GetComponent<RectTransform>();
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;

                Image img = fadeObj.GetComponent<Image>();
                img.color = Color.black;
                img.raycastTarget = false;

                fadeOverlayGroup = fadeObj.GetComponent<CanvasGroup>();
                fadeOverlayGroup.blocksRaycasts = false;
                fadeOverlayGroup.alpha = 0f;
                fadeObj.SetActive(false);
            }

            if (dialogOverlayRoot == null)
            {
                dialogOverlayRoot = new GameObject("Tutorial_DialogOverlay", typeof(RectTransform), typeof(Image));
                dialogOverlayRoot.transform.SetParent(mainCanvas.transform, false);
                RectTransform rootRt = dialogOverlayRoot.GetComponent<RectTransform>();
                rootRt.anchorMin = new Vector2(0.12f, 0.08f);
                rootRt.anchorMax = new Vector2(0.88f, 0.28f);
                rootRt.offsetMin = Vector2.zero;
                rootRt.offsetMax = Vector2.zero;

                Image bg = dialogOverlayRoot.GetComponent<Image>();
                bg.color = new Color(0.06f, 0.07f, 0.11f, 0.88f);

                GameObject textObj = new GameObject("DialogText", typeof(RectTransform), typeof(TextMeshProUGUI));
                textObj.transform.SetParent(dialogOverlayRoot.transform, false);
                RectTransform textRt = textObj.GetComponent<RectTransform>();
                textRt.anchorMin = new Vector2(0.05f, 0.22f);
                textRt.anchorMax = new Vector2(0.95f, 0.90f);
                textRt.offsetMin = Vector2.zero;
                textRt.offsetMax = Vector2.zero;

                dialogOverlayText = textObj.GetComponent<TextMeshProUGUI>();
                dialogOverlayText.fontSize = 24f;
                dialogOverlayText.alignment = TextAlignmentOptions.Center;
                dialogOverlayText.color = Color.white;

                GameObject hintObj = new GameObject("TapHint", typeof(RectTransform), typeof(TextMeshProUGUI));
                hintObj.transform.SetParent(dialogOverlayRoot.transform, false);
                RectTransform hintRt = hintObj.GetComponent<RectTransform>();
                hintRt.anchorMin = new Vector2(0.05f, 0.04f);
                hintRt.anchorMax = new Vector2(0.95f, 0.22f);
                hintRt.offsetMin = Vector2.zero;
                hintRt.offsetMax = Vector2.zero;

                TextMeshProUGUI hintTmp = hintObj.GetComponent<TextMeshProUGUI>();
                hintTmp.text = "Tap layar di mana saja untuk lanjut";
                hintTmp.fontSize = 16f;
                hintTmp.fontStyle = FontStyles.Italic;
                hintTmp.alignment = TextAlignmentOptions.Center;
                hintTmp.color = new Color(1f, 0.88f, 0.45f, 0.9f);

                dialogOverlayRoot.SetActive(false);
            }
        }

        private IEnumerator ShowTapDialogRoutine(string message, bool waitForTap)
        {
            EnsureOverlayUI();
            if (dialogOverlayRoot == null || dialogOverlayText == null) yield break;

            dialogOverlayText.text = message;
            dialogOverlayRoot.SetActive(true);

            // Tunggu 1 frame agar tap sebelumnya tidak langsung menutup dialog
            yield return null;

            if (waitForTap)
            {
                tapReceived = false;
                waitingForTap = true;
                while (!tapReceived)
                    yield return null;
                waitingForTap = false;
            }
            else
            {
                yield return new WaitForSecondsRealtime(2.2f);
            }

            dialogOverlayRoot.SetActive(false);
        }

        private static bool WasTapOrClickPressedThisFrame()
        {
#if ENABLE_INPUT_SYSTEM
            if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
                return true;
            if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
                return true;
            if (Keyboard.current != null && (Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.enterKey.wasPressedThisFrame))
                return true;
            return false;
#else
            return Input.GetMouseButtonDown(0) || Input.touchCount > 0;
#endif
        }
    }
}
