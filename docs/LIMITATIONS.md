# 외부 의존성 및 알려진 제한

## 라이선스와 배포

- MetroBridge 자체 소스 및 문서: MIT (LICENSE 참조).

- .NET Framework 4.8/4.8.1 및 Windows WinMM, WinForms, SerialPort: Windows 및 Microsoft .NET 런타임의 시스템 구성요소. HID 및 SetupAPI도 Windows 기본 구성 요소다. 별도 DLL을 재배포하지 않는다.
- 외부 관리 라이브러리 및 NuGet 패키지 없음.
- SerialLoom: 별도로 사용자가 설치하는 MIT 라이선스 프로젝트. 프로그램 배포물에 포함하지 않는다. https://github.com/RahulP5/SerialLoom
- Microsoft-signed usbip-win2 드라이버는 SerialLoom 설치 프로그램의 구성 요소다. 이 배포물에 포함하지 않는다.

## 제한

- Windows SetupAPI와 HID API를 직접 사용한다. 실측 VID_0925&PID_8888, 조이스틱 8바이트 입력 보고서 형식에 한정하여 지원한다.
- P0/P4는 완전히 동일한 정지 보고서를 가진다. 관측된 위치 및 이동 이력으로 보정한다. 매우 빠른 왕복 최종 시험 5회 중 4회에서 복귀 P0가 P4로 판별되었고, Denconv PSFake ON도 같은 최종 상태에서 SIG 4를 표시했다. P0 동기화로 복구할 수 있으나 입력이 누락된 경우의 정확한 절대 위치는 보장되지 않는다.
- 제동 추가 코드 C0, 80, 50, 10, 40 및 공통 F0은 Hmmsim Metro 노치에 직접 배정하지 않고 이전 확정 제동 위치를 유지한다. 직통제동용 추가 실측은 measurements/brake-extended.json에 보존되어 있다.
- 버튼과 역전기 등 값은 공식 허용 범위만 검증한다. 게임의 수용 및 반복 문맥은 실기 검증 대상이다.
- 연결 해제 송신은 물리 시리얼 연결이 유지되어 있을 때만 시도할 수 있다. 결과를 보장할 수 없다.
- 진단 이벤트 로그는 실행 중 UI에 표시하고 LocalAppData/MetroBridge/events.log에 기록한다. 약 1MiB에서 events.previous.log로 순환 보관한다.
- 실제 HID GUI 입력, P0 동기화, USB 분리/재연결은 확인했다. 가상 COM 및 311025 차량 정차 상태의 실제 게임 연동은 검증했다. 311070 차량에서 저속 실제 출발, 가속, 타행과 상용제동 후 정차까지 확인했다. 다른 차량과 고속·장시간 운전은 미검증이다.

- 시작 전에 저장된 장치나 포트가 아직 없는 경우 새로 고침하여 직접 연결해야 한다. 연결 중 분리된 동일 장치에 대한 재시도와 구분된다.




- 311025 차량에 시간표등이 없어 TLS의 실제 반응은 311070 차량에서 확인했다. 교직절환과 회생제동차단 버튼은 정차 상태에서 검증했다.

