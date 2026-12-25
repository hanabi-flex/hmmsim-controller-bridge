# JRETS 211계 투핸들 실험 모드

## 실행

기존 SLPH-00051 HID 실측 디코더 및 P0/P4 보정 로직을 공유한다. JRETS에서는 HIDMaestro의 USB/IP 백엔드로 가상 Xbox 360 컨트롤러를 생성하며 게임의 Steam Input API에 등록된 Xbox360 Basic 레이아웃의 운전 명령을 사용한다.

1. .NET 10 Desktop Runtime 및 USB/IP 호스트 드라이버를 준비한다. SerialLoom 설치로 등록된 `usbip2_ude` 드라이버를 사용한 가상 컨트롤러 생성에 성공했다.
2. 배포 ZIP에서 `jrets/Jrets211Bridge.exe`를 관리자 권한으로 실행한다. 소스에서 빌드했다면 `dist/jrets/Jrets211Bridge.exe`를 사용한다. 최초 실행 시 버튼 설정 창이 표시된다. 필요하면 가상 장치가 등록된 상태에서 Steam과 JRETS를 시작한다.
3. JRETS 컨트롤러 설정에서 Steam Input을 켜고 가상 Xbox 컨트롤러에 **Xbox360 Basic** 공식 레이아웃을 적용한다.
4. 211계 운전 화면에서 역행 P0 및 아래 표에 대응하는 제동 위치로 실제 핸들과 게임을 맞춘다. (예: 물리 P0/B8, 게임 N/B7. 게임 역전기는 정상 운전 시 전진으로 설정한다.)
5. 운전 화면에서 물리 SELECT+START를 1초 이상 함께 눌러 동기화하고 두 버튼을 떼면 핸들과 버튼 출력이 시작된다. 송신 중 동일한 동작을 하면 동기화가 해제된다.

게임 포커스 상실, HID 연결 해제, 판별 불가 상태에서 동기화가 해제된다. 메뉴 전환 전에는 송신을 중단하고 운전 화면 복귀 후 노치를 일치시켜 다시 동기화한다. 게임이 정차 직후 자동 제동을 적용했거나 게임의 다른 조작 방식으로 노치를 바꾼 경우에도 같은 절차를 따른다. 게임 HUD가 N/B4이면 물리 P0/B5로 맞춘다.

Steam에 실물 PS2 Controller와 가상 Xbox 360 Controller가 함께 나타나면 실물 장치의 자체 레이아웃이 게임의 시점·일시정지·운전 입력과 충돌할 수 있다. 실기 시험 PC에서는 HidHide 1.5.230으로 SLPH-00051의 USB 변환기 HID만 숨기고 Jrets211Bridge.exe, MetroBridge.exe 및 HidProbe.exe에 읽기 권한을 등록했다. USB 재연결 및 브리지 재실행 후 Steam에 가상 Xbox만 표시됨을 확인했다. 다른 프로그램에서 실물 입력이 필요하면 HidHide의 `Enable device hiding`을 해제하거나 해당 프로그램을 허용 목록에 추가한다. [HidHide 사용 문서](https://docs.nefarius.at/projects/HidHide/CLI-Usage/)

## 버튼 매핑

`Jrets211Bridge.exe`와 같은 폴더의 `Jrets211Settings.cmd`를 실행하거나 `Jrets211Bridge.exe --configure`로 설정 창을 열면 A, B, C, SELECT, START에 아래 기능을 각각 지정할 수 있다. 버튼의 초기값은 `지정 안 함`이며 설정은 `%LocalAppData%\MetroBridge\jrets-buttons.json`에 저장된다. 실행 중 매핑을 변경한 경우 브리지를 재시작한다.

| 선택 기능 | Xbox360 Basic 운전 입력 | 동작 |
|---|---|---|
| 전자경적 | LT 반누름 | 누르는 동안 |
| 공기경적 | LT 끝까지 누름 | 누르는 동안 |
| EB 리셋 | RT | 1회 입력 |
| ATS 확인 | LB | 1회 입력 |
| 경보지속 | RB | 1회 입력 |
| 정속주행 / 배기 브레이크(억속 2) | B | 1회 입력 |
| 지정 안 함 | — | 출력 없음 |

경적 두 종류는 같은 트리거의 누름 깊이를 사용하므로 동시에 입력하면 2단 경적 깊이가 우선한다. 두 경적 및 정속/억속 기능의 실제 동작은 차량의 장착 기능에 따른다. 키하 110계의 억속 2는 기관 제동에 해당한다. 구배기동은 매핑 옵션에 포함하지 않는다.

SELECT와 START는 단독으로 사용할 때 각각 매핑된 기능을 전송한다. 동기화 조작 시에는 약 0.2초 이내의 간격으로 두 버튼을 함께 누르고 1초 이상 유지한 뒤 모두 떼어야 한다. 짧은 단독 입력도 버튼을 떼는 시점에 전송한다. 송신 중 핸들 조작과 버튼 입력은 같은 가상 컨트롤러 보고서에서 합성되며, 동기화 해제나 HID 연결 해제 시 버튼도 해제된다.

버튼 기능과 출력 조합은 자동 검사 및 다카사키 출발 211계 실기 시험으로 검증했다. A(EB 리셋), B(정속/억속 2), C(공기경적), SELECT(ATS 확인), START(경보지속)의 Xbox 입력과 해제를 XInput에서 확인했다. 게임에서 공기경적 유지·해제, 역행·제동과 경적 동시 조작, 주행 중 EB 리셋 작동을 사용자가 확인했다. 전자경적과 정속/억속 2의 실제 작동, ATS 확인과 경보지속에 따른 경보 상태 변화는 별도 실기 확인이 필요하다. [JRETS 공식 매뉴얼](https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/2111630/manuals/b03189fe4480dacadf2cbd66eda4df2d48b1e673/JR_EAST_TrainSimulator_Instruction_Manual_JP.pdf)

## 노치 대응

| 물리 입력 | 게임 입력 |
|---|---|
| P0~P5 | N~P5, 1:1 |
| B0 | N (완해) |
| B1 | HB |
| B2 | B1 |
| B3 | B2 |
| B4 | B3 |
| B5 | B4 |
| B6 | B5 |
| B7 | B6 |
| B8 | B7 |
| EB | EB |

정차 제동 위치 `HB`는 물리 B1에서 직접 선택할 수 있다. B8과 EB 사이의 무단 구간에서는 기존 HID 디코더가 마지막 확정 제동 위치를 유지한다. 물리 EB에 도달하면 게임 비상제동을 적용한다.

역행과 제동은 별도의 Steam Input 명령으로 제어된다. 비상제동에 진입하면 JRETS가 역행을 N으로 바꾸며, 그동안 역행 출력을 억제한다. 실제 EB에서 복귀하면 제동 완해 명령 및 현재 역행 목표를 다시 처리한다.

일반 마스콘 중립 명령은 게임에서 역행과 제동을 모두 N으로 변경하므로 역행 감소에는 상대 단수 감소 명령을 사용한다. 비상제동은 게임의 비상 위치 명령을 사용한다. 게임의 노치 상태는 브리지에 회신되지 않으므로 브리지가 가정한 값과 화면의 HUD를 비교해야 한다. 키보드 또는 마우스 에뮬레이션 없이 가상 게임패드 입력을 전송한다.

## 빌드 및 검증

소스에서 빌드하려면 Windows x64 .NET 10 SDK 및 GitHub CLI가 필요하다. `build-jrets.ps1`은 HIDMaestro v2.4.2(MIT) 공식 릴리즈를 `dist/hidmaestro`에 준비하고 JRETS 모듈을 컴파일한다. 기존 `build.ps1`은 .NET Framework 기반 Hmmsim 브리지와 기존 테스트를 빌드한다.

가상 입력으로 JRETS Ver.1.0.1.881 아가쓰마선 211계 521M에서 다음을 관찰했다.

- 가상 Xbox 컨트롤러를 Windows XInput과 Steam에서 인식했다. 두 축 출력은 XInput으로 직접 읽어서 확인했다.
- Tsukasa Mascon 레이아웃에서 Y축으로 제동 B4와 EB를 확인했다. X축은 역전기 조작에 관여했다. 두 핸들 절대 위치 입력은 확인하지 못했다.
- Xbox360 Basic의 방향 패드와 A/X 입력으로 P1/B4, P2/B5, P4/B7 및 P5/B7을 실제 HUD에서 확인했다. P5보다 높은 역행은 입력해도 P5로 제한됐다.
- 오른쪽 방향 패드는 P0/EB로 전환했고 완해 1회로 B7에 복귀했다. 왼쪽 방향 패드는 양 핸들을 N으로 복귀시켰다. 역행 감소 명령으로는 B7을 유지하면서 역행만 N으로 복귀했다.
- 약 120~136ms 입력은 2단 움직인 사례가 있었고 31~62ms 입력은 관측한 시험에서 1단 이동했다. 모듈은 40ms 입력, 100ms 해제 간격을 사용한다. 게임 프레임 지연과 입력 누락에 따른 불일치 가능성이 있다.
- HB 보정판의 진단 모드에서 P0/EB → P0/B0 → P0/B1 → P5/B7 → P2/B4 → P2/B0 → P0/B7 순서로 실제 HUD를 관찰했다. P2/B0에서 17.3km/h 주행을 확인했고 P0/B7에서 7.5km/h를 거쳐 0.0km/h까지 정차했다. 시험 종료 후 가상 컨트롤러와 게임을 종료했다.
- Windows 10 Pro 22H2 (19045)에서 가상 장치 및 게임 연동을 확인했다. HIDMaestro 어셈블리의 플랫폼 메타데이터에 따른 CA1416 빌드 경고가 발생하지만 해당 USB/IP 백엔드 동작은 위 시험에서 검증했다.
- HB 직접 할당 수정 후 기존 HID 측정 패턴 B0~B8/EB에서 게임의 N/HB/B1~B7/EB로 모두 독립 매핑되는 자동 검사와 HB 유지, B8=B7 유지, EB 적용 및 B7 복귀 상태 전이 검사를 통과했다.
- 수정본으로 실제 SLPH-00051 제동 EB → B8 → B1 → B0 → B1 → B8 조작을 시험했다. 송신 기록은 EB → B7 → HB → N → HB → B7에 대응했고 사용자가 게임 HUD의 모든 위치가 일치한다고 확인했다. 이후 실물 B8(게임 B7)을 유지하며 역행 P0~P5 왕복을 시험해 게임 역행과 제동 유지 모두 정상이라는 사용자 확인을 받았다. 실기 시험 기록은 로컬 빌드 폴더의 `dist/jrets-probe/live-211-hb.log`에 저장되어 있다.
- 실제 SLPH-00051로 주행 시험을 실시했다. 브리지 기록에서 완해, 역행 P1~P5, 역행 P0 복귀, 상용제동, HB 및 EB 전환을 확인했고 사용자가 실제 가속·감속·정차 동작이 정상이라고 확인했다.
- 이후 빠르게 역행을 복귀시킬 때 P0/P4 공통 HID 패턴이 P4로 판별된 기록이 1회 있었다. P1을 거쳐 P0으로 다시 이동하면 P0/B7 출력으로 복귀했다. 기존 HID 하드웨어의 동일 패턴 한계로 빠른 조작 후 HUD가 다르면 P0 재동기화를 수행한다.

- 버튼 매핑 실기 시험 중 HID 대기 핸들의 `ObjectDisposedException`으로 브리지가 한 차례 종료됐다. 공유 HID 읽기를 `ReadAsync` 작업의 완료를 기다리는 방식으로 수정했다. 수정본으로 다카사키에서 다카사키톤야마치와 이노까지 주행했다. HUD에서 81.2km/h 주행과 0.0km/h 정차를 각각 확인했다. 수정본을 11분 이상 실행하는 동안 종료 오류가 재현되지 않았으며 별도 HID 측정에서 8바이트 보고서 3,500개를 수신했다.
- 정차 구간에서 HUD와 브리지의 상대 제동값이 달라졌다. 이노역 정차 직후 HUD는 B4, 브리지의 마지막 목표는 B1이었다. 사용자는 해당 운전에서 게임이 정차 직후 B4를 자동으로 적용하는 것을 확인했다. 초기 시험과 수정본 기록은 `dist/jrets-probe/button-drive-initial.log`, `dist/jrets-probe/button-drive-live.log`, `dist/jrets-probe/button-drive-xinput.log`에 보관했다.

장시간 반복 운전과 다른 차량은 별도 검증이 필요하다.

참고: [HIDMaestro v2.4.2](https://github.com/hifihedgehog/HIDMaestro/releases/tag/v2.4.2), [JRETS 공식 매뉴얼](https://shared.fastly.steamstatic.com/store_item_assets/steam/apps/2111630/manuals/fe1b42f2a85bcf3d91fb1b608051b040827fa3a0/JR_EAST_TrainSimulator_Instruction_Manual_EN.pdf).
