# HID 입력 모듈 실기 검증 (2026-12-20)

장치: TAITO SLPH-00051, ELECOM JC-PS101USV, VID_0925&PID_8888. 실제 장치의 보고서 길이 8바이트. 실측 도구는 프로그램과 같은 Joystick.Read, Calibration.MeasuredHid, Engine, Protocol을 사용했다. COM 포트나 Hmmsim Metro로 송신하지 않고 생성 프레임을 기록했다.

## 구현 및 결과

- HID 장치 열거와 실제 입력 보고서 읽기: PASS.
- 기존 21개 조작부의 실측 패턴을 HID 장치에 자동 등록: PASS.
- 최초 P0/P4 동일 보고서 판별 불가: 동기화 전 프레임 차단 확인 PASS.
- P0 수동 동기화: 실제 P0에서 프레임 0/0 생성 확인 PASS.
- HID 역행 무단 보고서 (byte[1] bit 0 = 0, byte[3] = 0x7F): 실제 이동 시 발견. 위치 이력을 보존하고 출력 필터는 무단 구간에서 후보 시간을 재설정한다.

### 역행 정규 단계 (정방향 및 역방향)

| 물리 위치 | 출력 PowerNotch |
|---|---:|
| P0 | 0 |
| P1 | 1 |
| P2 | 1.8 |
| P3 | 2.5 |
| P4 | 3.3 |
| P5 | 4 |

정방향 6개와 복귀 5개 위치를 모두 확인했고, 단계별 정지 실측에서 P0/P4 보정은 정상 작동했다. 로그: hid-live-verified.txt.

### 빠른 이동

- 첫 수정 버전에서 빠른 P0→P5→P0 왕복 2회, 양 끝의 출력 정상. hid-live-verified.txt.
- 다음 수정에서 실제 정규 노치가 설정된 안정화 시간 동안 유지되도록 필터를 개선했다.
- 매우 빠르게 복귀할 때 P1 보고서까지 누락되어 P5→P2→P0/P4가 관찰되었다. P2 진입 방향을 반영한 추가 보정을 구현했다. 이전 방향을 알 수 없으면 차단한다. hid-live-final.txt.
- 최종 초고속 왕복 5회에서 첫 회 정상, 나머지 4회 복귀 P0를 P4로 판별했다. 로그에는 P5에서 직접 P0/P4 공통값으로 들어오는 입력이 기록되었다. hid-live-direction-retest.txt.
- 같은 최종 상태에서 Denconv 4.18, PSFake ON도 물리 P0에 SIG 4를 표시하는 것을 직접 확인했다. 동일 HID 보고서는 정지 위치의 두 경우를 모두 표현하므로 해당 USB 변환기로 절대 위치 전체를 항상 복원할 수 없다. 프로그램의 P0 동기화 시 복구 확인. hid-live-resync.txt.
- 결론: 일반 단계별 조작 PASS, 극단적 빠른 복귀 FAIL. 물리 위치와 표시가 다르면 실제 P0에 놓고 P0 동기화를 누른다. 실측하지 않은 빠른 이동의 성공을 보장하지 않는다.

### 제동 및 버튼

- B0~B8, EB=9 출력 생성 PASS.
- B8~EB 추가 위치 C0, 80, 50, 10, 40 및 공유 F0 코드에서 직전 확정 제동 유지 PASS.
- A, B, C, SELECT, START 단독 눌림/해제 PASS.
- P4/B4/A와 A+SELECT 동시 조작, PowerNotch=3.3, BrakeNotch=4 유지 PASS.
- 첫 연결을 P4/B4/A 상태로 재현하였을 때 동기화되지 않은 역행을 차단 PASS. hid-live-startup-ambiguous.txt.

### 실제 GUI 장치 탈착

- HID 장치 자동 선택, 입력 연결, 동기화 필요 표시 PASS.
- P0 동기화 버튼 사용 후 P0/B0 및 0/0 출력 표시 PASS.
- USB를 분리했을 때 입력 연결 실패 표시, 프로그램 계속 실행, 출력 표시 비움 PASS.
- 동일 USB 포트에 재연결 후 HID 입력 연결 복귀, 기존 이력 폐기 및 P0/P4 동기화 필요 상태 확인 PASS.
- 다시 동기화 후 0/0 표시 PASS.
- 실제 COM 통신 및 게임 내 동작, 차량 소수점 지원, DSD/역전기 등 게임 동작: NOT TESTED.

## 실측 자료

- hid-live-power.txt: 초기 버전의 역행 무단 코드로 인한 보정 실패 기록.
- hid-live-verified.txt: 단계별 양방향, 빠른 왕복, 제동, 버튼 및 동시 입력.
- hid-live-final.txt: 출력 필터 개선 및 P2 중간 보고서 누락 검증.
- hid-live-direction-retest.txt: P2 방향 보정 후 초고속 왕복 5회 (정상 1, P0 복귀 오판 4).
- hid-live-startup-ambiguous.txt, hid-live-resync.txt: P4 시작 차단 및 P0 동기화 출력.
