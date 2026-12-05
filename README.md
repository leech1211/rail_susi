# rail_susi — 회전초밥 레이싱 (가제)

회전초밥 레일 위를 달리는 **"내 초밥"** 을 직접 조작해, 손님들의 젓가락을 피하며 최대한 오래 살아남는 캐주얼 아케이드 게임입니다.
*다함께 차차차*의 레일 주행 조작감, *카트라이더*의 레이싱 감각, *오버쿡*풍의 밝은 분위기를 섞는 것이 목표입니다.

- **엔진**: Unity 6 (6000.6.3f1) · URP
- **플랫폼**: 웹 브라우저 (WebGL 빌드)
- **현재 단계**: M2 싱글플레이 코어 루프 — 인트로 → 로비 → (초밥 꾸미기) → 게임 → 결과 → 로비 (맵 1개: M1_Prototype = 기술 프로토타입 씬)

---

## 게임 규칙 (M1)

- 내 초밥은 레일(컨베이어)을 따라 앞으로 흘러가며, **좌우 이동·점프·대시**로 길을 만든다.
- **신선도**가 시간이 지날수록 떨어진다 → 레일 위 **간장 종지**를 먹어 회복. 0이 되면 "초밥이 상했어요!"
- 손님이 **젓가락**으로 레일 위 초밥을 집어 간다 → 경고 표시를 보고 피하지 못하면 "젓가락에 잡혔어요!"
- 다른 초밥(AI)에 **뒤나 옆에서 닿으면** 부딪힘: 신선도가 깎이고 내 초밥이 잠시 **깜빡이며 모든 충돌을 무시**(멈추지 않고 통과). 앞 초밥 바로 뒤에서 아슬아슬하게 피하면 **아슬아슬 회피** 점수 + 콤보
- 시간이 갈수록 난이도가 올라감(신선도 감소 가속, 초밥·손님 증가, 젓가락 빨라짐) → 게임은 언젠가 반드시 끝남
- 점수 = **생존 점수**(초당, 단계별 배율) + **아슬아슬 회피 점수**. 맵별 최고 기록 저장
- 레일 위에 줄지어 놓인 **밥알**(재화)을 지나가며 먹는다 (점프 중에도 먹음). 판이 끝나면 먹은 만큼 지갑에 들어감 → 로비의 **초밥 꾸미기**에서 재료(연어·계란·참치·소고기)와 토핑(깨·쪽파·날치알)을 사서 장착. 외형만 바뀌고 레이싱 성능은 모두 같다

## 조작

| 동작 | 키보드 | 게임패드 |
| --- | --- | --- |
| 좌우 이동 | A / D, ← / → | 왼쪽 스틱 |
| 점프 (초밥 하나를 뛰어넘을 수 있음) | Space | South 버튼 |
| 대시 | Left Shift | 왼쪽 스틱 누르기 |
| 다시 하기 (결과 화면) | R (또는 선택된 버튼에서 Enter) | Start |
| 로비로 (결과 화면) · 꾸미기에서 로비로 · 로비에서 처음 화면으로 | Esc | East 버튼 |
| 화면 버튼 고르기·누르기 (인트로는 아무 키) | 방향키 · Enter / 마우스 | 왼쪽 스틱 · South 버튼 |

> 정확한 바인딩은 `Assets/InputSystem_Actions.inputactions` 기준.

---

## 프로젝트 열기

1. **Git LFS를 먼저 설치**합니다. 모델·텍스처·폰트 같은 바이너리 파일은 LFS로 관리됩니다.
   ```
   git lfs install
   git clone https://github.com/leech1211/rail_susi.git
   ```
3. `Assets/Scenes/Intro.unity`를 열고 Play (게임만 바로 보려면 `M1_Prototype.unity`).
3. `Assets/Scenes/M1_Prototype.unity`를 열고 Play.
4. 웹 빌드: Unity Hub에서 **Web Build Support** 모듈 설치 → File ▸ Build Profiles ▸ Web.

### 사용 패키지

| 패키지 | 용도 |
| --- | --- |
| Splines 2.9 | 레일 경로 (모든 오브젝트를 "레일 위 거리 + 좌우 위치"로 배치·판정) |
| Cinemachine 3 | 내 초밥을 따라가는 3인칭 카메라 |
| Input System | 키보드·게임패드 입력 |
| TextMeshPro (uGUI) | HUD·결과 화면 글자 (한글 폰트 Noto Sans KR) |
| glTFast | Higgsfield(Tripo)로 만든 GLB 모델 가져오기 |
| MCP for Unity | Claude Code가 에디터를 조작하는 개발 도구 연결 |

---

## 폴더 구조

```
  Scenes/       Intro(제목) → Lobby(시작·꾸미기) → Customize(초밥 꾸미기) → M1_Prototype(게임, 기술 프로토타입 맵)
  Scenes/M1_Prototype.unity      M1 플레이 씬
  Scripts/
    Core/        GameManager(한 판의 흐름), ScoreBoard(출처별 점수판), BestRecordStore(맵별 최고 기록)
    Track/       RailPath(스플라인 래퍼), 레일 바닥·난간 메시 생성, 컨베이어 스크롤
    Sushi/       SushiMover(이동 엔진), PlayerSushiInput / AISushiBrain(조종), Freshness, BumpDamage, RailTraffic
    Hazards/     ChopstickHazard(젓가락 상태 머신), CustomerPresence
    Items/       간장 종지 + 배치기, RiceGrainField(레일 위 밥알 배치·획득)
    Spawning/    SushiPool(오브젝트 풀), ChefSpawner(쉐프가 초밥 추가)
    Difficulty/  DifficultyProfile(데이터), DifficultyDirector(시간에 따라 값 적용)
    UI/          GameHud, ResultScreen, HudPopup, IntroScreen, LobbyScreen, CustomizePanel + CustomizeScene(꾸미기 화면·씬), SelectedPop
    UI/          GameHud, ResultScreen, HudPopup, CustomizePanel(꾸미기 화면)
    Features/    떼어 낼 수 있는 점수 모듈 (CloseCall = 아슬아슬 회피, Survival = 생존 점수)
    Economy/     Wallet(밥알 지갑, 로컬 저장), GameReward(이번 판에 먹은 밥알을 세어 판이 끝나면 입금)
    Customize/   SushiCatalog(부품 데이터), SushiLoadout(소유·장착 저장), SushiAppearance(외형 조립), SushiPreview(미리보기)
  Data/Maps/M1_Prototype/         맵별 난이도 데이터
  Data/Customize/SushiCatalog      꾸미기 부품 목록 (가격·색·모양 — 부품 추가는 이 에셋에만)
  Art/Models · Art/Textures · Art/Fonts
  Prefabs/                        AI 초밥 등
Docs/DevLog/images/               개발 일지 스크린샷
게임기획서_회전초밥레이싱.md         기획서 초안
CLAUDE.md                         AI 작업 규칙 (리소스 제작 파이프라인·작업 기록)
```

## 설계 원칙

- **레일 좌표계**: 위치·충돌·젓가락 판정·아이템 획득을 물리 엔진이 아닌 "레일 위 거리 + 좌우 위치"로 계산 → 레일 모양이 바뀌어도 같은 규칙.
- **이동과 조종의 분리**: `SushiMover` 하나를 플레이어 입력(`PlayerSushiInput`)과 AI(`AISushiBrain`)가 똑같이 조종.
- **이벤트로 연결 (Observer)**: 흐름 → 저장 → 표시가 한 방향 이벤트 사슬. HUD·결과 화면은 표시만 담당.
- **디렉터 패턴**: 난이도는 바깥(`DifficultyDirector`)에서 각 시스템에 값을 넣어 줌 → 핵심 코드는 난이도를 모름.
- **떼어 낼 수 있는 기능 모듈**: `Scripts/Features/*` + 씬의 `Feature_*` 오브젝트. 점수판에 출처 이름으로 점수를 더할 뿐이라, 폴더째 지워도 게임이 동작.
- **데이터는 ScriptableObject**: 난이도 곡선·회피 점수 규칙을 에셋으로 분리 → 맵마다 다른 값.

---

## 리소스 제작

3D 리소스는 Higgsfield로 만듭니다. 스타일을 맞추기 위해 항상 2단계로 진행합니다.

1. Nano Banana Pro로 **스타일 기준 이미지** 생성 (밝은 카툰풍 로우폴리)
2. 확인 후 3D 변환 — 소품·음식은 Tripo, 움직이는 캐릭터는 Meshy (소품 약 3,000면)

## 커밋 메시지 규칙

`[TYPE] 내용` 형식. 브랜치는 `main` 하나로 진행합니다.

| TYPE | 설명 |
| --- | --- |
| FIX | 버그·오류 해결 |
| ADD | 기능 외 부수적인 코드·라이브러리·새 화면 추가 |
| FEAT | 새로운 기능 구현 |
| DEL | 쓸모없는 코드 삭제 |
| REMOVE | 파일 삭제 |
| REFACTOR | 동작은 그대로 두고 코드 구조 개선 |
| CHORE | 그 밖의 잡일 (설정·패키지 구조·파일 이동·이름·포맷) |
| DESIGN | 화면 (UI·레이아웃) |
| COMMENT | 주석 추가·변경 |
| DOCS | README·문서 |
| TEST | 테스트 코드 |

## 라이선스 참고

- 폰트 **Noto Sans KR** — SIL Open Font License 1.1 (`Assets/Art/Fonts/NotoSansKR/OFL.txt`)
- `Assets/TextMesh Pro/` — Unity TextMeshPro 기본 리소스 (LiberationSans)
