using UnityEngine;
#if ENABLE_INPUT_SYSTEM 
using UnityEngine.InputSystem;
#endif

/* Note: animations are called via the controller for both the character and capsule using animator null checks
 */

namespace StarterAssets
{
    [RequireComponent(typeof(CharacterController))]
#if ENABLE_INPUT_SYSTEM 
    [RequireComponent(typeof(PlayerInput))]
#endif
    public class ThirdPersonController : MonoBehaviour
    {
        [Header("Player")]
        [Tooltip("Move speed of the character in m/s (auto-run)")]
        public float MoveSpeed = 5.335f;

        [Tooltip("Sprint speed of the character in m/s")]
        public float SprintSpeed = 5.335f;

        [Tooltip("How fast the character turns to face movement direction")]
        [Range(0.0f, 0.3f)]
        public float RotationSmoothTime = 0.12f;

        [Tooltip("Acceleration and deceleration")]
        public float SpeedChangeRate = 16.0f;

        public AudioSource AudioFootsteps;
        public AudioSource LandingAudio;
        public AudioSource AudioFoley;
        public AudioClip LandingAudioClip;
        public AudioClip[] FootstepAudioClips;
        [Range(0, 1)] public float FootstepAudioVolume = 0.5f;

        [Space(10)]
        [Tooltip("The height the player can jump")]
        public float JumpHeight = 1.35f;

        [Tooltip("The character uses its own gravity value. The engine default is -9.81f")]
        public float Gravity = -24.0f;

        [Space(10)]
        [Tooltip("Time required to pass before being able to jump again. Set to 0f to instantly jump again")]
        public float JumpTimeout = 0.10f;

        [Tooltip("Time required to pass before entering the fall state. Useful for walking down stairs")]
        public float FallTimeout = 0.15f;

        [Header("Player Grounded")]
        [Tooltip("If the character is grounded or not. Not part of the CharacterController built in grounded check")]
        public bool Grounded = true;

        [Tooltip("Useful for rough ground")]
        public float GroundedOffset = -0.14f;

        [Tooltip("The radius of the grounded check. Should match the radius of the CharacterController")]
        public float GroundedRadius = 0.28f;

        [Tooltip("What layers the character uses as ground")]
        public LayerMask GroundLayers;

        [Header("Cinemachine")]
        [Tooltip("The follow target set in the Cinemachine Virtual Camera that the camera will follow")]
        public GameObject CinemachineCameraTarget;

        [Tooltip("How far in degrees can you move the camera up")]
        public float TopClamp = 70.0f;

        [Tooltip("How far in degrees can you move the camera down")]
        public float BottomClamp = -30.0f;

        [Tooltip("Additional degress to override the camera. Useful for fine tuning camera position when locked")]
        public float CameraAngleOverride = 0.0f;

        [Tooltip("For locking the camera position on all axis")]
        public bool LockCameraPosition = false;

        [Tooltip("Lock vertical camera pitch to a fixed Isometric perspective angle")]
        public bool lockPitchAngle = true;

        [Tooltip("Fixed pitch angle in degrees for Isometric POV perspective (e.g. 25)")]
        public float fixedPitchAngle = 25.0f;

        [Header("Dash / Dodge Settings")]
        [Tooltip("Burst speed saat melakukan dash (m/s)")]
        public float DashSpeed = 16.0f;

        [Tooltip("Durasi dash dalam detik")]
        public float DashDuration = 0.45f;

        [Tooltip("Cooldown sebelum bisa dash kembali (detik)")]
        public float DashCooldown = 0.75f;

        [Tooltip("Durasi invulnerability frames (kebal serangan musuh) saat dash")]
        public float DashIFrameDuration = 0.40f;

        [Tooltip("For locking the camera position on all axis")]
        public bool _isAttacking = false;

        [Tooltip("Lock rotation during attack root motion")]
        public bool _lockRotation = false;
        public bool _useAttackRootMotion = false;

        [Tooltip("True saat karakter sedang melakukan cast Mage Projectile")]
        public bool _isCastingProjectile = false;

        [Tooltip("Pengali kecepatan gerak saat cast Mage Projectile (Cast Strafe Glide)")]
        [Range(0f, 1f)]
        public float _castMoveSpeedMultiplier = 0.35f;

        // dash state
        private bool _isDashing = false;
        private float _dashTimer = 0.0f;
        private float _dashCooldownTimer = 0.0f;
        private Vector3 _dashDirection = Vector3.forward;
        private int _animIDDash;
        private PlayerFight _playerFight;
        private PlayerProjectileAttack _playerProjectileAttack;
        private PlayerHealth _playerHealth;

        public bool IsDashing => _isDashing;

        /// <summary>
        /// Menghentikan Dash dan mereset kecepatan gerak secara instan.
        /// Penting dipanggil saat cutscene (mis. BridgeCutscene) dimulai agar karakter tidak
        /// terus meluncur/jatuh ke jurang karena Dash atau sisa kecepatan gerak.
        /// </summary>
        public void CancelDashAndStopMotion()
        {
            _isDashing = false;
            _dashTimer = 0.0f;
            _speed = 0.0f;
            _animationBlend = 0.0f;

            if (_input != null)
            {
                _input.move = Vector2.zero;
                _input.look = Vector2.zero;
                _input.dash = false;
                _input.sprint = false;
                _input.jump = false;
            }

            if (_hasAnimator && _animator != null)
            {
                _animator.SetFloat(_animIDSpeed, 0.0f);
                _animator.SetFloat(_animIDMotionSpeed, 0.0f);
                _animator.ResetTrigger(_animIDDash);
            }
        }

        // cinemachine
        private float _cinemachineTargetYaw;
        private float _cinemachineTargetPitch;

        // player
        private float _speed;
        private float _animationBlend;
        private float _targetRotation = 0.0f;
        private float _rotationVelocity;
        private float _verticalVelocity;
        private float _terminalVelocity = 53.0f;

        // timeout deltatime
        private float _jumpTimeoutDelta;
        private float _fallTimeoutDelta;
        private float _jumpBufferTimer;
        private float _coyoteTimer;
        private float _jumpGraceTimer;
        private static readonly Collider[] _groundOverlapBuffer = new Collider[16];

        // animation IDs
        private int _animIDSpeed;
        private int _animIDGrounded;
        private int _animIDJump;
        private int _animIDFreeFall;
        private int _animIDMotionSpeed;

#if ENABLE_INPUT_SYSTEM 
        private PlayerInput _playerInput;
#endif
        private Animator _animator;
        private CharacterController _controller;
        private StarterAssetsInputs _input;
        private GameObject _mainCamera;

        private const float _threshold = 0.01f;

        private bool _hasAnimator;

        private bool IsCurrentDeviceMouse
        {
            get
            {
#if ENABLE_INPUT_SYSTEM
                if (_playerInput != null && _playerInput.enabled)
                    return _playerInput.currentControlScheme == "KeyboardMouse";
                return !Application.isMobilePlatform && Mouse.current != null;
#else
                return false;
#endif
            }
        }


        private void Awake()
        {
            // get a reference to our main camera
            if (_mainCamera == null)
            {
                _mainCamera = GameObject.FindGameObjectWithTag("MainCamera");
            }
        }

        private void Start()
        {
            _cinemachineTargetYaw = CinemachineCameraTarget.transform.rotation.eulerAngles.y;

            _hasAnimator = TryGetComponent(out _animator);
            _controller = GetComponent<CharacterController>();
            _input = GetComponent<StarterAssetsInputs>();
            _playerFight = GetComponent<PlayerFight>();
            _playerProjectileAttack = GetComponent<PlayerProjectileAttack>();
            _playerHealth = GetComponent<PlayerHealth>();
#if ENABLE_INPUT_SYSTEM
            _playerInput = GetComponent<PlayerInput>();
#else
            Debug.LogError("Starter Assets package is missing dependencies. Please use Tools/Starter Assets/Reinstall Dependencies to fix it");
#endif

            AssignAnimationIDs();

            // reset our timeouts on start
            _jumpTimeoutDelta = 0.0f;
            _fallTimeoutDelta = FallTimeout;
        }

        private void Update()
        {
            HandleDash();
            GroundedCheck();
            JumpAndGravity();
            Move();
        }

        private void LateUpdate()
        {
            CameraRotation();
        }

        private void AssignAnimationIDs()
        {
            _animIDSpeed = Animator.StringToHash("Speed");
            _animIDGrounded = Animator.StringToHash("Grounded");
            _animIDJump = Animator.StringToHash("Jump");
            _animIDFreeFall = Animator.StringToHash("FreeFall");
            _animIDMotionSpeed = Animator.StringToHash("MotionSpeed");
            _animIDDash = Animator.StringToHash("Dash");
        }

        private void GroundedCheck()
        {
            if (_jumpGraceTimer > 0.0f)
            {
                _jumpGraceTimer -= Time.deltaTime;
                if (_verticalVelocity > 0.0f)
                {
                    Grounded = false;
                    if (_hasAnimator)
                    {
                        _animator.SetBool(_animIDGrounded, false);
                    }
                    return;
                }
            }

            float characterScale = Mathf.Max(0.01f, transform.lossyScale.y);
            float scaledOffset = GroundedOffset * characterScale;
            float scaledRadius = GroundedRadius * characterScale;

            // set sphere position, with scale-aware offset
            Vector3 spherePosition = new Vector3(transform.position.x, transform.position.y - scaledOffset,
                transform.position.z);

            int mask = GroundLayers.value != 0 ? GroundLayers.value : ~0;
            int hitCount = Physics.OverlapSphereNonAlloc(spherePosition, scaledRadius, _groundOverlapBuffer, mask,
                QueryTriggerInteraction.Ignore);

            bool hitGround = false;
            for (int i = 0; i < hitCount; i++)
            {
                Collider col = _groundOverlapBuffer[i];
                if (col == null) continue;
                if (col.transform == transform || col.transform.IsChildOf(transform)) continue;
                hitGround = true;
                break;
            }

            if (!hitGround && _controller != null && _controller.isGrounded && _verticalVelocity <= 0.05f)
            {
                hitGround = true;
            }

            Grounded = hitGround;

            // update animator if using character
            if (_hasAnimator)
            {
                _animator.SetBool(_animIDGrounded, Grounded);
            }
        }

        private void CameraRotation()
        {
            // if there is an input and camera position is not fixed
            if (_input.look.sqrMagnitude >= _threshold && !LockCameraPosition)
            {
                //Don't multiply mouse input by Time.deltaTime;
                float deltaTimeMultiplier = IsCurrentDeviceMouse ? 1.0f : Time.deltaTime;

                _cinemachineTargetYaw += _input.look.x * deltaTimeMultiplier;

                if (!lockPitchAngle)
                {
                    _cinemachineTargetPitch += _input.look.y * deltaTimeMultiplier;
                }
            }

            // clamp our rotations so our values are limited 360 degrees
            _cinemachineTargetYaw = ClampAngle(_cinemachineTargetYaw, float.MinValue, float.MaxValue);

            if (lockPitchAngle)
            {
                _cinemachineTargetPitch = fixedPitchAngle;
            }
            else
            {
                _cinemachineTargetPitch = ClampAngle(_cinemachineTargetPitch, BottomClamp, TopClamp);
            }

            // Cinemachine will follow this target
            CinemachineCameraTarget.transform.rotation = Quaternion.Euler(_cinemachineTargetPitch + CameraAngleOverride,
                _cinemachineTargetYaw, 0.0f);
        }

        private void HandleDash()
        {
            if (_dashCooldownTimer > 0.0f)
            {
                _dashCooldownTimer -= Time.deltaTime;
            }

            // Cek apakah player meminta dash (melalui input.dash atau input.sprint yang ditekan)
            if (_input != null && (_input.dash || _input.sprint) && _dashCooldownTimer <= 0.0f && Grounded)
            {
                StartDash();
            }

            // Reset flag dash dan sprint agar tidak auto-trigger setiap frame saat tombol ditahan
            if (_input != null)
            {
                _input.dash = false;
                _input.sprint = false;
            }

            if (_isDashing)
            {
                _dashTimer -= Time.deltaTime;
                if (_dashTimer <= 0.0f)
                {
                    _isDashing = false;
                }
            }
        }

        private void StartDash()
        {
            _isDashing = true;
            _dashTimer = DashDuration;
            _dashCooldownTimer = DashCooldown;

            // 1. Tentukan arah dash
            // Jika ada input gerakan WASD/Joystick, dash ke arah input tersebut relatif terhadap kamera
            Vector3 inputDirection = new Vector3(_input.move.x, 0.0f, _input.move.y).normalized;
            if (inputDirection != Vector3.zero)
            {
                float targetRotation = Mathf.Atan2(inputDirection.x, inputDirection.z) * Mathf.Rad2Deg + _mainCamera.transform.eulerAngles.y;
                transform.rotation = Quaternion.Euler(0.0f, targetRotation, 0.0f);
                _dashDirection = (Quaternion.Euler(0.0f, targetRotation, 0.0f) * Vector3.forward).normalized;
                _targetRotation = targetRotation;
            }
            else
            {
                // Jika tidak ada input WASD, dash ke depan arah hadap karakter saat ini
                _dashDirection = transform.forward;
            }

            // 2. Batalkan serangan yang sedang berlangsung (Attack Cancel)
            if (_playerFight != null)
            {
                _playerFight.CancelAttack();
            }
            _isAttacking = false;
            if (_playerProjectileAttack != null)
            {
                _playerProjectileAttack.CancelCast();
            }
            _isCastingProjectile = false;

            // 3. Picu I-Frames di PlayerHealth agar kebal terhadap serangan musuh
            if (_playerHealth != null)
            {
                _playerHealth.TriggerIFrame(DashIFrameDuration);
            }

            // 4. Mainkan animasi Dash di Animator
            if (_hasAnimator)
            {
                _animator.SetTrigger(_animIDDash);
            }
        }

        private void Move()
        {
            // EKSEKUSI DASH / DODGE ROLL
            if (_isDashing)
            {
                // Kecepatan burst meluruh dari DashSpeed ke SprintSpeed seiring berjalannya durasi dash
                float dashProgress = 1.0f - Mathf.Clamp01(_dashTimer / DashDuration);
                float currentDashSpeed = Mathf.Lerp(DashSpeed, SprintSpeed, dashProgress);

                _controller.Move(_dashDirection * (currentDashSpeed * Time.deltaTime) +
                                 new Vector3(0.0f, _verticalVelocity, 0.0f) * Time.deltaTime);

                if (_hasAnimator)
                {
                    _animator.SetFloat(_animIDSpeed, SprintSpeed);
                    _animator.SetFloat(_animIDMotionSpeed, 1.0f);
                }
                return;
            }

            // Pergerakan selalu menggunakan kecepatan lari (SprintSpeed); Left Shift dinonaktifkan
            float targetSpeed = SprintSpeed;

            // if there is no input, set the target speed to 0
            if (_input.move == Vector2.zero) targetSpeed = 0.0f;

            // KUNCI 1: Hentikan akselerasi pergerakan dari input saat sedang menyerang
            if (_isAttacking) targetSpeed = 0.0f;
            else if (_isCastingProjectile) targetSpeed *= _castMoveSpeedMultiplier;

            // a reference to the players current horizontal velocity
            float currentHorizontalSpeed = new Vector3(_controller.velocity.x, 0.0f, _controller.velocity.z).magnitude;

            float speedOffset = 0.1f;
            float inputMagnitude = _input.analogMovement ? _input.move.magnitude : 1f;

            // accelerate or decelerate to target speed
            if (currentHorizontalSpeed < targetSpeed - speedOffset ||
                currentHorizontalSpeed > targetSpeed + speedOffset)
            {
                _speed = Mathf.Lerp(currentHorizontalSpeed, targetSpeed * inputMagnitude,
                    Time.deltaTime * SpeedChangeRate);
                _speed = Mathf.Round(_speed * 1000f) / 1000f;
            }
            else
            {
                _speed = targetSpeed;
            }

            _animationBlend = Mathf.Lerp(_animationBlend, targetSpeed, Time.deltaTime * SpeedChangeRate);
            if (_animationBlend < 0.01f) _animationBlend = 0f;

            // normalise input direction
            Vector3 inputDirection = new Vector3(_input.move.x, 0.0f, _input.move.y).normalized;

            // if there is a move input rotate player when the player is moving
            if (_input.move != Vector2.zero && !_lockRotation)
            {
                _targetRotation = Mathf.Atan2(inputDirection.x, inputDirection.z) * Mathf.Rad2Deg +
                                  _mainCamera.transform.eulerAngles.y;

                if (!_isCastingProjectile)
                {
                    float rotation = Mathf.SmoothDampAngle(transform.eulerAngles.y, _targetRotation, ref _rotationVelocity,
                        RotationSmoothTime);

                    // rotate to face input direction relative to camera position
                    transform.rotation = Quaternion.Euler(0.0f, rotation, 0.0f);
                }
            }

            Vector3 targetDirection = Quaternion.Euler(0.0f, _targetRotation, 0.0f) * Vector3.forward;

            // KUNCI 2: PEMISAHAN LOGIKA EKSEKUSI PERGERAKAN
            if (_isAttacking)
            {
                // SAAT FIGHTING: Script HANYA mengaplikasikan gravitasi (Y axis).
                // Pergerakan horizontal (X dan Z axis) akan diurus sepenuhnya oleh animasi di OnAnimatorMove()
                _controller.Move(new Vector3(0.0f, _verticalVelocity, 0.0f) * Time.deltaTime);
            }
            else
            {
                // SAAT EKSPLORASI NORMAL: Pergerakan menggunakan hitungan script
                _controller.Move(targetDirection.normalized * (_speed * Time.deltaTime) +
                                 new Vector3(0.0f, _verticalVelocity, 0.0f) * Time.deltaTime);
            }

            // update animator if using character
            if (_hasAnimator)
            {
                _animator.SetFloat(_animIDSpeed, _animationBlend);
                _animator.SetFloat(_animIDMotionSpeed, inputMagnitude);
            }
        }

        private void OnAnimatorMove()
        {
            if (_hasAnimator && (_lockRotation || _useAttackRootMotion))
            {
                Vector3 animatorDelta = _animator.deltaPosition;
                if (Grounded)
                {
                    Vector3 rootMotionVelocity = new Vector3(animatorDelta.x, 0, animatorDelta.z) / Time.deltaTime;
                    rootMotionVelocity.y = _verticalVelocity;
                    _controller.Move(rootMotionVelocity * Time.deltaTime);
                    if (_lockRotation)
                        transform.rotation *= _animator.deltaRotation;
                }
            }
        }

        private void JumpAndGravity()
        {
            float characterScale = Mathf.Max(0.01f, transform.lossyScale.y);
            float effectiveJumpHeight = JumpHeight * characterScale;
            float effectiveGravity = Gravity * characterScale;
            float effectiveTerminalVelocity = _terminalVelocity * characterScale;

            if (_isAttacking || _isDashing || _isCastingProjectile)
            {
                _input.jump = false;
                _jumpBufferTimer = 0.0f;
            }
            else
            {
                bool jumpPressed = _input.jump;
                if (jumpPressed)
                {
                    _jumpBufferTimer = 0.15f;
                    _input.jump = false;
                }
            }

            if (_jumpBufferTimer > 0.0f)
            {
                _jumpBufferTimer -= Time.deltaTime;
            }

            if (Grounded)
            {
                // reset the fall timeout & coyote timers
                _fallTimeoutDelta = FallTimeout;
                _coyoteTimer = 0.10f;

                // update animator if using character
                if (_hasAnimator)
                {
                    _animator.SetBool(_animIDJump, false);
                    _animator.SetBool(_animIDFreeFall, false);
                }

                // stop our velocity dropping infinitely when grounded
                if (_verticalVelocity < 0.0f)
                {
                    _verticalVelocity = -2f * characterScale;
                }

                // jump timeout
                if (_jumpTimeoutDelta > 0.0f)
                {
                    _jumpTimeoutDelta -= Time.deltaTime;
                }
            }
            else
            {
                if (_coyoteTimer > 0.0f)
                {
                    _coyoteTimer -= Time.deltaTime;
                }

                // fall timeout
                if (_fallTimeoutDelta >= 0.0f)
                {
                    _fallTimeoutDelta -= Time.deltaTime;
                }
                else
                {
                    // update animator if using character
                    if (_hasAnimator)
                    {
                        _animator.SetBool(_animIDFreeFall, true);
                    }
                }
            }

            // Execute Jump (supports Jump Buffer before landing + Coyote Time on ledges)
            if (_jumpBufferTimer > 0.0f && _coyoteTimer > 0.0f && _jumpTimeoutDelta <= 0.0f)
            {
                // the square root of H * -2 * G = how much velocity needed to reach desired height
                _verticalVelocity = Mathf.Sqrt(effectiveJumpHeight * -2f * effectiveGravity);
                _jumpBufferTimer = 0.0f;
                _coyoteTimer = 0.0f;
                _jumpGraceTimer = 0.12f;
                _jumpTimeoutDelta = JumpTimeout;
                Grounded = false;

                // update animator if using character
                if (_hasAnimator)
                {
                    _animator.SetBool(_animIDGrounded, false);
                    _animator.SetBool(_animIDFreeFall, false);
                    _animator.SetBool(_animIDJump, true);
                }
            }

            // apply gravity over time if under terminal (multiply by delta time twice to linearly speed up over time)
            if (_verticalVelocity < effectiveTerminalVelocity)
            {
                _verticalVelocity += effectiveGravity * Time.deltaTime;
            }
        }


        private static float ClampAngle(float lfAngle, float lfMin, float lfMax)
        {
            if (lfAngle < -360f) lfAngle += 360f;
            if (lfAngle > 360f) lfAngle -= 360f;
            return Mathf.Clamp(lfAngle, lfMin, lfMax);
        }

        private void OnDrawGizmosSelected()
        {
            Color transparentGreen = new Color(0.0f, 1.0f, 0.0f, 0.35f);
            Color transparentRed = new Color(1.0f, 0.0f, 0.0f, 0.35f);

            if (Grounded) Gizmos.color = transparentGreen;
            else Gizmos.color = transparentRed;

            // when selected, draw a gizmo in the position of, and matching radius of, the grounded collider
            Gizmos.DrawSphere(
                new Vector3(transform.position.x, transform.position.y - GroundedOffset, transform.position.z),
                GroundedRadius);
        }

        private void OnFootstep(AnimationEvent animationEvent)
        {
            if (animationEvent.animatorClipInfo.weight > 0.5f)
            {

                if (AudioFootsteps != null)
                    AudioFootsteps.Play();
                if (AudioFoley != null)
                    AudioFoley.Play();
            }
        }

        private void OnLand(AnimationEvent animationEvent)
        {
            if (animationEvent.animatorClipInfo.weight > 0.5f)
            {
                if (LandingAudio != null)
                    LandingAudio.Play();

            }
        }
    }
}