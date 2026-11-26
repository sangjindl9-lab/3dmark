# EUM BUSINESS EMPIRE 3D — Unity 버전

웹 버전(`../eum-empire`, TypeScript + Three.js)과 같은 게임을 Unity로 다시 만든 프로젝트입니다. 경제 규칙·계수·AI·저장 형식은 웹 버전과 같고, 화면·3D·저장소는 Unity로 새로 구현했습니다. 웹 버전은 그대로 남아 있습니다.

## 열고 실행하기

1. **Unity Hub**에서 **Unity 6 LTS(6000.0.x)** 를 설치합니다. Windows 실행 파일을 만들려면 설치할 때 **Windows Build Support** 모듈도 체크합니다.
2. Unity Hub → **Add → Add project from disk** → 이 `eum-empire-unity` 폴더를 선택해 엽니다.
   - 처음 열면 패키지(Newtonsoft Json)를 받고 스크립트를 컴파일하느라 몇 분 걸립니다.
   - 처음 열 때 자동으로 `Assets/Scenes/Main.unity` 씬, 빌드 설정, `Assets/Resources`의 재질 3개가 만들어집니다.
3. 에디터 상단의 **▶(Play)** 를 누르면 시작 화면이 나옵니다.
4. 위 자동 설정이 안 됐으면 메뉴 **EUM ▸ 프로젝트 설정 다시 적용**을 누르세요.

## Windows 실행 파일·설치 파일 만들기

- 메뉴 **EUM ▸ Windows 빌드 만들기** → `Builds/Windows/EUM Empire.exe`가 생깁니다. 이 폴더째로 복사하면 바로 실행됩니다.
- 설치 프로그램이 필요하면 [Inno Setup 6](https://jrsoftware.org/isinfo.php)으로 `Installer/EUMEmpire.iss`를 열고 Compile → `Installer/Output/EUMEmpire-Setup.exe`(바탕 화면·시작 메뉴 바로가기, 제거 기능 포함).

## 조작

- 좌클릭 드래그: 지도 이동 / 우클릭 드래그: 회전 / 휠: 확대·축소
- WASD·화살표: 이동, Q/E: 회전, +/-: 확대·축소, Esc: 건설·선택 취소
- 건물 클릭: 오른쪽 상세창(가격, 생산, 재고, 계약, 손익, 문제 진단)
- 지도 밖 회색 거점: 외부 공급자(초록 띠)·매입처(주황 띠)

## 구조

```
Assets/Scripts/
  Engine/   경제 엔진(순수 C#, UnityEngine 미사용) — Eum.Engine.asmdef
    Data/   Products.cs, Buildings.cs, Balance.cs  ← 계수·공식 파라미터(조정은 여기서)
    Sim.cs  게임 생성, 하루 처리 순서, 목표·튜토리얼
    Demand.cs Production.cs Contracts.cs Market.cs Finance.cs Ledger.cs Inventory.cs
    Ai.cs Commands.cs Diagnostics.cs Map.cs Save.cs Clock.cs Core.cs StateUtil.cs Types.cs
  Game/     GameRoot(시계·명령·선택·알림·자동 저장), Bootstrap, SaveStore, GameSettings, SoundFx
  Render/   CityView(도시·지면·장식·건물·트럭·차량·미리보기), BuildingModels, CameraRig, Mats, MeshKit
  UI/       GameUI(IMGUI 화면 전체), Ui(스킨·위젯·차트)
  Editor/   EumSetup(씬·재질·빌드 설정, Windows 빌드 메뉴)
EngineTests/
  Eum.Engine.csproj            엔진을 Unity와 같은 .NET Standard 2.1 / C# 9로 컴파일
  Tests/                       xUnit 테스트 21개
  UnityCompileCheck/           Game·Render·UI 스크립트를 Unity 참조 어셈블리로 컴파일 검사
Installer/EUMEmpire.iss        Windows 설치 파일 스크립트
```

설계 원칙:
- **씬·프리팹 없이 코드로 구성**: `Bootstrap`이 실행 시 카메라·조명·도시·UI를 만듭니다. 그래서 어떤 씬(빈 씬 포함)에서 ▶를 눌러도 동작하고, 에디터 버전·템플릿 차이로 씬 파일이 깨질 일이 없습니다.
- **경제와 렌더링 분리**: 엔진은 UnityEngine을 참조하지 않습니다(`noEngineReferences`). `Update`는 프레임 시간을 `GameClock`에 넘겨 "처리할 일수"만 받고, `Sim.AdvanceDay`는 하루 단위로만 호출됩니다. 장식(차량·나무·주택)은 렌더러 전용 난수로 만들어 경제에 영향을 주지 않습니다.
- **실제 배송 트럭과 장식 차량 구분**: 흰 짐칸 + 회사 색 운전석 트럭은 `state.Shipments`의 출하일·도착일로 위치를 계산합니다. 작은 승용차는 실제 시간으로만 움직이는 장식입니다.
- **렌더 파이프라인 자동 대응**: Built-in(Standard)과 URP(Lit)를 모두 지원합니다. `Assets/Resources`의 재질이 셰이더를 빌드에 포함시킵니다.
- **한글 UI**: OS 한글 글꼴(Windows 맑은 고딕, macOS Apple SD Gothic Neo)을 동적으로 불러옵니다. 별도 글꼴 파일은 필요 없습니다.

## 저장

- 저장 위치: `Application.persistentDataPath/saves/`. Windows 기준 `%USERPROFILE%\AppData\LocalLow\EUM\EUM BUSINESS EMPIRE 3D\saves`.
- 슬롯: 자동 저장 1개(월말, 설정에서 끔 가능) + 수동 5개. 임시 파일에 쓴 뒤 교체해서, 쓰는 도중 꺼져도 기존 저장이 깨지지 않습니다.
- 내보내기·가져오기: `내 문서\EUM Empire\` 폴더. 가져오기는 시작 화면 목록에서 고릅니다.
- 형식: 웹 버전과 같은 구조의 JSON(`format`, `saveVersion`, `checksum`(FNV-1a), `meta`, `state`). 이전 버전은 변환하고, 미래 버전·손상 파일(대차 불일치 등)은 거부합니다. 필드 이름 표기가 웹 버전(camelCase)과 Unity 버전(PascalCase)이 달라서 **두 버전 사이에 저장 파일을 바꿔 쓸 수는 없습니다**.

경제 공식과 하루 처리 순서는 웹 버전 README(`../eum-empire/README.md`)의 "경제 계산" 절과 같습니다.

## 검증 결과(이 개발 환경: Linux 컨테이너, GPU·Unity 에디터 없음)

| 항목 | 결과 |
|---|---|
| 엔진 컴파일(.NET Standard 2.1, C# 9 — Unity 6 기본 설정과 같음) | 성공, 경고 0 |
| 엔진 테스트 `dotnet test EngineTests/Tests` | **21개 모두 통과** |
| Game·Render·UI 스크립트 컴파일(UnityEngine 참조 어셈블리 2021.3.33) | 성공, 오류·경고 0(사용 중단 API 경고 포함) |
| Editor 스크립트 | 컴파일 검사 못 함(UnityEditor 참조 어셈블리를 구할 수 없음) |
| Unity 에디터에서 실제 실행(화면·조작·저장 파일) | **확인 못 함** — 이 환경에서는 Unity를 실행할 수 없습니다 |

엔진 테스트가 확인하는 내용: 구매·배송·판매·생산에서 재고 수량 보존, 매입은 현금만 줄고 매출원가는 판매 시에만, 대출 실행·상환은 수익·비용이 아님, 재고가 없으면 판매 0, 판매 ≤ 재고·총판매 ≤ 총수요, 가격 인상 시 판매 감소, 경쟁사 가격 인하 영향, 품절 수요 이동, 같은 시드·입력 → 같은 결과, 배속(1·4·혼합)과 무관한 결과, 저장·불러오기 후 상태 일치와 이후 진행 일치, 잘못된 파일·미래 버전 거부와 이전 버전 변환, 경쟁사 현금 제약, 1년 동안 모든 회사 원장 불변식·생산능력·배치 규칙, 30일 현금 부족 시 파산, 튜토리얼 단계 진행, 성능(1년 337ms, 평균 0.94ms/일).

```bash
# .NET 8 SDK 필요
dotnet test EngineTests/Tests
dotnet build EngineTests/UnityCompileCheck
```

## 남은 일 / 한계

- **Unity 에디터 실행 확인이 아직 없습니다.** 처음 열었을 때 콘솔 오류가 나면 내용을 알려 주세요. Editor 스크립트는 컴파일 검사도 못 했습니다.
- UI는 코드만으로 그리는 IMGUI라 uGUI·UI Toolkit보다 투박합니다. 기능은 웹 버전 화면을 모두 옮겼습니다.
- FPS는 측정하지 않았습니다. 게임 안 [저장·설정 → 성능 정보 표시]로 확인할 수 있습니다.
- 밸런스, 빵 유통기한, 회사 간 직접 거래, 실제 길찾기 등 게임 규칙의 남은 일은 웹 버전과 같습니다.
