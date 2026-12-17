using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

namespace StarterAssets
{
	public class StarterAssetsInputs : MonoBehaviour
	{
		[Header("Input System Action Asset")]
		[SerializeField] private InputActionAsset inputActions;

		[Header("Character Input Values")]
		public Vector2 move;
		public Vector2 look;
		public bool jump;
		public bool sprint;
		public bool dash;

		public bool fire;
		public bool mageFire;

		[Header("Movement Settings")]
		public bool analogMovement;

		[Header("Mouse Cursor Settings")]
		public bool cursorLocked = false;
		public bool cursorInputForLook = true;

		[Header("PC / WebGL Controls")]
		[Tooltip("Di PC/WebGL, rotasi kamera mouse hanya aktif jika Klik Kanan ditahan.")]
		public bool requireRightClickToLook = true;

		[Header("Virtual Joystick Settings")]
		[Tooltip("Sensitivitas rotasi kamera UI Joystick saat dites di PC/Editor (Rekomendasi: 0.001 - 0.01)")]
		public float pcVirtualLookSensitivity = 0.001f;

		[Tooltip("Sensitivitas rotasi kamera UI Joystick di HP Android (Rekomendasi: 0.1 - 0.5)")]
		public float mobileVirtualLookSensitivity = 0.001f;

		private Vector2 _rawVirtualLook;
		private bool _isVirtualLookActive = false;

#if ENABLE_INPUT_SYSTEM
		private PlayerInput _playerInput;
		private InputActionAsset _runtimeActions;
		private InputActionMap _playerMap;
		private InputAction _moveAction;
		private InputAction _lookAction;
		private InputAction _jumpAction;
		private InputAction _sprintAction;
		private InputAction _fireAction;
		private InputAction _mageFireAction;

		private bool IsCurrentDeviceMouse
		{
			get
			{
				if (_playerInput != null && _playerInput.enabled)
					return _playerInput.currentControlScheme == "KeyboardMouse";
				return !Application.isMobilePlatform && Mouse.current != null;
			}
		}

		private void Awake()
		{
			_playerInput = GetComponent<PlayerInput>();
			if (inputActions == null && _playerInput != null)
			{
				inputActions = _playerInput.actions;
			}

			// Disable PlayerInput's exclusive single-scheme device pairing so Keyboard, Mouse,
			// Hardware Gamepad, and Mobile OnScreenStick/OnScreenButton work simultaneously.
			if (_playerInput != null)
			{
				_playerInput.uiInputModule = null;
				_playerInput.enabled = false;
			}

			InitializeInputActions();
		}

		private void OnEnable()
		{
			if (_playerMap == null)
			{
				InitializeInputActions();
			}

			if (_playerMap != null)
			{
				_playerMap.Enable();
			}
		}

		private void OnDisable()
		{
			if (_playerMap != null)
			{
				_playerMap.Disable();
			}
		}

		private void OnDestroy()
		{
			UnsubscribeInputActions();
			if (_runtimeActions != null)
			{
				Destroy(_runtimeActions);
				_runtimeActions = null;
			}
		}

		private void InitializeInputActions()
		{
			if (inputActions == null) return;
			if (_runtimeActions != null) return;

			_runtimeActions = Instantiate(inputActions);
			_playerMap = _runtimeActions.FindActionMap("Player", false);
			if (_playerMap == null) return;

			_moveAction = _playerMap.FindAction("Move", false);
			_lookAction = _playerMap.FindAction("Look", false);
			_jumpAction = _playerMap.FindAction("Jump", false);
			_sprintAction = _playerMap.FindAction("Sprint", false);
			_fireAction = _playerMap.FindAction("Fire", false);
			_mageFireAction = _playerMap.FindAction("MageFire", false);

			if (_moveAction != null)
			{
				_moveAction.performed += OnMovePerformed;
				_moveAction.canceled += OnMoveCanceled;
			}
			if (_lookAction != null)
			{
				_lookAction.performed += OnLookPerformed;
				_lookAction.canceled += OnLookCanceled;
			}
			if (_jumpAction != null)
			{
				_jumpAction.performed += OnJumpPerformed;
			}
			if (_sprintAction != null)
			{
				_sprintAction.performed += OnSprintPerformed;
				_sprintAction.canceled += OnSprintCanceled;
			}
			if (_fireAction != null)
			{
				_fireAction.performed += OnFirePerformed;
			}
			if (_mageFireAction != null)
			{
				_mageFireAction.performed += OnMageFirePerformed;
			}
		}

		private void UnsubscribeInputActions()
		{
			if (_moveAction != null)
			{
				_moveAction.performed -= OnMovePerformed;
				_moveAction.canceled -= OnMoveCanceled;
			}
			if (_lookAction != null)
			{
				_lookAction.performed -= OnLookPerformed;
				_lookAction.canceled -= OnLookCanceled;
			}
			if (_jumpAction != null)
			{
				_jumpAction.performed -= OnJumpPerformed;
			}
			if (_sprintAction != null)
			{
				_sprintAction.performed -= OnSprintPerformed;
				_sprintAction.canceled -= OnSprintCanceled;
			}
			if (_fireAction != null)
			{
				_fireAction.performed -= OnFirePerformed;
			}
			if (_mageFireAction != null)
			{
				_mageFireAction.performed -= OnMageFirePerformed;
			}
		}

		private void OnMovePerformed(InputAction.CallbackContext ctx)
		{
			MoveInput(ctx.ReadValue<Vector2>());
		}

		private void OnMoveCanceled(InputAction.CallbackContext ctx)
		{
			MoveInput(Vector2.zero);
		}

		private void OnLookPerformed(InputAction.CallbackContext ctx)
		{
			if (!cursorInputForLook) return;
			Vector2 incomingLook = ctx.ReadValue<Vector2>();

			if (!Application.isMobilePlatform && requireRightClickToLook && ctx.control?.device is Mouse)
			{
				if (_isVirtualLookActive) return;
				bool isRightClickPressed = Mouse.current != null && Mouse.current.rightButton.isPressed;
				LookInput(isRightClickPressed ? incomingLook : Vector2.zero);
				return;
			}

			LookInput(incomingLook);
		}

		private void OnLookCanceled(InputAction.CallbackContext ctx)
		{
			if (!_isVirtualLookActive)
			{
				LookInput(Vector2.zero);
			}
		}

		private void OnJumpPerformed(InputAction.CallbackContext ctx)
		{
			JumpInput(true);
		}

		private void OnSprintPerformed(InputAction.CallbackContext ctx)
		{
			SprintInput(true);
			DashInput(true);
		}

		private void OnSprintCanceled(InputAction.CallbackContext ctx)
		{
			SprintInput(false);
		}

		private void OnFirePerformed(InputAction.CallbackContext ctx)
		{
			bool triggeredByMouse = ctx.control?.device is Mouse;
			if (triggeredByMouse && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject())
			{
				return;
			}
			FireInput(true);
		}

		private void OnMageFirePerformed(InputAction.CallbackContext ctx)
		{
			MageFireInput(true);
		}
#endif

		private void LateUpdate()
		{
			if (_isVirtualLookActive)
			{
#if ENABLE_INPUT_SYSTEM
				float scale = IsCurrentDeviceMouse ? pcVirtualLookSensitivity : mobileVirtualLookSensitivity;
#else
				float scale = pcVirtualLookSensitivity;
#endif
				LookInput(_rawVirtualLook * scale);
				return;
			}

			// Di PC / WebGL / Unity Editor: Rotasi kamera mouse HANYA aktif jika Klik Kanan ditahan
			if (!Application.isMobilePlatform && requireRightClickToLook && cursorInputForLook)
			{
				bool isRightClickPressed = Mouse.current != null && Mouse.current.rightButton.isPressed;
				if (!isRightClickPressed)
				{
					SetCursorState(false);
					look = Vector2.zero;
				}
				else
				{
					SetCursorState(true);
				}
			}
		}

#if ENABLE_INPUT_SYSTEM
		public void OnMove(InputValue value)
		{
			MoveInput(value.Get<Vector2>());
		}

		public void OnLook(InputValue value)
		{
			if (cursorInputForLook)
			{
				Vector2 incomingLook = value.Get<Vector2>();

				if (!Application.isMobilePlatform && requireRightClickToLook)
				{
					if (_isVirtualLookActive) return;

					bool isRightClickPressed = Mouse.current != null && Mouse.current.rightButton.isPressed;
					LookInput(isRightClickPressed ? incomingLook : Vector2.zero);
					return;
				}

				LookInput(incomingLook);
			}
		}

		public void OnJump(InputValue value)
		{
			if (value.isPressed) JumpInput(true);
		}

		public void OnSprint(InputValue value)
		{
			SprintInput(value.isPressed);
			if (value.isPressed) DashInput(true);
		}

		public void OnDash(InputValue value)
		{
			DashInput(value.isPressed);
		}

		public void OnFire(InputValue value)
		{
			if (!value.isPressed) return;
			FireInput(true);
		}

		public void OnMageFire(InputValue value)
		{
			if (value.isPressed) MageFireInput(true);
		}
#endif

		public void MoveInput(Vector2 newMoveDirection)
		{
			move = newMoveDirection;
		}

		public void LookInput(Vector2 newLookDirection)
		{
			look = newLookDirection;
		}

		public void VirtualLookInput(Vector2 virtualLookDirection)
		{
			_rawVirtualLook = virtualLookDirection;
			_isVirtualLookActive = virtualLookDirection.sqrMagnitude > 0.001f;
			if (_isVirtualLookActive)
			{
#if ENABLE_INPUT_SYSTEM
				float scale = IsCurrentDeviceMouse ? pcVirtualLookSensitivity : mobileVirtualLookSensitivity;
#else
				float scale = pcVirtualLookSensitivity;
#endif
				LookInput(virtualLookDirection * scale);
			}
			else
			{
				LookInput(Vector2.zero);
			}
		}

		public void JumpInput(bool newJumpState)
		{
			jump = newJumpState;
		}

		public void SprintInput(bool newSprintState)
		{
			sprint = newSprintState;
		}

		public void DashInput(bool newDashState)
		{
			dash = newDashState;
		}

		private void OnApplicationFocus(bool hasFocus)
		{
			SetCursorState(cursorLocked);
		}

		public void SetCursorState(bool newState)
		{
			Cursor.lockState = newState ? CursorLockMode.Locked : CursorLockMode.None;
			Cursor.visible = !newState;
		}

		public void FireInput(bool newFireState)
		{
			fire = newFireState;
		}

		public void MageFireInput(bool newMageFireState)
		{
			mageFire = newMageFireState;
		}
	}
}
