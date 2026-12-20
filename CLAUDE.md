# 회전초밥 레이싱 (Unity 6 / URP / WebGL)

기획·작업 기록은 Notion 「사이드 프로젝트 - 회전 초밥 + 다함께 차차차 + 카트라이더」 아래
「M1 프로토타입 준비」(작업 계획)와 「개발 일지 (M1)」(기록)에 있다.

## 3D 리소스 제작 규칙 (Higgsfield)

글(프롬프트)만으로 3D를 만들면 결과마다 스타일이 달라지므로, 본 작업 리소스는 항상 2단계로 만든다.

1. **스타일 기준 이미지**를 Nano Banana Pro로 먼저 생성 (약 2크레딧/장)
   - 공통 스타일: 밝은 색감, 두툼하고 둥근 카툰풍 로우폴리, 오버쿡풍, 단일 오브젝트, 단색 배경
   - 이미 만든 리소스 이미지를 레퍼런스로 넣어 톤을 맞춘다
2. 이미지를 사용자에게 보여 주고 확인을 받은 뒤 3D로 변환
   - 소품·음식: **Tripo H3.1 Image-to-3D** (`tripo_h3_1_image_to_3d`) / 움직이는 캐릭터: Meshy (리깅)
     - 눈에 잘 띄는 음식·주요 오브젝트: `texture_quality`·`geometry_quality` 모두 `detailed` (18크레딧). 기본(9)은 계단식 층·무광으로 나옴
   - Meshy Image-to-3D(`image_to_3d`)는 텍스처 포함 30크레딧으로 비싸니 소품에 쓰지 않는다
   - 면 수 상한 지정 (소품 약 3,000)
   - 이미 확정된 기준 이미지가 있으면 거기서 물체만 잘라 쓴다 (정사각형, 단색 배경, 옆 물체가 걸리지 않게)
3. GLB를 `Assets/Art/Models/...`로 가져오고 **Higgsfield에서 본 모습을 그대로 재현**한다 — 색 보정·광택 조정·늘려 맞추기 금지
   - 먼저 GLB를 손대지 않고 찍어 미리보기와 같은지 확인 (`CookedNetaCapture.RunBatchAburiAsIs` 참고)
   - 내장 텍스처(2048~4096 무압축)는 `python Tools/glb_extract.py <glb> <출력 접두어>`로 역할별(`_Color`·`_MetalRough`·`_Normal`) 추출해
     `Assets/Art/Textures/...`에 두고 크기(소품 512, 가까이 보이는 음식·큰 오브젝트 1024)·압축 지정
     - Color는 sRGB, **MetalRough·Normal은 sRGB 끔 + 타입 Default** (Normal map 타입이면 glTFast 셰이더에서 얼룩·금속 반사가 생김)
   - 머티리얼은 **GLB 안의 머티리얼을 복사하고 텍스처만 추출본으로 교체**해 `Assets/Materials/M_*`로 저장 (값·셰이더 그대로, 예: `M_SalmonNeta_Aburi`)
   - 카탈로그·씬은 GLB의 메쉬 + `M_*`만 참조 (원본 텍스처가 웹 빌드에 들어가지 않게). 초밥 네타는 `SushiCatalog.Part.keepProportions` 켬
   - 검증: 같은 메쉬에 GLB 원본 머티리얼과 `M_*`를 나란히 찍어 같은지, 실제 사용 위치(초밥 위 등)에서 옆·위로 캡처
   - 자세한 절차와 실패 사례: Notion 개발 일지 「📐 고품질 모델 제작 · 가져오기 절차」
4. 사용한 프롬프트·기준 이미지·비용을 Notion 개발 일지에 기록

크레딧을 쓰는 생성은 매번 비용(`get_cost`)을 먼저 알려 준다.

## Git (https://github.com/leech1211/rail_susi)

- 작업으로 변경점이 생기면 **묻지 않고 알아서 commit + push** 한다 (사용자가 미리 허락함). 브랜치는 `main` 하나, 따로 파지 않는다.
- 커밋은 의미 단위로 나눈다. 메시지 형식: `[TYPE] 내용` (한국어 가능), 본문에 바뀐 점 요약.
  - TYPE: FIX(버그) · ADD(기능 외 코드·라이브러리·새 화면 추가) · FEAT(새 기능) · DEL(쓸모없는 코드 삭제) · REMOVE(파일 삭제) · REFACTOR(동작 그대로 구조 개선) · CHORE(설정·패키지 구조·파일 이동·이름·포맷) · DESIGN(화면) · COMMENT(주석) · DOCS(README·문서) · TEST(테스트 코드)
- 바이너리(모델·텍스처·폰트·오디오·영상)는 Git LFS (`.gitattributes`). 새 확장자를 쓰면 LFS 규칙에 추가.
- 커밋 전 Unity 플레이 모드를 끄고 씬을 저장한다 (플레이 중 변경·저장 안 된 씬이 올라가지 않게).
- 테스트로 저장한 최고 기록 등 로컬 데이터는 커밋 대상이 아님 (PlayerPrefs는 레지스트리에 저장됨).

## 작업 기록

일차별 작업이 끝나면 Notion 「개발 일지 (M1)」에 세팅 내용, 개발 내용(설계 의도·패턴), 검증 결과를 같은 형식으로 추가한다.
