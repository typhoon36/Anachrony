# Anachrony

> 감염자가 들끓는 아파트에 장비를 챙겨 들어가 파밍하고, 살아서 탈출하는 PC 싱글 플레이 익스트랙션 슈터

<!-- TODO: 대표 스크린샷 또는 GIF -->
<!-- ![Anachrony](./Docs/Images/main.png) -->

> 에셋 용량이 커서 저장소에는 `Scripts`와 `Resources`만 포함했습니다.

## 프로젝트 소개

| 항목 | 내용 |
|------|------|
| 장르 | 익스트랙션 슈터 |
| 플랫폼 | PC |
| 개발 기간 | 08 ~ 12월 (약 4개월) |
| 개발 인원 | 1인 (개인 프로젝트) |
| 규모 | C# 스크립트 283개, 약 4만 줄 |
| 플레이 영상 |  |
| 게임 다운로드 | https://zrr.kr/gYWXwt |

> **익스트랙션 슈터**: 장비를 들고 레이드(전투 지역)에 진입해 아이템을 획득하고, 제한 시간 안에 탈출구로 살아서 빠져나오는 장르입니다. 사망하면 가져간 장비를 잃고, 탈출하면 획득한 아이템과 경험치를 보존합니다.

### 게임 루프

```
타이틀 → 허브(스태시·상인·퀘스트·인벤토리) → 맵 선택 → 레이드 → 탈출 / 사망 / 제한시간 초과(MIA) / 포기
       → 결과 화면 → 레이드 후 치료 → 보험 아이템 회수 → 허브
```

## 기술 스택

| 분류 | 사용 기술 |
|------|-----------|
| 엔진 | Unity 3D (URP)(유니티 버전 6.6) |
| 언어 | C# |
| 입력 | Unity New Input System (런타임 키 리바인드) |
| AI | NavMesh Agent + 자체 FSM |
| 데이터 | Google Sheets (CSV) + 로컬 캐시, ScriptableObject |
| 저장 | JsonUtility 기반 세이브 (임시 파일 → 백업 → 교체) |
| 사용 에셋 | KINEMATION Tactical FPS Animations, KShooter 기반 캐릭터/무기 |
| 버전 관리 | GitHub |

## 주요 기능

### 전투 · 생존
- **히트스캔 사격**: 단발/점사/연사 모드를 Strategy 패턴으로 분리하고, 잼, 내구도 마모, 챔버링, 소음기, 소음 전파를 처리
- **무기 종류별 컨트롤러**: 공통 발사 파이프라인(`WeaponController`)을 재사용하고, 리볼버 실린더·산탄총 튜브 탄창·경기관총 연출만 서브클래스로 확장
- **부위별 체력 시스템**: 7개 부위(머리/흉부/복부/양팔/양다리) HP, 초과 피해 전달, 방어구 관통 판정, 출혈(경/중)·골절·고통·파괴(수술 필요)·지혈대 상태를 비트 플래그로 관리
- **생존 요소**: 허기·갈증, 스태미나, 소지 무게에 따른 이동 속도 보정, 의료 아이템(붕대/지혈대/부목/모르핀/수술킷)
- **상태 이상 연출**: 출혈 풀스크린 효과(URP Full Screen), 뇌진탕 화면/사운드(저역 통과 필터 + 이명)
- **절차적 FPS 애니메이션**: `IAnimationJob` 기반 팔 2본 IK, 조준·시선에 따른 척추 각도 분배

### 몬스터 AI
- **상태 머신**: Idle → Patrol(이동/두리번) → Chase → Attack → Search(마지막 위치 탐색 후 복귀)
- **감지 시스템**: 시야(거리/각도/벽) + 근접 감각 + 소음(총소리·발소리), 일정 시간만 유지되는 기억
- **몬스터 종류**: 근접 공격 감염자, 폭발 좀비(Tank)
- **스폰 풀**: 죽으면 슬롯을 반환하고 스포너가 단계적으로 다시 채움

### 인벤토리 · 장비
- **그리드 인벤토리**: 아이템별 가로×세로 크기, 회전, 분할/병합, 스태시·조끼·배낭·보안 컨테이너
- **드래그 앤 드롭**: 맞교환, 탄창 장착/분리, 리볼버 실린더 장전
- **방어구**: 머리/몸통/조끼/배낭 등 슬롯별 방호 등급·재질·내구도·이동속도 감소, 3인칭 모델 자동 바인딩(`CharacterEquipmentBinder`)
- **루팅**: 시체·월드 컨테이너·드롭 아이템, 열쇠 문(열쇠로 열기 / 발로 차기)

### 경제 · 상인 · 퀘스트
- **상인 시스템**: 신뢰도에 따른 상점/퀘스트 개방, 펜스(랜덤 내구도 중고 진열 후 타이머 만료 시 교체)
- **수리 · 보험**: 최대 내구도 감소형 수리, 보험 아이템 회수 큐 → 메신저 우편함 → 수령 기한 초과 시 소실
- **레이드 후 치료**: 부상 항목별 비용을 계산해 상인에게 치료
- **퀘스트 8종 유형**: 처치, 아이템 제출, 아이템 찾기, 위치 방문, 생존 탈출, 아이템 설치, 평판, 스킬 / 선행 퀘스트 체인, 실패 조건(사망, 단일 레이드)
- **메신저**: 퀘스트 수락/완료/실패와 보험 반환을 우편으로 전달

### 레이드 시스템
- **레이드 모드**: PMC / 스캐브(PMC 장비 백업 후 랜덤 로드아웃, 쿨다운 후 재사용)
- **탈출구**: 열쇠·통화·배낭·진영·퀘스트·최소 레이드 시간·개방 확률 조건 검사 후 일정 시간 머물면 탈출, 탈출구 목록 UI
- **밤낮 사이클**: 맵 시트의 주/야간 시작 시각에 맞춰 조명 변화
- **통계**: 레이드 결과 기록(킬/경험치/피해량)과 영구 누적 통계(생존/도주/KIA/MIA/중도 포기)

### 성장 · 설정
- **레벨 / 스킬**: 경험치 테이블, 사용량 기반으로 오르는 스킬 7종
- **설정**: 그래픽/음향/조작, 키 리바인드, 인터페이스 언어(한국어/영어)
- **로컬라이징 파이프라인**: 모든 프리팹의 한국어 텍스트를 추출해 번역 CSV를 만들고, UI 생성 시 자동 번역 컴포넌트를 부착

## 아키텍쳐

### 데이터 파이프라인

기획 데이터는 코드에 하드코딩하지 않고 Google Sheets에서 관리합니다. 네트워크 장애에 대비해 데이터 소스를 인터페이스로 추상화했습니다.

```mermaid
flowchart LR
    subgraph Source["IDataTableSource"]
        G[GoogleSheetDataSource]
        L[LocalCsvDataSource]
    end
    G --> C[DataLoadCoordinator<br/>재시도 · 타임아웃 · 진행률]
    L --> C
    C <--> K[CsvCacheService<br/>로컬 CSV 캐시]
    C --> P[CsvParser / CsvValueParser]
    P --> D[DataManager<br/>Loader별 테이블 바인딩]
    D --> S[Service 계층]
```

- 시트 18종(아이템, 몬스터, 맵, 퀘스트 4종 등)을 순차 로드하며 실패 시 재시도 후 캐시로 복구
- 따옴표 안의 쉼표·줄바꿈을 보존하는 자체 CSV 파서 사용

### 계층 구조

```mermaid
flowchart TB
    M[Managers<br/>싱글톤 진입점] --> GM[GameManager]
    M --> DM[DataManager]
    M --> UI[UIManager]
    M --> ETC[Pool · Resource · Scene · Sound · Cursor]
    GM --> SV[Services<br/>Inventory · Stats · Health · Trader · Quest · Insurance · Scav ...]
    SV -- 이벤트 --> PR[Presenter]
    PR --> UI
    GM --> RS[RaidSession<br/>레이드 상태 · 기록]
    GM --> SM[SaveManager]
    CT[Contents<br/>Player · Monster · Interactable] --> SV
```

| 계층 | 역할 | 예시 |
|------|------|------|
| Manager | 전역 흐름과 리소스 관리 | `Managers`, `GameManager`, `DataManager`, `UIManager`, `PoolManager`, `SaveManager` |
| Service | UI를 모르는 도메인 로직 | `HealthService`, `TraderService`, `InsuranceService`, `ScavService`, `QuestService` |
| Contents | 월드에서 동작하는 객체 | `PlayerController`, `MonsterController`, `ExtractionPoint`, `LockedDoor` |
| UI | Scene / Popup / SubItem 3단 구조 | `UI_PlayScene`, `UI_InvenPopup`, `UI_GridItem` |
| Data | 시트 로딩과 데이터 모델 | `DataLoadCoordinator`, `ItemData`, `QuestData` |

### 적용한 설계 패턴

| 패턴 | 사용처 |
|------|--------|
| Singleton | `Managers` (`@Manager` 오브젝트, DontDestroyOnLoad) |
| State | 몬스터 상태 머신 (`IMonsterState`) |
| Strategy | 발사 모드 (`IFireModeStrategy`), 데이터 소스 (`IDataTableSource`) |
| Command | 문 상호작용 (`IInteractionCommand`) |
| Observer | `RaidSession.StateChanged`, 서비스 이벤트 → `GuideNotificationPresenter` |
| Object Pool | `PoolManager`, 이펙트 |
| Facade | `GameManager`가 서비스를 조립하고 partial class로 위임 메서드 제공 |

### 폴더 구조

```
Scripts
├─ Contents            월드 오브젝트
│  ├─ Controllers      Player(입력/이동/무기/애니메이션/이펙트), Monster(AI)
│  ├─ Interactable     탈출구, 문, 컨테이너, 드롭 아이템
│  ├─ Quest · Scenes · Spawn · Environments · Effects
├─ System
│  ├─ Manager          Core(전역 매니저), Contents(GameManager, 서비스)
│  ├─ Data             시트 로더, 파서, 데이터 모델
│  └─ Interfaces       상호작용, 데미지, 수리 등 계약
├─ UI                  Scene / Popup / SubItem / Localizer
├─ Tools               로컬라이징, 에디터 도구
└─ Utils               Define, 확장 메서드, 전투 수식
```

## 트러블 슈팅

### 1. 시트 기반 데이터가 네트워크에 의존하는 문제
- **문제**: Google Sheets 요청이 실패하면 게임이 시작되지 않음
- **해결**: 데이터 소스를 `IDataTableSource`로 추상화하고, `DataLoadCoordinator`가 재시도·타임아웃·진행률을 담당하도록 분리. 성공한 CSV는 로컬에 캐시해 실패 시 복구. 테스트용으로 `LocalCsvDataSource`를 교체해 쓸 수 있게 구성

### 2. 저장 중 종료 시 세이브 파일이 손상될 위험
- **문제**: 저장 도중 프로세스가 종료되면 `SaveData.json`이 깨질 수 있음
- **해결**: 임시 파일(`.tmp`)에 먼저 쓰고 기존 파일을 `.bak`으로 보존한 뒤 교체. 로드 시 메인 파일이 손상되면 백업에서 자동 복구하며, 결과를 `Success / RestoredFromBackup / Corrupted / IOError`로 구분. 직렬화는 메인 스레드, 디스크 쓰기는 `Task`로 분리해 프레임 끊김 방지

### 3. 피격 이펙트가 씬에 계속 쌓이는 문제
- **문제**: 루프가 켜진 피 파티클이 같은 자리에서 영원히 반복되고, 재생이 끝나도 오브젝트가 남음. 자동 사격 시 파티클 시스템이 한꺼번에 늘어남
- **해결**: `HitEffect` 컴포넌트를 프리팹 루트에 붙여 Loop 해제, 재생 종료 시 자동 정리, 최대 수명 안전장치, 동일 이펙트 동시 개수 제한을 적용. 코드 변경 없이 프리팹에 추가만 하면 적용됨

### 4. 탄약이 있어도 빈 총 애니메이션이 재생되는 문제
- **문제**: 항상 0인 필드(`_activeAmmo`)를 보고 탄약 유무를 판단해 장전·무기 교체 애니메이션이 잘못 선택됨
- **해결**: 챔버와 탄창을 합산하는 `GetActiveAmmo()` 기준으로 판단하도록 수정. 리볼버 실린더 인덱스 계산도 같은 기준으로 통일

### 5. 그리드 인벤토리 점유 칸이 영구히 남는 문제
- **문제**: 회전해서 배치한 아이템(예: 1x3 → 3x1)을 제거하면 엉뚱한 칸이 해제되어, 다른 아이템과 겹쳐 놓을 수 있게 되고 실제 점유 칸 일부는 영구히 점유 상태로 남음
- **원인**: 점유 해제에 회전과 무관한 아이템 원본 크기(`gridWidth/gridHeight`)를 사용
- **해결**: 회전을 반영한 `EffectiveWidth/EffectiveHeight` 기준으로 해제하도록 수정
- **연관 수정**: 조끼·배낭·보안 컨테이너는 장착 시 그리드 크기를 아이템에 맞춰 재구성해야 하는데 호출이 빠져 있던 부분을 추가. 그리드 재생성 때 앵커 오브젝트까지 함께 파괴되던 문제는 제외 처리로 해결

### 6. 서비스와 UI의 결합 방지
- **방향**: 서비스는 UI를 참조하지 않고 이벤트만 발행하며, 표시 방식은 `GuideNotificationPresenter`가 전담하도록 분리
- **주의한 점**: 서비스 인스턴스는 세이브 로드 시 교체되므로, 이전 인스턴스를 `Dispose`해 static 이벤트 구독이 누수되지 않게 처리

### 7. 같은 프레임 중복 호출로 인한 이중 처리
- **문제**: 사망/시간 초과가 같은 프레임에 겹치거나 `OnDeath`가 두 번 호출되면 보상·스폰 슬롯 반환이 중복됨
- **해결**: 사망 처리에 상태 가드(`State.Die`)를 두어 중복 호출을 무시하고, 슬롯 반환은 한 번만 수행. UI `Init`도 중복 호출 시 두 번째부터 무시

### 8. 컬렉션 순회 중 삭제로 항목이 누락되는 문제
- **문제**: 퀘스트를 정방향 순회하며 `RemoveAt`하면 연속으로 클리어된 퀘스트를 건너뜀
- **해결**: 역순 순회로 변경

### 9. 진행에 영향을 주는 값이 세이브되지 않던 문제
- **문제**: 상인별 누적 거래량이 런타임 전용 필드라 재접속하면 초기화됨. 이 값이 상인 신뢰도 레벨업 조건으로 쓰이면서 진행도가 되돌아가는 문제가 생김
- **해결**: 세이브 대상 필드로 전환하고 직렬화 가능한 리스트 형태로 저장

### 10. 비대해진 클래스 유지보수
- **문제**: `GameManager`, `DataManager`, `UI_ShopPopup` 등이 수백 줄로 커져 수정 범위 파악이 어려움
- **해결**: 책임별 `partial class`로 분리 (`GameManager` 7개, `DataManager` 5개, `UI_ShopPopup` 5개 파일). 서비스와 데이터 클래스는 단일 책임 기준으로 정리


## 개발자

- 이연준 · Unity 클라이언트 개발자
- Portfolio: https://bit.ly/3SBPYcn
