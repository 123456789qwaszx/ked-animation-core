# M02 · 공유 원본과 두 배치

2026-12-16 · Studio 0.4.0 · [계획](STUDIO-MILESTONES.md) · [예제 따라 하기](STUDIO.md) · [실험 시작점](https://github.com/123456789qwaszx/ked-animation-core/tree/61a391b79d2c7e133a43504b6774eff26820fc1e) · [검사한 코드와 사용법](https://github.com/123456789qwaszx/ked-animation-core/tree/b7d4a54f4743ee62cf75d8c8be931385d5894713)

**M02.1~3 통과, M02.4 검증 중.** 공통 키를 바꾸면 두 컷인이 함께 변한다. 개별 배치에서 이름·시각·그림·위치만 바꾸면 원본과 다른 배치는 그대로다. Unity의 실제 렌더 대조가 남았다.

## 검토 장면

Windows ZIP의 `Counter.kedmotion`과 `Counter.motion.json`은 같은 예제 인스턴스에서 만든 편집 원본과 실행본이다. 1600 × 900, 30fps, 중심 원점, Y 위쪽 기준이다. 두 배치를 동시에 시작해 한 화면에서 비교한다. 각 사각 창은 1160 × 280, 그림은 1200 × 280이다.

| 장면 | 일반 반격 A | 보스 반격 B | 확인할 점 |
|---|---|---|---|
| 0f | 왼쪽 밖 | 왼쪽 밖 | 초기 상태에 잔상이 없다. |
| 5f | X 4, Y 174 | X 140, Y −174 | 원본 X 72에 각각 −68, +68을 더한다. |
| 8f | X −68, Y 174 | X 68, Y −174 | 두 초상화의 표정과 색이 다르다. 배치마다 impact 한 번이다. |
| 42f | 퇴장 시작 | 유지 | A만 퇴장을 시작한다. |
| 47f → 48f | 퇴장 중 → 숨김 | 유지 | A의 끝에서 B의 위치, 슬롯과 클리핑이 바뀌지 않는다. |
| 84f | 숨김 | 퇴장 시작 | B에서 원본을 열면 42f가 선택된다. |
| 89f → 90f | 숨김 | 퇴장 중 → 숨김 | 90f에는 두 그림과 프레임 모두 사라진다. |

기준 화면은 ZIP의 `Reference/Counter-00f.png`부터 `Counter-90f.png`까지 9장이다. 편집기의 격자와 주변 UI는 비교에서 제외한다. 컷인 예제에서 A를 선택한 상태로 캡처했다. 48f 이후의 ‘선택한 배치 밖’은 A에 대한 안내다.

## 설계와 실패 처리

- [편집 모델과 실행 변환](../src/Ked.Animation.Studio/Arrangement.cs)에서 원본 1개와 슬롯 1개를 참조한다. 원본 노드 ID를 각 배치의 대상으로 매핑할 때 변환 부모·표시 그룹·클리핑 입력도 각각 변환한다. 상위 노드가 배치의 X/Y 보정과 표시 범위를 가진다. 그림을 교체하면 해당 배치의 슬롯 이미지 채널만 제외한다. 초기화 시 최신 원본 키를 다시 따른다.
- [편집 세션](../src/Ked.Animation.Studio/Session.Placements.cs)은 실행 시각과 원본 시각을 분리한다. 배치 시각에서 시작을 뺀 다음 진입과 퇴장은 1배속, 가운데는 원본 유지 길이와 배치 유지 길이의 비율로 변환한다. 예제에서는 원본의 8~42f가 정지 포즈다. 다른 원본에 유지 중 동작이 있으면 그 속도가 달라진다. 고정 주기 보조 동작은 M05 범위다.
- 코어의 양끝 포함 규칙으로 8f에서 원본을 나눴을 때 같은 마커가 두 번 나왔다. [재현과 회귀 테스트](../tests/Ked.Animation.Studio.Tests/PlacementEditingTests.cs)를 남겼다. 실행본은 움직임 클립을 공유하고 배치마다 표시용 클립 하나에 변환한 마커를 한 번씩 넣는다. 예제의 실행 클립은 총 세 개다. 배치 끝에서 불투명도는 0이 되고 end 마커는 그 배치별로 한 번 발생한다. 직접 시크는 이벤트를 보내지 않는다.
- [저장 처리](../src/Ked.Animation.Studio/MotionFile.cs)는 두 배치가 있을 때만 편집 형식 `ked-motion-project/3`을 쓴다. /1과 /2의 읽기 경로를 유지한다. /3을 /2로 잘못 표시한 파일, 누락된 그림, 손상된 참조와 13f 이하 길이는 거부한다. 실행 형식은 `ked-motion/2`다. 실행 시 사용되는 표시 관계와 이미지가 포함된다. 기존 Core와 Unity 런타임 코드는 변경하지 않았다.

## 검증 기록

- Linux x64, .NET SDK 10.0.405 Release 빌드에서 오류와 경고가 0건이었다. Core 88개와 Studio 61개가 통과했다. 건너뛴 .NET 테스트는 없다.
- [렌더링한 편집기 입력](../tests/Ked.Animation.Studio.Tests/WindowTests.Placements.cs)에서 배치 모드의 K 차단, B의 그림 복원과 취소·재실행, 시작 0→5f, 길이 90→72f, 장면 71f→원본 42f를 확인했다. 원본 키를 99로 바꾸자 X 보정 180을 가진 B에서 279가 나왔다. 취소·재실행으로 편집 화면과 시각도 복원됐다.
- 14·15·48·90f에서 경계와 마커를 검사했다. 14f는 유지 길이 0으로 퇴장 시작이 우선한다. 잘못된 변경으로 다시 실행 이력이 사라지지 않는다. 기본 예제는 0~90f 양방향에서 재생과 직접 시크를 비교했다. 시작 7f, 길이 72f로 바꾼 예제는 저장 후 다시 열고 실행용 JSON을 역직렬화해 80프레임 × 3순서에서 변환·그림·표시 순서·알파·클리핑을 비교했다.
- [별도 Skia 실험](../tests/Ked.Animation.Studio.Tests/CompositingProbeTests.cs)에서 사선 PNG 알파 매트 96 × 64의 전 픽셀을 비교했다. 합성 후 테두리는 노란색을 유지했다. 두 장의 겹침에서 각 장을 50%로 낮추면 알파 192/255, 합친 뒤 낮추면 128/255였다. 정지 A/B는 20→11→12f 이동 시 B→A→B를 선택하고 [8, 16)에서 덮었다. 이 실험은 임시 버퍼가 필요한 지점을 보여 준다. 실제 Studio·Unity 합성 기능과 버퍼 예산은 M04에서 검토한다.

## 배포 확인

- [Windows x64 빌드](https://github.com/123456789qwaszx/ked-animation-core/actions/runs/49628640229)에서 Studio 61개가 다시 통과했다. 독립 실행 파일은 Golden Hour 창을 열고 응답한 뒤 정상 종료됐다. ZIP의 CRC와 GitHub SHA-256을 확인했다. 편집 원본과 실행본의 PNG 2개가 동일하고, 두 배치의 길이는 48f와 90f이며 실행본의 표시 관계는 8개다.
- 같은 커밋에서 [코어 패키지 소비 검사](https://github.com/123456789qwaszx/ked-animation-core/actions/runs/49628640266)와 [Unity 6000.3.26f1 참조 DLL 컴파일](https://github.com/123456789qwaszx/ked-animation-core/actions/runs/49628640018)이 통과했다. 이 검사는 Unity 테스트 코드까지 컴파일한다. Unity Editor에서의 실행은 아래 절차로 판정한다.
- 재현하려면 .NET 10 SDK에서 `dotnet build Ked.Animation.slnx -c Release`와 `dotnet test Ked.Animation.slnx -c Release --no-build`를 실행한다. 미리 만든 디렉터리의 절대 경로를 `KED_CAPTURE`에 지정하면 편집기 테스트에서 예제 두 파일과 기준 화면을 생성한다.

## Unity에서 남은 확인

1. 원본 그대로의 `Counter.motion.json`을 이 저장소의 `Assets/Counter.motion.json`으로 복사한다. Unity Test Runner의 Play Mode 탭에서 [CounterExportHasIndependentPortraitsAndOneImpactPerShot](../Assets/KedAnimation/Tests/KedPlayerTests.cs)을 개별 실행한다. 외부 예제 파일에 의존하므로 명시적 실행 대상으로 두었다.
2. [Unity로 가져오기](STUDIO.md#unity로-가져오기)에 따라 1600 × 900 Canvas에 연결한다. 자동 재생을 멈추고 `KedAnimationPlayer.Seek(f / 30d)`로 위 표의 시각을 순방향과 역방향으로 확인한다. 두 초상화와 창이 분리되는지, 48f에 A가 남는지, 90f에 모두 사라지는지 캡처한다.
3. Unity 버전, 결과와 화면 차이를 기록한 뒤 M02.4를 판정한다. 마스크 밖 누출, 다른 배치의 그림 혼입, 키 위치 또는 이벤트 횟수 불일치가 있으면 해당 항목을 다시 연다. 사선 매트와 그룹 투명도는 별도 실험으로 남겨 둔다.
