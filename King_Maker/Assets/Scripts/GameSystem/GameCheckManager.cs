using Unity.Netcode;
using UnityEngine;
using System.Collections;
using System.Collections.Generic;

public enum GameResult
{
    None,
    CitizenWin,
    JokerWin
}

// 게임이 끝난 이유 (결과 화면에 표시)
public enum GameEndReason
{
    None,
    KingAchieved,        // K 등급 달성
    CitizensEliminated,  // 남은 시민이 기준 이하
    TimeOver             // 제한 시간 종료
}

public class GameCheckManager : NetworkBehaviour
{
    public static GameCheckManager Instance { get; private set; }



    [Header("Win Condition")]


    public NetworkVariable<GameResult> result = new NetworkVariable<GameResult>(GameResult.None, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    // 게임이 끝난 이유 (result보다 먼저 서버에서 값을 넣는다)
    public NetworkVariable<GameEndReason> endReason = new NetworkVariable<GameEndReason>(GameEndReason.None, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Server);

    // 대기 씬으로 돌아가기를 요청한 플레이어 (서버 전용)
    private readonly HashSet<ulong> returnRequests = new HashSet<ulong>();
    private bool isReturning;

    [SerializeField] private int kingGrade;
    [SerializeField] private int citizenLossCount;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogError(
                "[GameCheckManager] 중복된 GameCheckManager가 있습니다."
            );
            return;
        }

        Instance = this;
    }

    public override void OnNetworkSpawn()
    {
        result.OnValueChanged += OnResultChanged;
        endReason.OnValueChanged += OnEndReasonChanged;

        // 이미 결과가 나온 상태에서 접속한 경우를 위해 한 번 갱신
        GameResultUI.Instance?.Refresh();
    }

    public override void OnNetworkDespawn()
    {
        result.OnValueChanged -= OnResultChanged;
        endReason.OnValueChanged -= OnEndReasonChanged;

        if (Instance == this)
            Instance = null;
    }

    private void OnResultChanged(
        GameResult previousResult,
        GameResult newResult)
    {
        Debug.Log($"[GameCheckManager] 게임 결과: {newResult}");

        // 결과 화면 표시 (None이면 화면을 숨긴다)
        GameResultUI.Instance?.Refresh();
    }

    private void OnEndReasonChanged(
        GameEndReason previousReason,
        GameEndReason newReason)
    {
        // result와 reason이 도착하는 순서가 바뀔 수 있어서, 둘 중 어느 쪽이 와도 다시 그린다
        GameResultUI.Instance?.Refresh();
    }

    // GameFlowManager에서 새 게임 시작 시 호출
    public void ResetResultServer()
    {
        if (!IsServer)
            return;

        returnRequests.Clear();   // ← 추가
        endReason.Value = GameEndReason.None;
        result.Value = GameResult.None;

        Debug.Log("[GameCheckManager] 게임 결과 초기화");
    }

    // 킹 등급 달성 여부 확인
    public void CheckAllPlayersGrade()
    {
        if (!IsServer || !IsSpawned)
            return;

        if (result.Value != GameResult.None)
            return;

        if (NetworkManager.Singleton == null)
            return;

        foreach (NetworkClient client in
                 NetworkManager.Singleton.ConnectedClientsList)
        {
            if (client.PlayerObject == null)
                continue;

            PlayerStateList state =
                client.PlayerObject.GetComponent<PlayerStateList>();

            if (state == null)
                continue;

            // 사망한 플레이어는 승리 조건에서 제외
            if (!state.isAlive.Value)
                continue;

            Role role = state.role.Value;

            // 역할 미배정 플레이어 제외
            if (role == Role.None)
                continue;

            if (state.cardGrade.Value < kingGrade)
                continue;

            EndGame(
                state.role.Value == Role.Joker ? GameResult.JokerWin : GameResult.CitizenWin,
                GameEndReason.KingAchieved);
            return;
        }
    }

    public void CheckAllLife()
    {
        if (!IsServer) return;
        if (result.Value != GameResult.None) return;

        int currentAliveCount = 0;
        foreach (var client in NetworkManager.Singleton.ConnectedClientsList)
        {
            if (client.PlayerObject == null) continue;
            var state = client.PlayerObject.GetComponent<PlayerStateList>();

            if (state == null) continue;

            if (state.role.Value == Role.Citizen && state.isAlive.Value)
            {
                currentAliveCount++;
            }
        }

        if (currentAliveCount <= citizenLossCount)
        {
            EndGame(GameResult.JokerWin, GameEndReason.CitizensEliminated);

        }

    }

    // 제한 시간이 끝날 때까지 승패가 나지 않으면 조커 팀 승리 (GameFlowManager가 호출)
    public void ServerEndByTimeout()
    {
        if (!IsServer || result.Value != GameResult.None)
            return;

        EndGame(GameResult.JokerWin, GameEndReason.TimeOver);
    }


    private void EndGame(GameResult finalResult, GameEndReason reason)
    {
        if (!IsServer || result.Value != GameResult.None) return;

        endReason.Value = reason;
        result.Value = finalResult;
        MissionManager.Instance?.ServerEndDay();
    }

    // =========================================================
    // 게임 종료 후 대기 씬 복귀
    // =========================================================

    // GameResultUI의 버튼이 호출한다 (각 플레이어 PC에서)
    public void RequestReturnToWaitingRoom()
    {
        if (!IsSpawned)
            return;

        RequestReturnToWaitingRoomRpc();
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void RequestReturnToWaitingRoomRpc(RpcParams rpcParams = default)
    {
        // 게임이 끝난 뒤에만 받는다
        if (result.Value == GameResult.None || isReturning)
            return;

        ulong sender = rpcParams.Receive.SenderClientId;
        returnRequests.Add(sender);

        // 호스트가 눌렀으면 바로 이동
        bool hostPressed = sender == NetworkManager.ServerClientId;

        // 접속한 모든 플레이어가 눌렀어도 이동
        bool everyonePressed = true;
        foreach (ulong id in NetworkManager.ConnectedClientsIds)
        {
            if (!returnRequests.Contains(id))
            {
                everyonePressed = false;
                break;
            }
        }

        if (hostPressed || everyonePressed)
            StartCoroutine(ReturnToWaitingRoomRoutine());
    }

    private IEnumerator ReturnToWaitingRoomRoutine()
    {
        isReturning = true;

        if (MultiplayerSessionManager.Instance == null)
        {
            Debug.LogError("[GameCheckManager] MultiplayerSessionManager가 없습니다. MainMenu 씬에서 시작해 주세요.");
            isReturning = false;
            yield break;
        }

        // Game 씬 플레이어 제거 (대기 씬에서 PlayerSpawnManager가 새로 스폰한다)
        List<NetworkClient> clients = new List<NetworkClient>(NetworkManager.ConnectedClientsList);

        foreach (NetworkClient client in clients)
        {
            NetworkObject playerObject = client.PlayerObject;

            if (playerObject != null && playerObject.IsSpawned)
                playerObject.Despawn(true);
        }

        yield return null;

        MultiplayerSessionManager.Instance.ReturnToWaitingRoom();
    }
}