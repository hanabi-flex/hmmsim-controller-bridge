# 시리얼 인터페이스

공식 문서 https://www.jeminie.kr/Arduino 확인 근거.

- 115200 baud, 8 data bits, parity 없음, 1 stop bit, ASCII
- 50~100ms 송신 간격, 기본 100ms
- 콤마로 구분된 key=value 쌍을 세미콜론으로 종료한다. 줄바꿈을 추가하지 않는다.
- PowerNotch: 0~4. 공식 투핸들 예제에서 double을 문자열로 변환하여 보내지만 311025 차량에서 1.0, 1.8, 2.5, 3.3, 4.0이 HUD에 정확히 표시됨을 실기 확인했다.
- BrakeNotch: 정수 0~9. 차종별 의미가 다르며 311025에서는 0~7이 중립/상용제동, 8이 EB, 9가 핸들 취거로 확인되었다. 사용자 결정으로 현 매핑(B8=8, 물리 EB=9)을 유지한다.
- DSD: On/Off
- Reverser: Forward/Neutral/Off/Backward
- ADS: AC/DC
- ELBCOS: Normal/Cut
- WWS: Off/1/2/3/4 또는 Reset/Off/On (차종에 따른 값)
- 나머지 스위치 키의 허용 집합은 src/Core.cs의 Protocol.Switches 참조.

예시: PowerNotch=2.5,BrakeNotch=0;

미전송 DSD 및 Reverser 키는 생략한다. 공식 문서 샘플은 일부 키만 포함한 프레임을 보여주며 실제 키 생략 시 이전 상태 유지 여부는 게임 검증 대상이다. 버튼의 반복, 전환, 단발 송신 및 연결 해제 동작도 실제 게임에서 확인한다.

수동 명령과 송신 드라이버도 같은 문법 검증을 거친다.

