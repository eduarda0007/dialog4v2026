using UnityEngine;
using UnityEngine.InputSystem;

// PlayerController usando o novo Input System (mapa "Player" no asset InputSystem_Actions.inputactions).
[RequireComponent(typeof(Rigidbody))]
public class PlayerController : MonoBehaviour
{
    [Header("Input (auto-detect PlayerInput or assign InputActionAsset)")]
    [Tooltip("Opcional: arraste aqui o InputActionAsset (Assets/InputSystem_Actions.inputactions).")]
    [SerializeField] private InputActionAsset inputActionsAsset;
    [Tooltip("Opcional: PlayerInput se presente no GameObject (recomendado).")]
    [SerializeField] private PlayerInput playerInputComponent;

    private const string ACTIONMAP_PLAYER = "Player";
    private const string ACTION_MOVE = "Move";
    private const string ACTION_SPRINT = "Sprint";
    private const string ACTION_JUMP = "Jump";

    [Header("Movement (physics)")]
    [SerializeField] private float moveForce = 10f;
    [SerializeField] private float torqueForce = 4f;
    [SerializeField] private float maxSpeed = 6f;
    [SerializeField] private float sprintMultiplier = 1.6f;

    [Header("Jump / Ground")]
    [SerializeField] private float jumpForce = 5f;
    [SerializeField] private LayerMask groundMask = ~0;
    [Tooltip("Distância usada para checar se está no chão (ajuste conforme escala da esfera).")]
    [SerializeField] private float groundCheckDistance = 0.55f;

    [Header("Camera")]
    [Tooltip("Se vazio, será usado Camera.main.")]
    [SerializeField] private Transform cameraTransform;

    // runtime
    private Rigidbody rb;
    private InputAction moveAction;
    private InputAction sprintAction;
    private InputAction jumpAction;

    private Vector2 moveInput = Vector2.zero;
    private bool sprinting = false;
    private bool jumpRequested = false;

    private SphereCollider sphereCollider;

    void Awake()
    {
        rb = GetComponent<Rigidbody>();
        sphereCollider = GetComponent<SphereCollider>();

        // cache camera
        if (cameraTransform == null && Camera.main != null)
            cameraTransform = Camera.main.transform;

        // auto-detect PlayerInput se não preenchido
        if (playerInputComponent == null)
            playerInputComponent = GetComponent<PlayerInput>();

        // bind actions
        InputActionMap map = null;

        if (playerInputComponent != null && playerInputComponent.actions != null)
        {
            map = playerInputComponent.actions.FindActionMap(ACTIONMAP_PLAYER, true);
        }
        else if (inputActionsAsset != null)
        {
            map = inputActionsAsset.FindActionMap(ACTIONMAP_PLAYER, true);
        }

        if (map == null)
        {
            Debug.LogWarning($"[PlayerController] Não encontrou ActionMap '{ACTIONMAP_PLAYER}'. Configure PlayerInput ou atribua o InputActionAsset.");
            return;
        }

        moveAction = map.FindAction(ACTION_MOVE, true);
        sprintAction = map.FindAction(ACTION_SPRINT, false);
        jumpAction = map.FindAction(ACTION_JUMP, false);
    }

    void OnEnable()
    {
        if (moveAction != null) moveAction.Enable();

        if (sprintAction != null)
        {
            sprintAction.Enable();
            sprintAction.performed += OnSprintPerformed;
            sprintAction.canceled += OnSprintCanceled;
        }

        if (jumpAction != null)
        {
            jumpAction.Enable();
            jumpAction.performed += OnJumpPerformed;
        }
    }

    void OnDisable()
    {
        if (moveAction != null) moveAction.Disable();

        if (sprintAction != null)
        {
            sprintAction.performed -= OnSprintPerformed;
            sprintAction.canceled -= OnSprintCanceled;
            sprintAction.Disable();
        }

        if (jumpAction != null)
        {
            jumpAction.performed -= OnJumpPerformed;
            jumpAction.Disable();
        }
    }

    void Update()
    {
        // Leitura segura do valor de movimento (em Update, aplicado no FixedUpdate)
        if (moveAction != null)
            moveInput = moveAction.ReadValue<Vector2>();
        else
        {
            // fallback mínimo (legacy input), apenas se necessário
            moveInput.x = UnityEngine.Input.GetAxis("Horizontal");
            moveInput.y = UnityEngine.Input.GetAxis("Vertical");
        }
    }

    void FixedUpdate()
    {
        float currentSprint = sprinting ? sprintMultiplier : 1f;
        Vector3 input3 = new Vector3(moveInput.x, 0f, moveInput.y);

        if (input3.sqrMagnitude > 0.0001f)
        {
            Vector3 worldInput = input3.normalized;
            if (cameraTransform != null)
            {
                Vector3 camForward = cameraTransform.forward;
                camForward.y = 0f;
                camForward.Normalize();
                Vector3 camRight = cameraTransform.right;
                camRight.y = 0f;
                camRight.Normalize();
                worldInput = camRight * input3.x + camForward * input3.z;
                worldInput.Normalize();
            }

            rb.AddForce(worldInput * (moveForce * currentSprint), ForceMode.Force);

            // torque para sensação de rolar (opcional)
            Vector3 torque = new Vector3(worldInput.z, 0f, -worldInput.x) * torqueForce * currentSprint;
            rb.AddTorque(torque, ForceMode.Force);
        }

        // limitar velocidade horizontal
        Vector3 horizontalVel = new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
        float speedLimit = maxSpeed * currentSprint;
        if (horizontalVel.magnitude > speedLimit)
        {
            Vector3 limited = horizontalVel.normalized * speedLimit;
            rb.linearVelocity = new Vector3(limited.x, rb.linearVelocity.y, limited.z);
        }

        // processar pulo requisitado
        if (jumpRequested)
        {
            if (IsGrounded())
            {
                rb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);
            }
            jumpRequested = false;
        }
    }

    private void OnSprintPerformed(InputAction.CallbackContext ctx)
    {
        sprinting = true;
    }

    private void OnSprintCanceled(InputAction.CallbackContext ctx)
    {
        sprinting = false;
    }

    private void OnJumpPerformed(InputAction.CallbackContext ctx)
    {
        // registramos pulo para aplicar no FixedUpdate (sincronizado com física)
        jumpRequested = true;
    }

    private bool IsGrounded()
    {
        // Tenta usar SphereCollider se existir para checagem mais precisa
        float radius = 0.45f;
        if (sphereCollider != null)
        {
            radius = sphereCollider.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.y, transform.lossyScale.z);
        }

        Vector3 origin = transform.position;
        float checkDist = groundCheckDistance;

        // SphereCast para robustez
        if (Physics.SphereCast(origin, radius * 0.9f, Vector3.down, out RaycastHit hit, checkDist, groundMask, QueryTriggerInteraction.Ignore))
            return true;

        // fallback: Raycast curto para baixo
        if (Physics.Raycast(origin, Vector3.down, checkDist, groundMask, QueryTriggerInteraction.Ignore))
            return true;

        return false;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.yellow;
        Gizmos.DrawLine(transform.position, transform.position + Vector3.down * groundCheckDistance);
        Gizmos.DrawWireSphere(transform.position + Vector3.down * groundCheckDistance, 0.05f);
    }
}

