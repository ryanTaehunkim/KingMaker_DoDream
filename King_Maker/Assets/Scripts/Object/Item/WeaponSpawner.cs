using System;
using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using Random = UnityEngine.Random;

// 필드 단계가 시작될 때, 지정된 영역에 일차별 무기를 랜덤 생성한다.
// - 서버에서만 동작한다.
// - 씬에 배치된 NetworkObject에 붙여야 한다. (NetworkBehaviour)
// - 한 영역에는 아이템 하나만 생성되고, 한 번 쓴 영역은 이후 일차에서 제외된다.
public class WeaponSpawner : NetworkBehaviour
{
    [Serializable]
    public struct WeaponSpawnEntry
    {
        public NetworkObject prefab;   // NetworkPrefabs에 등록된 프리팹
        [Min(1)] public int day;       // 생성될 일차 (1~4)
        [Min(1)] public int count;     // 생성 개수
    }

    [Header("생성 설정")]
    [SerializeField] private List<WeaponSpawnEntry> entries = new List<WeaponSpawnEntry>();
    [SerializeField] private BoxCollider[] spawnAreas;

    [Header("바닥 보정")]
    [SerializeField] private LayerMask groundMask;                 // 비워두면 보정 없이 영역 내 위치 그대로 사용
    [SerializeField] private float groundCheckExtra = 1f;          // 영역 높이 아래로 추가 탐색 거리
    [SerializeField] private float groundOffset = 0.1f;            // 바닥에서 띄울 높이

    [Header("참조")]
    [SerializeField] private GameTimeManager gameTimeManager;

    // 이미 무기가 생성된 영역 인덱스 (서버 전용)
    private readonly HashSet<int> usedAreaIndices = new HashSet<int>();

    // =========================================================
    // Network
    // =========================================================

    public override void OnNetworkSpawn()
    {
        if (!IsServer)
            return;

        if (gameTimeManager == null)
        {
            Debug.LogError("[WeaponSpawner] GameTimeManager 참조가 없습니다.");
            return;
        }

        gameTimeManager.currentPhase.OnValueChanged += OnPhaseChanged;
    }

    public override void OnNetworkDespawn()
    {
        if (gameTimeManager != null)
            gameTimeManager.currentPhase.OnValueChanged -= OnPhaseChanged;
    }

    // =========================================================
    // Phase
    // =========================================================

    private void OnPhaseChanged(int previousPhase, int newPhase)
    {
        if (!TryGetDayFromFieldPhase(newPhase, out int day))
            return;

        // 새 게임의 시작이므로 사용 영역 기록 초기화
        if (day == 1)
            usedAreaIndices.Clear();

        SpawnForDay(day);
    }

    // 필드 단계일 때만 일차를 반환한다. (드롭/대기/종료 단계는 false)
    private bool TryGetDayFromFieldPhase(int phase, out int day)
    {
        switch (phase)
        {
            case GameTimeManager.PhaseDay1Field: day = 1; return true;
            case GameTimeManager.PhaseDay2Field: day = 2; return true;
            case GameTimeManager.PhaseDay3Field: day = 3; return true;
            case GameTimeManager.PhaseDay4Final: day = 4; return true;
            default: day = 0; return false;
        }
    }

    // =========================================================
    // Spawn
    // =========================================================

    private void SpawnForDay(int day)
    {
        if (spawnAreas == null || spawnAreas.Length == 0)
        {
            Debug.LogWarning("[WeaponSpawner] 생성 영역이 없습니다.");
            return;
        }

        List<int> availableAreas = BuildShuffledAvailableAreas();

        foreach (WeaponSpawnEntry entry in entries)
        {
            if (entry.day != day || entry.prefab == null)
                continue;

            for (int i = 0; i < entry.count; i++)
            {
                if (availableAreas.Count == 0)
                {
                    Debug.LogWarning(
                        $"[WeaponSpawner] {day}일차: 남은 영역이 부족해 " +
                        $"'{entry.prefab.name}' 일부를 생성하지 못했습니다."
                    );
                    return;
                }

                // 셔플된 목록의 끝에서 하나 꺼낸다
                int last = availableAreas.Count - 1;
                int areaIndex = availableAreas[last];
                availableAreas.RemoveAt(last);

                if (spawnAreas[areaIndex] == null)
                {
                    i--; // 비어 있는 슬롯이면 다른 영역으로 재시도
                    continue;
                }

                SpawnAt(entry.prefab, spawnAreas[areaIndex]);
                usedAreaIndices.Add(areaIndex);
            }
        }
    }

    // 아직 쓰지 않은 영역을 Fisher-Yates로 섞어서 반환
    private List<int> BuildShuffledAvailableAreas()
    {
        List<int> list = new List<int>();

        for (int i = 0; i < spawnAreas.Length; i++)
        {
            if (spawnAreas[i] != null && !usedAreaIndices.Contains(i))
                list.Add(i);
        }

        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            (list[i], list[j]) = (list[j], list[i]);
        }

        return list;
    }

    private void SpawnAt(NetworkObject prefab, BoxCollider area)
    {
        Vector3 position = PickPointInArea(area);
        Quaternion rotation = Quaternion.Euler(0f, Random.Range(0f, 360f), 0f);

        NetworkObject instance = Instantiate(prefab, position, rotation);
        instance.Spawn(true);
    }

    // 박스 로컬 공간에서 랜덤 점을 뽑아 월드로 변환 (회전/스케일 대응)
    private Vector3 PickPointInArea(BoxCollider area)
    {
        Vector3 half = area.size * 0.5f;

        // 윗면의 랜덤 지점에서 아래로 쏜다
        Vector3 localTop = area.center + new Vector3(
            Random.Range(-half.x, half.x),
            half.y,
            Random.Range(-half.z, half.z)
        );

        Vector3 worldTop = area.transform.TransformPoint(localTop);

        if (groundMask.value == 0)
            return worldTop;

        float distance = area.size.y * area.transform.lossyScale.y + groundCheckExtra;

        if (Physics.Raycast(
                worldTop,
                Vector3.down,
                out RaycastHit hit,
                distance,
                groundMask,
                QueryTriggerInteraction.Ignore))
        {
            return hit.point + Vector3.up * groundOffset;
        }

        return worldTop;
    }
}