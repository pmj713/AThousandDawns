# itch.io 페이지 입력값 (일조천회 0.1.0)

표지 · 스크린샷 파일: `Builds/Release/itch/` (cover_630x500.jpg, bamboo.jpg, blood_buddha.jpg, iron_dragon.jpg, ogre.jpg, death_knight.jpg, heavenly_demon.jpg)

## 기본
- Title: 일조천회 · A Thousand Dawns
- Project URL: a-thousand-dawns  (→ https://<계정>.itch.io/a-thousand-dawns)
- Short description / tagline: 쓰러져도 다시, 천 번의 새벽. 수묵 무협 회귀 로그라이트 액션.
- Classification: Games
- Kind of project: Downloadable
- Release status: In development
- Pricing: No payments (무료)
- Uploads: butler로 올려요 (아래 명령). 채널 이름 windows → 플랫폼 Windows로 자동 표시
- Genre: Action
- Tags: roguelite, action, martial-arts, wuxia, ink, boss-battle, korean
- Cover image: cover_630x500.jpg
- Screenshots: bamboo.jpg, blood_buddha.jpg, iron_dragon.jpg, ogre.jpg, death_knight.jpg, heavenly_demon.jpg
- Trailer: (선택) 유튜브에 올리면 그 주소를 Gameplay video or trailer에 넣어요
- Visibility: Public

## Description (본문에 붙여 넣기)

수묵화 속 무림을 달리는 회귀 로그라이트 액션.
쓰러지면 마을의 아침으로 돌아와, 회귀할수록 강해지는 무인이 되어 천마총 끝의 천마에게 다시 도전하세요.

■ 네 지역
죽림 · 폐사찰 · 장강 수채 · 천마총. 층마다 갈림길을 고르고 방을 하나씩 비워 나가요.

■ 고수와 보스
녹림왕, 청죽객, 철권 마웅, 파계승 혜광, 혈불, 수채주 철룡, 혈영검마, 그리고 천마. 저마다 다른 패턴을 예고 장판으로 읽고 피하세요.

■ 차원 겹침
무림 사이로 판타지가 스며들어요. 오우거, 데스나이트, 고블린 족장, 다크 엘프 같은 낯선 적이 섞여 나와요.

■ 기물과 경맥도
방을 비울 때 얻는 기물을 경맥도에 끼워 키워드(열양 · 빙백 · 뇌정 · 강기 · 금강 · 경공 · 마도 · 정종)를 쌓아요.

■ 초식과 절초
비급으로 초식을 바꾸고, 기세를 모아 절초를 터뜨려요. 검과 비도 중 하나를 골라 싸워요.

■ 회귀록
회귀할 때 얻는 기억으로 매화나무의 봉우리를 피워 새 시스템과 성장을 열어요.

조작
WASD 이동 · 좌클릭 평타 · 우클릭 초식 · Space 대시 · Q 절초 · R 금창약 · F 상호작용 · E 경맥도 · Esc 일시정지
(설정에서 키를 바꿀 수 있고, 게임패드도 지원해요)

권장 사양
Windows 10/11 64비트 · DirectX 11 이상 · 저장 공간 약 1GB

첫 공개 빌드(0.1.0)예요. 밸런스와 연출을 계속 다듬고 있어요.
소스와 변경 기록: https://github.com/pmj713/AThousandDawns

## butler 명령 (PowerShell)

1. butler 받기: https://itchio.itch.io/butler 에서 Windows 64-bit를 받아 압축을 풀어요 (itch 앱을 깔면 같이 들어 있어요)
2. 로그인 (브라우저가 열리면 허락):
   `butler login`
3. 업로드 (`<계정>`을 itch 사용자 이름으로):
   `butler push "C:\Users\mbc\Documents\Unity_P\AThousandDawns\Builds\Release\AThousandDawns_v0.1.0_Windows.zip" <계정>/a-thousand-dawns:windows --userversion 0.1.0`
4. 처리 상태 확인:
   `butler status <계정>/a-thousand-dawns`
