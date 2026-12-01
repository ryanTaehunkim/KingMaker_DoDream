# 미니맵 시스템 설계 문서

- 프로젝트: King Maker (Unity 6 / NGO)
- 상태: 기본 기능 구현 완료, 이미지 수정 및 추가 기능 대기

## 1. 개요

M 키를 누르면 미니맵 패널이 열리고, 로컬 플레이어의 현재 위치와 방향이 아이콘으로 표시된다.

- 로컬 UI 기능이며 네트워크 동기화는 없다.
- 내 플레이어의 Transform만 읽으므로 역할 등 비공개 정보가 노출되지 않는다.
- 방식은 고정(북쪽 위 방식)이며, 이미지는 그대로 두고 아이콘만 이동·회전한다.
- 블라인드 드롭 단계에서는 플레이어가 회의 장소로 순간이동하므로 사용할 수 없다.

## 2. 구조

### 데이터 흐름

```
LocalPlayerMinimapTarget → MinimapView → PlayerIcon (UI)
  (위치·방향 제공)          (변환 호출 + 배치)
                               ↑
                   MinimapCoordinateConverter
                   (월드 → 0~1, 방향 → 각도)

MinimapToggleController → MinimapPanel 열기/닫기
  (M 키 + 게임 단계 판정)
```

### 클래스 책임

| 클래스 | 종류 | 책임 | 부착 위치 |
|---|---|---|---|
| MinimapCoordinateConverter | 순수 C# | 월드 위치 → 0~1 비율, 월드 forward → 아이콘 Z 각도 | MinimapView가 new로 생성 |
| IMinimapTarget | 인터페이스 | 위치·방향 제공 계약 (TryGetPose) | - |
| LocalPlayerMinimapTarget | MonoBehaviour | LocalClient.PlayerObject의 position/forward 반환, 스폰 전이면 false | MinimapPanel |
| MinimapView | MonoBehaviour | 매 LateUpdate마다 아이콘 위치·회전 갱신, 실패 시 아이콘 숨김 | MinimapPanel |
| MinimapToggleController | MonoBehaviour | 필드/4일차 최종 단계에서만 M 키로 토글, 그 외 단계에서 강제 닫기 | Canvas 루트 (항상 활성) |

### 외부 수정 사항

- InputManager: `mapPressed` 필드, `mapAction` 추가 (Awake, Update, DeactivatePlayerControls 반영)
- Input Actions 에셋: `Map` 액션 (Button, M 키) 등록

## 3. 좌표 변환 원리

### 위치

1. `u = InverseLerp(leftX, rightX, world.x)`, `v = InverseLerp(bottomZ, topZ, world.z)`로 0~1 정규화한다.
2. `anchoredPosition = (u * MapImage 가로, v * MapImage 세로)`로 아이콘을 배치한다.

경계값은 월드 최소/최대가 아니라 이미지 기준 방향(왼쪽, 오른쪽, 위쪽, 아래쪽 가장자리)으로 정의한다. 그래서 경계값 순서만으로 축 반전이 자동 처리된다.

### 방향

1. 월드 forward의 x, z에 축 부호(signX, signZ)를 곱해 이미지 방향 벡터로 바꾼다.
2. `Atan2(-dir.x, dir.y)`로 "위쪽 기준, 반시계" 각도를 구한다.
3. 아이콘의 Z 회전에 적용한다. 아이콘 스프라이트는 위쪽을 향해 있어야 한다.

### 현재 경계값

| 항목 | 값 | 의미 |
|---|---|---|
| leftX | 361.0639 | 이미지 왼쪽 가장자리의 월드 x |
| rightX | -178.9361 | 이미지 오른쪽 가장자리의 월드 x |
| topZ | -186.1256 | 이미지 위쪽 가장자리의 월드 z |
| bottomZ | 497 | 이미지 아래쪽 가장자리의 월드 z |

이 맵은 이미지 오른쪽이 월드 -X, 위쪽이 월드 -Z이므로 signX = -1, signZ = -1이다.

## 4. 씬 구성

### UI 계층

```
Canvas
 ├ MinimapToggleController
 └ MinimapPanel (MinimapView, LocalPlayerMinimapTarget)
    └ MapImage (Preserve Aspect 끔, Raycast Target 끔)
       └ PlayerIcon
```

### PlayerIcon RectTransform

| 항목 | 값 |
|---|---|
| Anchor Min / Max | (0,0) / (0,0) |
| Pivot | (0.5, 0.5) |
| 크기 | 예: 20 x 20 |

### 인스펙터 연결

- MinimapView: Map Rect = MapImage, Icon Rect = PlayerIcon, 경계값 4개, Target Source = LocalPlayerMinimapTarget 컴포넌트
- MinimapToggleController: Minimap Panel, Game Time Manager

## 5. 설계 결정과 근거

| 결정 | 근거 | 트레이드오프 |
|---|---|---|
| IMinimapTarget 인터페이스 사용 | 관전 모드 등 대상 추가 시 MinimapView 수정 불필요 (O, D) | 현재 대상이 하나라 과설계 가능성. 확장이 불분명하면 구체 클래스로 단순화 가능 |
| targetSource를 MonoBehaviour로 선언 | 인스펙터가 인터페이스 필드를 노출하지 않음 | 인터페이스 미구현 컴포넌트도 연결 가능 (as가 null 반환) |
| 변환기를 순수 C#으로 분리 | 계산만 담당해 단독 테스트 가능 (S) | - |
| 토글 컨트롤러를 패널 밖에 배치 | 패널이 꺼지면 Update가 멈춰 다시 열 수 없음 | - |
| LateUpdate에서 갱신 | 이동 처리 후 최종 위치를 읽기 위해 | - |

## 6. 알려진 이슈와 주의사항

1. 인스펙터의 `rightX`가 양수로 남아 있으면 계산이 틀어진다. 반드시 `-178.9361`로 수정한다. 인스펙터에 저장된 값이 코드 기본값보다 우선한다.
2. 변환기는 Awake에서 한 번 생성되므로 실행 중 경계값을 바꿔도 반영되지 않는다. 재생을 다시 시작해야 한다.
3. 현재 이미지(300x303)와 월드 영역(약 539x683)의 비율이 달라 한 축이 늘어난다. 이미지 수정 후 경계값을 재측정한다.
4. Target Source에 GameObject나 MinimapView를 연결하면 `as IMinimapTarget`이 null이 되어 아이콘이 꺼진다. LocalPlayerMinimapTarget 컴포넌트를 직접 연결한다.
5. 컨트롤 잠금 중(역할 공개 연출 등)에는 M 입력이 무시되어, 맵이 켜진 채 연출 화면과 겹칠 수 있다. 영구 잠금(게임 종료)은 단계가 PhaseFinished가 되어 자동으로 닫힌다.
6. GameTimeManager는 NetworkObject라 스폰 전에는 열리지 않는다. 이는 정상 동작이다.

## 7. 테스트 체크리스트

- [ ] Input Actions에 Map 액션이 저장되어 있다 (이름 정확히 "Map")
- [ ] 필드 단계에서 M으로 패널이 열리고 닫힌다
- [ ] 드롭 단계에 진입하면 패널이 자동으로 닫힌다
- [ ] 아이콘이 표시된다 (안 보이면 Target Source 연결 확인)
- [ ] 맵 네 모서리에 걸어갔을 때 아이콘이 이미지 네 모서리에 온다
- [ ] 제자리 회전 시 아이콘 화살표가 캐릭터 방향과 일치한다

## 8. 보류 중인 작업

| 항목 | 내용 | 결정 필요 사항 |
|---|---|---|
| 입력 잠금 연동 | InputManager.IsPlayerControlsActive 추가 후 IsAvailable에서 검사 | 적용 여부, 미니게임의 입력 차단 방식 확인 |
| 피격 시 닫기 | health.OnValueChanged 구독(IsOwner, 감소 시에만) | 즉시 재오픈 허용 vs 일정 시간 금지 |
| 조건 구조 개선 | IMinimapBlocker 인터페이스로 조건 분리 (단계, 입력 잠금, 피해) | 전체 리팩터링 vs 피해 조건만 추가 |
| 미니맵 이미지 교체 | 비율 보정 후 경계값 재측정 | 이미지 제작 후 진행 |
| 사망(유령) 상태 | 현재는 열람 가능 | 허용 여부 결정 |

## 9. 확장 가이드

- 관전/팀원 표시: IMinimapTarget 구현 클래스를 추가하고 Target Source만 교체한다. MinimapView는 수정하지 않는다.
- 아이콘이 여러 개 필요해지면 MinimapView를 수정하기보다 아이콘 하나를 담당하는 뷰를 여러 개 두는 방식을 쓴다.
- 여러 층 지원: 층별 이미지와 경계값 세트를 교체하는 구조를 별도로 설계해야 한다.