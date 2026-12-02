using System.Collections;
using System.Collections.Generic;
using Unity.Netcode;
using Unity.Netcode.Components;
using UnityEngine;
using UnityEngine.InputSystem;

public class GameFlowManager : NetworkBehaviour
{
    public static GameFlowManager Instance { get; private set; }

    // 게임을 시작한 적이 있는지
    public NetworkVariable<bool> HasGameStarted =
        new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

    // 현재 게임이 진행 중인지
    public NetworkVariable<bool> IsGameInProgress =
        new NetworkVariable<bool>(
            false,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server
        );

    [Header("기존 매니저")]
    [SerializeField] private RoleManager roleManager;
    [SerializeField] private GameTimeManager gameTimeManager;
    [SerializeField] private GameCheckManager gameCheckManager;

    [Header("게임 시작 후 필드 위치")]
    [SerializeField] private Transform[] fieldSpawnPoints;

    [Header("블라인드 드롭 위치")]
    [SerializeField] private Transform[] blindDropSpawnPoints;

    [Header("자동 시작 (대기 씬에서 넘어왔을 때)")]
    [SerializeField] private bool autoStartFromWaitingRoom = true;
    [SerializeField] private float autoStartMinDelay = 1f;   // Game 씬 로드 후 최소 대기 시간
    [SerializeField] private float autoStartMaxWait = 10f;   // 느린 클라이언트를 기다리는 최대 시간

    private bool autoStartPending;
    private bool sceneLoadCompleted;
    private float autoStartTimer;

    [Header("화면 전환(페이드)")]
    [SerializeField] private float startFadeDuration = 1f;  // 게임 시작 시 암전 시간
    [SerializeField] private float fadeDuration = 0.5f;     // 드롭 입장/복귀 시 암전 시간

    private int lastHandledPhase =
        GameTimeManager.PhaseWaiting;

    // 게임 시작 연출이 진행 중인지 (Z를 연타해도 한 번만 시작되게)
    private bool isStarting;

    // 지금 플레이어들이 블라인드 드롭 장소에 있는지 (복귀를 한 번만 실행하기 위함)
    private bool isInBlindDrop;

    private struct ReturnPoint
    {
        public Vector3 position;
        public Quaternion rotation;

        public ReturnPoint(
            Vector3 position,
            Quaternion rotation)
        {
            this.position = position;
            this.rotation = rotation;
        }
    }

    private readonly Dictionary<ulong, ReturnPoint> returnPoints =
        new Dictionary<ulong, ReturnPoint>();

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogError(
                "[GameFlow] GameFlowManager가 중복으로 존재합니다."
            );
            return;
        }

        Instance = this;

        if (roleManager == null)
            roleManager = GetComponent<RoleManager>();
    }

    public override void OnNetworkSpawn()
    {
        if (!IsServer)
            return;

        HasGameStarted.Value = false;
        IsGameInProgress.Value = false;

        lastHandledPhase = GameTimeManager.PhaseWaiting;

        sceneLoadCompleted = false;
        autoStartTimer = 0f;

        // 대기 씬에서 시작해서 넘어온 경우에만 자동 시작 (Game 씬만 단독 실행하면 기존처럼 Z로 시작)
        autoStartPending =
            autoStartFromWaitingRoom &&
            MultiplayerSessionManager.Instance != null &&
            MultiplayerSessionManager.Instance.ConsumeGameplayStartRequest();

        if (autoStartPending && NetworkManager.SceneManager != null)
            NetworkManager.SceneManager.OnLoadEventCompleted += OnSceneLoadEventCompleted;
    }

    public override void OnNetworkDespawn()
    {
        if (NetworkManager != null && NetworkManager.SceneManager != null)
            NetworkManager.SceneManager.OnLoadEventCompleted -= OnSceneLoadEventCompleted;

        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        if (!IsSpawned || !IsServer)
            return;

        // 호스트만 Z로 시작
        if (!HasGameStarted.Value)
        {
            if (autoStartPending && !isStarting)
                UpdateAutoStart();

            if (!isStarting &&
                Keyboard.current != null &&
                Keyboard.current.zKey.wasPressedThisFrame)
            {
                StartGame();
            }

            return;
        }

        if (!IsGameInProgress.Value)
            return;

        // 승패가 결정되면 게임 종료
        if (gameCheckManager != null &&
            gameCheckManager.result.Value != GameResult.None)
        {
            EndGameFromResult();
            return;
        }

        if (gameTimeManager == null)
            return;

        int phase = gameTimeManager.currentPhase.Value;

        if (phase == lastHandledPhase)
            return;

        lastHandledPhase = phase;

        HandlePhaseChanged(phase);
    }

    // =========================================================
    // 게임 시작
    // =========================================================

    private void OnSceneLoadEventCompleted(
    string sceneName,
    UnityEngine.SceneManagement.LoadSceneMode loadSceneMode,
    List<ulong> clientsCompleted,
    List<ulong> clientsTimedOut)
    {
        sceneLoadCompleted = true;
    }

    private void UpdateAutoStart()
    {
        autoStartTimer += Time.deltaTime;

        if (autoStartTimer < autoStartMinDelay)
            return;

        // 혼자(호스트만)면 기다릴 클라이언트가 없다
        bool loaded =
            sceneLoadCompleted ||
            NetworkManager.ConnectedClientsList.Count <= 1;

        // 모든 클라이언트의 씬 로드를 기다린다 (너무 오래 걸리면 시간 초과 후 진행)
        if (!loaded && autoStartTimer < autoStartMaxWait)
            return;

        if (!AllPlayersSpawned())
        {
            if (autoStartTimer > autoStartMaxWait + 10f)
            {
                autoStartPending = false;
                FadeClientRpc(false, fadeDuration);   // 검은 화면이 남지 않도록 복구
                Debug.LogError("[GameFlow] 자동 시작 실패: 플레이어가 모두 스폰되지 않았습니다. Z로 직접 시작하세요.");
            }

            return;
        }

        autoStartPending = false;
        StartGame();
    }

    private bool AllPlayersSpawned()
    {
        if (NetworkManager.ConnectedClientsList.Count == 0)
            return false;

        foreach (NetworkClient client in NetworkManager.ConnectedClientsList)
        {
            if (client.PlayerObject == null || !client.PlayerObject.IsSpawned)
                return false;
        }

        return true;
    }

    private void StartGame()
    {
        if (!IsServer || HasGameStarted.Value || isStarting)
            return;

        if (!ValidateSetup())
            return;

        StartCoroutine(StartGameRoutine());
    }

    // 화면을 검게 덮고 → 역할 배정 + 필드로 이동 → (역할 표시 후 RoleManager가 화면을 밝힘)
    private IEnumerator StartGameRoutine()
    {
        isStarting = true;

        // 1) 모든 플레이어 화면 암전 (대기 씬에서 이미 검은 화면으로 넘어왔다면 기다리지 않는다)
        float fadeWait =
            (FadeManager.Instance != null && FadeManager.Instance.IsBlack)
                ? 0f
                : startFadeDuration;

        FadeClientRpc(true, fadeWait);
        yield return new WaitForSeconds(fadeWait);

        // 2) 이전 결과 초기화 + 역할 배정
        gameCheckManager.ResetResultServer();
        roleManager.AssignRoles();

        if (!roleManager.RolesAssigned)
        {
            Debug.LogError(
                "[GameFlow] 역할 배정에 실패했습니다."
            );

            // 암전 상태로 멈추지 않도록 화면 복구
            FadeClientRpc(false, startFadeDuration);
            isStarting = false;
            yield break;
        }

        HasGameStarted.Value = true;
        IsGameInProgress.Value = true;

        lastHandledPhase = GameTimeManager.PhaseDay1Field;

        // 3) 모든 플레이어를 필드로 이동 (화면이 검은 동안)
        MovePlayersToSpawnPoints(
            fieldSpawnPoints,
            false,
            false
        );

        // 4) 타이머 시작
        gameTimeManager.StartGameTimer();

        isStarting = false;

        Debug.Log(
            "[GameFlow] 게임 시작: 1일차 필드 탐색 및 미션"
        );
    }

    private bool ValidateSetup()
    {
        if (roleManager == null ||
            gameTimeManager == null ||
            gameCheckManager == null)
        {
            Debug.LogError(
                "[GameFlow] 기존 매니저 참조가 누락되었습니다."
            );
            return false;
        }

        if (!roleManager.IsSpawned ||
            !gameTimeManager.IsSpawned ||
            !gameCheckManager.IsSpawned)
        {
            Debug.LogError(
                "[GameFlow] 매니저의 NetworkObject가 스폰되지 않았습니다."
            );
            return false;
        }

        if (!HasAnySpawnPoint(fieldSpawnPoints) ||
            !HasAnySpawnPoint(blindDropSpawnPoints))
        {
            Debug.LogError(
                "[GameFlow] 필드 또는 드롭 위치를 설정해 주세요."
            );
            return false;
        }

        if (NetworkManager.Singleton == null)
            return false;

        if (NetworkManager.Singleton.ConnectedClientsIds.Count == 0)
        {
            Debug.LogError("[GameFlow] 접속한 플레이어가 없습니다.");
            return false;
        }

        // 모든 접속자의 플레이어 오브젝트 확인
        foreach (NetworkClient client in
                 NetworkManager.Singleton.ConnectedClientsList)
        {
            if (client.PlayerObject == null)
            {
                Debug.LogError(
                    $"[GameFlow] Client {client.ClientId}의 " +
                    "PlayerObject가 없습니다."
                );
                return false;
            }

            PlayerStateList state =
                client.PlayerObject.GetComponent<PlayerStateList>();

            PlayerMovementLock movementLock =
                client.PlayerObject.GetComponent<PlayerMovementLock>();

            if (state == null || movementLock == null)
            {
                Debug.LogError(
                    $"[GameFlow] Client {client.ClientId}의 " +
                    "PlayerStateList 또는 PlayerMovementLock이 없습니다."
                );
                return false;
            }
        }

        return true;
    }

    // =========================================================
    // 단계 전환
    // =========================================================

    private void HandlePhaseChanged(int phase)
    {
        switch (phase)
        {
            case GameTimeManager.PhaseDay1Drop:
                StartCoroutine(StartBlindDropRoutine());
                Debug.Log("[GameFlow] 1일차 드롭 시작");
                break;

            case GameTimeManager.PhaseDay2Field:
                StartCoroutine(EndBlindDropRoutine());
                Debug.Log("[GameFlow] 2일차 필드 시작");
                break;

            case GameTimeManager.PhaseDay2Drop:
                StartCoroutine(StartBlindDropRoutine());
                Debug.Log("[GameFlow] 2일차 드롭 시작");
                break;

            case GameTimeManager.PhaseDay3Field:
                StartCoroutine(EndBlindDropRoutine());
                Debug.Log("[GameFlow] 3일차 필드 시작");
                break;

            case GameTimeManager.PhaseDay4Final:
                // 드롭 구간 바로 뒤에 최종 일차가 오는 일차 설정이면 여기서 복귀시킨다
                if (isInBlindDrop)
                    StartCoroutine(EndBlindDropRoutine());

                Debug.Log("[GameFlow] 4일차 최종 진행 시작");
                break;

            case GameTimeManager.PhaseFinished:
                IsGameInProgress.Value = false;
                BlindDropManager.Instance?.ServerEndBlindDrop();
                LockAllPlayers(true);

                // 제한 시간까지 승패가 나지 않았으면 조커 팀 승리
                gameCheckManager?.ServerEndByTimeout();

                Debug.Log("[GameFlow] 게임 시간 종료");
                break;
        }
    }

    // 필드 → 블라인드 드롭 장소
    // 순서: 위치 저장 + 잠금 → 암전 → 이동 → 화면 밝힘 → 드롭 진행 시작
    private IEnumerator StartBlindDropRoutine()
    {
        isInBlindDrop = true;

        returnPoints.Clear();

        List<NetworkObject> movers = new List<NetworkObject>();

        foreach (NetworkClient client in
                 NetworkManager.Singleton.ConnectedClientsList)
        {
            NetworkObject playerObject = client.PlayerObject;

            if (playerObject == null)
                continue;

            PlayerStateList state =
                playerObject.GetComponent<PlayerStateList>();

            // 생존자만 이동
            if (state == null || !state.isAlive.Value)
                continue;

            // 미니게임 전 위치를 저장
            returnPoints[playerObject.OwnerClientId] =
                new ReturnPoint(
                    playerObject.transform.position,
                    playerObject.transform.rotation
                );

            // 암전되는 동안 움직이지 못하게 먼저 잠금
            PlayerMovementLock movementLock =
                playerObject.GetComponent<PlayerMovementLock>();

            if (movementLock != null)
                movementLock.SetLockedServer(true);

            movers.Add(playerObject);
        }

        // 화면 암전
        FadeClientRpc(true, fadeDuration);
        yield return new WaitForSeconds(fadeDuration);

        // 암전 중 게임이 끝났다면 중단
        if (!IsGameInProgress.Value)
        {
            FadeClientRpc(false, fadeDuration);
            yield break;
        }

        // 드롭 장소로 이동
        int spawnIndex = 0;

        foreach (NetworkObject playerObject in movers)
        {
            if (playerObject == null)
                continue;

            Transform target =
                PickSpawnPoint(blindDropSpawnPoints, spawnIndex);

            if (target == null)
                continue;

            TeleportPlayer(
                playerObject,
                target.position,
                target.rotation
            );

            spawnIndex++;
        }

        // 화면 밝힘 + 드롭 진행 시작
        FadeClientRpc(false, fadeDuration);

        BlindDropManager.Instance?.ServerBeginBlindDrop(
            gameTimeManager.currentDay.Value
        );
    }

    // 블라인드 드롭 장소 → 필드 (다음 일차 시작)
    // 순서: 암전 → 드롭 정리 + 복귀 + 잠금 해제 → 화면 밝힘
    private IEnumerator EndBlindDropRoutine()
    {
        // 드롭 중이 아니면(이미 복귀했거나 드롭이 없던 일차) 아무것도 하지 않는다
        if (!isInBlindDrop)
            yield break;

        isInBlindDrop = false;

        FadeClientRpc(true, fadeDuration);
        yield return new WaitForSeconds(fadeDuration);

        // 암전 중 게임이 끝났다면 잠금을 풀지 않고 중단
        if (!IsGameInProgress.Value)
        {
            FadeClientRpc(false, fadeDuration);
            yield break;
        }

        // 블라인드 드롭에서 등급이 0 이하가 된 플레이어는 일차가 넘어가는 지금 사망 처리한다.
        // (ServerEndBlindDrop이 대기 목록을 비우므로 반드시 그보다 먼저 호출)
        BlindDropManager.Instance?.ServerApplyPendingDeaths();

        // 사망으로 게임이 끝났다면(남은 시민 부족 등) 복귀시키지 않고 중단.
        // 이후 처리는 Update의 EndGameFromResult가 담당한다.
        if (gameCheckManager != null &&
            gameCheckManager.result.Value != GameResult.None)
        {
            FadeClientRpc(false, fadeDuration);
            yield break;
        }

        // 드롭 UI / 대사 정리 (화면이 검은 동안 처리)
        BlindDropManager.Instance?.ServerEndBlindDrop();

        foreach (NetworkClient client in
                 NetworkManager.Singleton.ConnectedClientsList)
        {
            NetworkObject playerObject = client.PlayerObject;

            if (playerObject == null)
                continue;

            // 드롭 장소로 이동했던 플레이어(returnPoints에 저장된 사람)만 복귀.
            // 드롭 중 등급 0 이하로 방금 사망한 플레이어도 함께 돌아간다.
            ulong clientId = playerObject.OwnerClientId;

            if (!returnPoints.TryGetValue(
                    clientId,
                    out ReturnPoint savedPoint))
            {
                continue;
            }

            TeleportPlayer(
                playerObject,
                savedPoint.position,
                savedPoint.rotation
            );

            PlayerMovementLock movementLock =
                playerObject.GetComponent<PlayerMovementLock>();

            if (movementLock != null)
                movementLock.SetLockedServer(false);
        }

        returnPoints.Clear();

        FadeClientRpc(false, fadeDuration);
    }

    private void MovePlayersToSpawnPoints(
        Transform[] spawnPoints,
        bool aliveOnly,
        bool lockMovement)
    {
        int spawnIndex = 0;

        foreach (NetworkClient client in
                 NetworkManager.Singleton.ConnectedClientsList)
        {
            NetworkObject playerObject = client.PlayerObject;

            if (playerObject == null)
                continue;

            PlayerStateList state =
                playerObject.GetComponent<PlayerStateList>();

            if (aliveOnly &&
                (state == null || !state.isAlive.Value))
            {
                continue;
            }

            Transform target =
                PickSpawnPoint(spawnPoints, spawnIndex);

            if (target == null)
                continue;

            TeleportPlayer(
                playerObject,
                target.position,
                target.rotation
            );

            PlayerMovementLock movementLock =
                playerObject.GetComponent<PlayerMovementLock>();

            if (movementLock != null)
                movementLock.SetLockedServer(lockMovement);

            spawnIndex++;
        }
    }

    // =========================================================
    // 페이드 / 순간이동 RPC
    // =========================================================

    // 모든 플레이어 화면을 어둡게(true) 또는 밝게(false)
    [Rpc(SendTo.ClientsAndHost)]
    private void FadeClientRpc(bool toBlack, float duration)
    {
        if (FadeManager.Instance == null)
            return;

        if (toBlack)
            FadeManager.Instance.FadeOut(duration);
        else
            FadeManager.Instance.FadeIn(duration);
    }

    private void TeleportPlayer(
        NetworkObject playerObject,
        Vector3 position,
        Quaternion rotation)
    {
        if (!IsServer || playerObject == null)
            return;

        // 해당 플레이어를 소유한 클라이언트에 순간이동 요청
        TeleportPlayerClientRpc(
            new NetworkObjectReference(playerObject),
            position,
            rotation,
            playerObject.transform.localScale,
            new ClientRpcParams
            {
                Send = new ClientRpcSendParams
                {
                    TargetClientIds = new ulong[]
                    {
                    playerObject.OwnerClientId
                    }
                }
            }
        );
    }

    [ClientRpc]
    private void TeleportPlayerClientRpc(
        NetworkObjectReference playerReference,
        Vector3 position,
        Quaternion rotation,
        Vector3 scale,
        ClientRpcParams rpcParams = default)
    {
        if (!playerReference.TryGet(out NetworkObject playerObject))
        {
            Debug.LogWarning(
                "[GameFlow] 순간이동할 플레이어를 찾지 못했습니다."
            );
            return;
        }

        // 실제 소유자만 순간이동 처리
        if (!playerObject.IsOwner)
            return;

        NetworkTransform networkTransform =
            playerObject.GetComponent<NetworkTransform>();

        if (networkTransform == null)
        {
            Debug.LogError(
                "[GameFlow] 플레이어의 NetworkTransform이 없습니다."
            );
            return;
        }

        // CharacterController 프리팹: CC를 잠시 끄고 이동해야 옛 위치로 되돌아가지 않는다.
        // (NetworkTransform.Teleport까지 TeleportTo 안에서 함께 처리한다)
        PlayerControlForNetwork ccControl =
            playerObject.GetComponent<PlayerControlForNetwork>();

        if (ccControl != null)
        {
            ccControl.TeleportTo(position, rotation);
            return;
        }

        // (이전 Rigidbody 프리팹 방식 - 유지)
        PlayerControlRigid rigidControl =
        playerObject.GetComponent<PlayerControlRigid>();

        if (rigidControl != null)
            rigidControl.ResetPhysicsAt(position, rotation);

        networkTransform.Teleport(
            position,
            rotation,
            scale
        );

        Debug.Log(
            $"[GameFlow] 플레이어 순간이동 완료: " +
            $"ClientId={playerObject.OwnerClientId}"
        );
    }


    private void LockAllPlayers(bool locked)
    {
        foreach (NetworkClient client in
                 NetworkManager.Singleton.ConnectedClientsList)
        {
            if (client.PlayerObject == null)
                continue;

            PlayerMovementLock movementLock =
                client.PlayerObject.GetComponent<PlayerMovementLock>();

            if (movementLock != null)
                movementLock.SetLockedServer(locked);
        }
    }

    private Transform PickSpawnPoint(
        Transform[] points,
        int startIndex)
    {
        if (points == null || points.Length == 0)
            return null;

        for (int i = 0; i < points.Length; i++)
        {
            int index = (startIndex + i) % points.Length;

            if (points[index] != null)
                return points[index];
        }

        return null;
    }

    private bool HasAnySpawnPoint(Transform[] points)
    {
        if (points == null)
            return false;

        foreach (Transform point in points)
        {
            if (point != null)
                return true;
        }

        return false;
    }

    private void EndGameFromResult()
    {
        IsGameInProgress.Value = false;

        gameTimeManager.FinishGameTimer();
        BlindDropManager.Instance?.ServerEndBlindDrop();
        // 결과 확정 후 추가 행동 방지
        LockAllPlayers(true);

        Debug.Log(
            $"[GameFlow] 게임 종료: {gameCheckManager.result.Value}"
        );
    }
}