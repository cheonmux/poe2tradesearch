[![release](https://img.shields.io/badge/release-Download-brightgreen.svg)](https://github.com/cheonmux/poe2tradesearch/releases)
[![License](https://img.shields.io/badge/license-GPL%203.0-blue.svg)](https://github.com/cheonmux/poe2tradesearch/blob/main/LICENSE)
[![poe2tools](https://img.shields.io/badge/poe2tools.net-visit-orange.svg)](https://poe2tools.net/)

# POE2 거래소 검색 (Poe2TradeSearch)

**Path of Exile 2** 공식 거래소(한국 카카오 / 글로벌 GGG 듀얼 지원) 실시간 아이템 시세 검색 오버레이 프로그램입니다.

게임 내 아이템 위에서 **Ctrl+C** 또는 **게임패드 단축키(L3/R3 등)** 한 번이면 거래소 시세가 즉시 팝업으로 뜹니다. 단독 실행형 WPF 앱으로 가볍고, 설치나 회원가입 없이 압축만 풀면 바로 동작하며, 백그라운드 리소스를 거의 점유하지 않습니다.

> 원작: [phiDelPark/PoeTradeSearch](https://github.com/phiDelPark/PoeTradeSearch) (GPL 3.0)  
> POE2 포팅 및 개선 운영: [POE2TOOLS](https://poe2tools.net/)

---

## 주요 기능

### 1. 아이템 시세 검색 및 자동 파싱
- **한국/글로벌 서버 듀얼 지원**: 카카오게임즈(`poe.kakaogames.com`) 및 글로벌(`pathofexile.com`) 엔드포인트 완벽 대응 (글로벌 선택 시 영문 아이템명 자동 변환 쿼리).
- **실시간 리그 자동 연동 & 만료 시즌 자동 전환**: 새 시즌 오픈 시 공식 거래소 API에서 활성 리그 목록을 실시간으로 자동 갱신하며, 지난 시즌이 종료되었을 경우 현재 설정(SC/HC)에 맞춰 최신 리그로 자동 마이그레이션 및 저장.
- **정밀 로컬(특정) vs 글로벌 스탯 판별 엔진**: 무기 전용(공속/물피/치명타 등), 방어구 전용(방어도/회피/에쉴 등), 장신구(100% 글로벌)를 POE2 메커니즘에 따라 엄격 분리. 고유 무기에 붙은 회피(예: "다이바타의 바람" 창의 `회피 +100`) 등 교차 스탯도 올바른 글로벌 버전으로 자동 복원하여 매물 누락 방지.
- **스마트 모드 파싱 & 화이트리스트 자동체크**: 주요 핵심 모드(생명력/저항/공속/치명타/스킬레벨 등 55종) 자동 체크 및 DPS 계산 지원.
- **최저 롤 티어 검색(`ckMinTier`)**: `"41(39-42)"` 형태의 모드 수치에서 최저 롤(39)을 추출해 티어 매물 고속 검색.
- **빈 접두/접미 슬롯 자동 추가**: 희귀/마법 아이템의 남은 크래프팅 여유 슬롯 자동 반영.
- **마법(Magic) 아이템 베이스 복원**: 접두/접미 수식어를 자동 분리해 원본 베이스 아이템명으로 검색.

### 2. 화폐 및 보조 젬 시세 (poe.ninja 연동)
- 거래소 대량 검색 지연을 극복하기 위해 화폐 및 보조 젬 시세를 **poe.ninja** API(30분 캐시)로 즉시 조회.
- 엑잘티드 및 신성한(디바인) 오브 대응 실시간 시세 제공.

### 3. 게임패드 지원 (컨트롤러)
- 엑스박스 / 듀얼센스 등 XInput 컨트롤러 지원.
- **L3 (단독)** 또는 **R3 (단독)** 스틱 클릭 한 번으로 즉시 시세 조회.
- `RT + [A / X / Y / B / L3 / R3]` 조합키 설정 가능.

### 4. 게임 편의 기능 & UI 커스텀
- **원클릭 업데이트 알림 배너**: 새 버전 릴리스 시 메인 창 하단 전체 너비로 강조 배너가 표시되며, 클릭 시 즉시 릴리스 다운로드 페이지로 연결.
- **Ctrl + 마우스 휠 창고 탭 이동**: 마우스 훅을 통해 창고 화면에서 휠 스크롤로 좌우 탭 고속 이동.
- **인게임 채팅 매크로 단축키**: 은신처 이동(`F2`), 남은 몬스터 수 확인(`F5`), 사용자 정의 명령어 지원.
- **다크 테마 & UI 배율 스케일링**: POE 스타일 다크 테마 및 고해상도 모니터를 위한 100%~150% UI 배율 조절.
- **지능형 API Rate Limit 제어**: 거래소 요청 한도 실시간 추적 및 자동 쓰로틀링으로 IP 차단 원천 방지.

---

## 사용법

### 1. 설치 및 최초 실행

1. [Releases](https://github.com/cheonmux/poe2tradesearch/releases)에서 최신 버전 다운로드
2. 압축 해제 후 `Poe2TradeSearch.exe` 실행
3. **Windows Defender SmartScreen** 경고가 뜨면:
   - **추가 정보** 클릭 → **실행** 버튼 클릭
   - 코드 서명이 없는 프로그램이라 최초 1회만 표시됩니다. 이후 실행부터는 뜨지 않습니다.

### 2. 시세 검색

1. POE2 실행 후 인게임 아이템 위에서 **Ctrl+C**
2. 검색창이 자동으로 뜨며 시세를 조회합니다

> 기본 Ctrl+C 방식은 관리자 권한 없이도 동작합니다.

### 3. 단축키 변경 (Ctrl+C 대신 다른 키 사용)

Ctrl+C 대신 원하는 키(예: Ctrl+D 등)를 눌러 검색하고 싶을 때 사용합니다.

1. `Poe2TradeSearch.exe` 우클릭 → **관리자 권한으로 실행**
2. 검색창의 **설정** 아이콘 클릭
3. **단축키 모드** 선택 → 원하는 키 입력 → 확인
4. 이후 그 키를 누르면 Ctrl+C 없이 바로 검색됩니다

> 단축키 변경 기능만 관리자 권한이 필요합니다. (앱이 게임에 키 입력을 대신 전달하기 때문)

### 4. 종료

- 트레이 아이콘 우클릭 → **종료**
- 또는 창 오른쪽 위 **X 버튼** 클릭 → 종료 확인 창에서 **예** 선택

> 창 안의 **최소화** 버튼은 종료가 아니라 트레이로 숨기기입니다.

---

## 환경 설정 (GUI 및 설정 파일)

트레이 아이콘 우클릭 → **환경 설정** (또는 단축키 **F10**)을 열면 모든 설정을 그래픽 인터페이스에서 간편하게 변경할 수 있습니다:
- **리그 및 거래 서버 선택**: 한국(카카오) / 글로벌(GGG) 서버 및 실시간 활성 리그 드롭다운 선택
- **UI 스케일 & 테마**: 100% ~ 150% UI 배율 조절 및 다크/라이트 테마 전환
- **단축키 & 게임패드**: 작동키, 인게임 매크로(F2/F5), 게임패드 단축키(단독 L3/R3 또는 RT 조합)
- **창고 탭 이동**: Ctrl+마우스 휠 스크롤 창고 탭 이동 활성화

### 설정 파일 위치
- **사용자 설정 저장 경로**: `%APPDATA%\Poe2TradeSearch\Config.txt`
- 앱 업데이트 시에도 사용자의 개인 설정이 초기화되지 않고 안전하게 보존됩니다.

---

## 개발환경

- Windows 10/11
- .NET Framework 4.8
- Visual Studio 2022

### 빌드 방법

```
"C:\Program Files\Microsoft Visual Studio\18\Community\MSBuild\Current\Bin\MSBuild.exe" Poe2TradeSearch.sln /p:Configuration=Release /p:Platform="Any CPU" /t:Build /v:minimal
```

빌드 결과물: `bin\Release\Poe2TradeSearch.exe`

---

## 라이선스

[GPL 3.0](LICENSE) — 원작자 phiDelPark의 라이선스를 따릅니다.
포팅 및 수정: © 2026 [POE2TOOLS](https://poe2tools.net/)
