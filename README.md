# Hmmsim Metro 컨트롤러 브리지

TAITO SLPH-00051 + ELECOM JC-PS101USV용 Windows x64 컨트롤러 브리지. Hmmsim Metro의 Arduino 인터페이스와 JR EAST Train Simulator 211계 연동을 지원한다.

## 다운로드

[GitHub Releases](https://github.com/hanabi-flex/hmmsim-controller-bridge/releases/latest)에서 Windows x64 배포 ZIP을 내려받을 수 있습니다.

## 실행

1. Windows 10 22H2 x64 및 .NET Framework 4.8 이상을 준비한다.
2. 배포 ZIP을 풀고 MetroBridge.exe를 실행한다. 소스 작업 폴더에서는 dist/MetroBridge.exe를 실행한다.
3. [사용 설명서](docs/USER.md)에 따라 조작부를 등록하고 가상 COM 쌍으로 게임을 연결한다.

실제 SLPH-00051 + JC-PS101USV에서 HID 입력과 정규 노치, 버튼, USB 탈착을 확인했다. P0/P4는 동일 보고서로 매우 빠른 이동에서 오판할 수 있으며 실제 P0에 놓고 수동 동기화한다. SerialLoom 0.5.2 COM10↔COM11 및 311025 차량의 정차 상태에서 정수·소수점 역행 및 제동 연동을 실제 확인했다. 311070 차량에서 사용자 설정 버튼과 실제 저속 가속, 제동, 정차도 확인했다. 다른 차종 및 고속·장시간 운전은 미검증이다.

## 빌드 및 검사

전체 소스 작업 폴더에서 Windows PowerShell을 열고 `.\build.ps1`을 실행한다. Windows 내장 .NET Framework C# 컴파일러를 사용하며 NuGet 복원이 필요 없다. 브리지, 테스트 도구, HID 원시 진단 도구가 dist에 생성된다. 개발한 PC에서 .NET Framework 4.8.1 및 Windows 10 22H2(빌드 19045)를 확인했다.

## JRETS 211계 (실험 모드)

배포 ZIP에서 `jrets/Jrets211Bridge.exe`를 실행한다. `jrets/Jrets211Settings.cmd`에서 A/B/C/SELECT/START 버튼을 설정할 수 있다. .NET 10 Desktop Runtime과 USB/IP 호스트 드라이버가 필요하다. 소스 작업 폴더에서는 .NET 10 SDK로 `.\build-jrets.ps1`을 실행해 `dist/jrets`에 빌드한다. 실행 절차와 검증 범위는 [JRETS 211계 실험 모드](docs/JRETS-211.md)를 참조한다.

- [아키텍처 및 요구사항](docs/ARCHITECTURE.md)
- [프로토콜](docs/PROTOCOL.md)
- [가상 COM 및 사용자 설명서](docs/USER.md)
- [시험 절차와 결과](docs/TESTS.md)
- [의존성 및 알려진 제한](docs/LIMITATIONS.md)

소스 코드는 src, 테스트 코드는 tests, 실행 파일은 dist에 있다.


- [HID 실제 컨트롤러 검사 결과](measurements/hid-live-results.md)

- [SerialLoom 및 Hmmsim Metro 실제 연동 결과](measurements/hmmsim-serial-integration-results.md)

- [사용자 버튼 매핑 및 실제 주행 검증](measurements/hmmsim-button-driving-results.md)

## 라이선스

[MIT](LICENSE). 변경 기록은 [CHANGELOG.md](CHANGELOG.md)를 참고하세요.

