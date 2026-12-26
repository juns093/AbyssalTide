# AbyssalTide

배를 몰아 바다를 항해하고, 해적과 싸우고, 던전을 공략하는 **3D 해양 액션 RPG**입니다.

> 현재 개발 중인 프로토타입입니다.

`Unity 6` `C#` `URP` `HLSL` `3D` · 제작: IdiotGames

![타이틀 화면](Screenshots/01-title.jpg)
![마을이 있는 섬](Screenshots/02-village.jpg)
![해상 전투](Screenshots/03-sea-battle.jpg)
![검사 전투](Screenshots/04-swordsman.jpg)
![총잡이 전투](Screenshots/05-gunner.jpg)

## 주요 기능

- **항해**: 돛, 타륜, 닻을 직접 다루고 바람과 파도의 영향을 받습니다.
- **해상전**: 대포를 조준해 쏘고, 선체에 구멍이 나면 물이 차오릅니다.
- **두 가지 직업**: 검사와 총잡이가 서로 다른 스킬과 각성을 가집니다.
- **던전**: 시드로 방과 통로를 만드는 절차적 생성과 보스 패턴
- **생활 요소**: 인벤토리, 보관 상자, 수면, 세이브, 낮과 밤
- **직접 만든 셰이더**: 바다, 하늘, 회화풍 렌더링, 수중 화면, 스킬 이펙트

## 조작

| 키 | 동작 |
|---|---|
| WASD / 마우스 | 이동 / 시점 |
| 좌클릭 | 기본 공격 |
| 우클릭, Q, E, R, Z, X, C, V, T | 스킬 입력 |
| Shift / Space | 대시 / 점프 |
| Ctrl | 잠수 |
| F | 상호작용 |
| M | 지도 |

## 코드 구조

| 경로 | 내용 |
|---|---|
| `Assets/Scripts/Characters` | 캐릭터 이동과 절차적 자세 |
| `Assets/Scripts/Combat`, `Skills` | 피해 처리, 직업별 스킬 |
| `Assets/Scripts/Sea`, `World` | 해적선, 대포, 배, 파도, 바람 |
| `Assets/Scripts/Dungeons`, `Enemies` | 던전 생성, 적과 보스 |
| `Assets/Scripts/Items`, `UI` | 인벤토리, HUD, 지도 |
| `Assets/Editor` | 배, 캐릭터, 월드 제작용 에디터 툴 |
| `Assets/**/Shaders`, `Assets/Rendering` | 셰이더 |

## 저장소 안내

이 저장소에는 **직접 작성한 코드와 프로젝트 설정**만 들어 있습니다. 씬, 프리팹, 모델, 텍스처, 사운드, 폰트는 외부 에셋의 라이선스 문제와 용량 때문에 제외했습니다. 그래서 내려받아 바로 플레이할 수는 없고, 코드 열람용입니다.

- Unity 버전: `6000.3.11f1`
- 사용 패키지: [`Packages/manifest.json`](Packages/manifest.json)
