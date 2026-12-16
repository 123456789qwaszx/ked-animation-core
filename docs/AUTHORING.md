# 애니메이션 원본과 실행 타임라인

## 사용 경로

[effects.project.json](../samples/effects.project.json)을 기준으로 한다. 팝업과 컷인 창에 PopIn을 공유하고 팝업 하위에 이모지를 배치했다. 전환은 호스트 1초부터 재생한다.

| 목적 | API | 데이터 |
|---|---|---|
| 원본 열기 및 저장 | AnimationDocument.Load / Save | ked-animation-project/1 |
| 저작 도구 미리보기 | document.Compile(preview: true) | 편집용 Mute와 Solo 반영 |
| 실행 데이터 출력 | AnimationJson.Serialize(document.Compile()) | ked-animation/2 |
| 플레이어에서 열기 | AnimationJson.Deserialize | ked-animation/1 또는 ked-animation/2 |
| 프레임 재현 | asset.Evaluate(time, frame) | RigFrame |
| 재생 구간 알림 | asset.CollectMarkers(from, to, hits) | MarkerHit 목록 |

편집 원본은 .NET 10 저작 라이브러리에서 관리한다. Unity에는 .NET Standard 2.1 코어와 실행 데이터만 전달한다. 편집 ID와 접선 모드를 복원할 때는 원본 파일을 사용한다. v1 파일은 기존 실행 API로 읽고 쓸 수 있다. 편집 문서 자동 변환과 CharacterRig motions/2 이전은 포함하지 않는다.

## 대상과 시간

- **ClipDocument**는 공유 모션이다. 이름 변경으로 참조가 깨지지 않도록 런타임 클립명과 노드 키에는 편집 ID를 사용한다. ID는 문서 내에서 고유하다. 표시명은 바꿀 수 있다.
- **ClipInstance**는 클립의 특정 사용처다. Targets에서 논리 노드 이름을 실제 노드 ID에 매핑한다. 생략한 이름은 그대로 사용한다. 마스크는 원본 채널에 먼저 적용한다. 활성 채널이 같은 목적지로 겹치거나 형식이 다르면 컴파일을 거부한다.
- **TimelineLayer**는 순서대로 합성할 배치 목록이다. 기본 모드는 목록 순서대로 실행하며 가중치는 각 배치에 곱한다. 레이어 간에는 아래에서 위로 순서대로 적용하므로 앞선 결과가 다음 합성의 입력이다.
- **AnimationTimeline**은 레이어와 마커를 한 호스트 시계에서 평가한다. v1 자산도 Timeline을 통해 조회할 수 있다. v2에서는 기존 Layers 속성이 비어 있다. v2의 논리적 원본을 직접 Rig에 평가하면 대상 매핑이 빠지므로 배치된 Timeline을 사용한다.

Start와 Length는 호스트 초, SourceIn과 SourceOut은 클립 내부 초다. SourceOut을 생략하면 원본의 끝을 따른다. Length를 생략하면 사용 구간을 속력으로 나눈 길이를 따른다. Length가 명시되면 원본을 늘려도 배치 길이는 고정된다. 속도가 음수면 잘라낸 구간 끝부터 시작한다. Loop와 PingPong도 잘라낸 구간 안에서 진행하고 범위 밖 마커를 제외한다. 양끝은 포함하므로 일반 가산 레이어에서 맞닿는 두 배치에 영이 아닌 키가 있으면 경계에서 함께 합성된다.

예제에서 0.12초의 팝업 배율은 1 × 1.08이다. 0.06초에 시작한 컷인 배율은 2 × 0.94다. 두 배치가 발생시킨 마커는 LayerIndex와 InstanceIndex로 구분한다. 시크에는 마커 수집을 호출하지 않는다.

## 편집과 원본 연결

```csharp
var history = new EditHistory(document);
history.Commit(d => d.Clips[0].Tracks[0].Curve!.Keys[1].Value = 1.5f);
history.Commit(d => d.MakeIndependent("b").Tracks[0].Curve!.Keys[1].Value = 2f);
history.Undo();
var shared = history.Read().Compile(preview: true);
history.Redo();
var independent = history.Read().Compile(preview: true);
```

- 첫 수정은 두 배치에 반영된다. 독립 복제를 실행하면 해당 배치의 클립 참조만 변경된다. 복사한 트랙, 키, 마커도 새 ID를 얻는다. 편집기 선택은 ID로 유지한다.
- EditHistory는 편집이 끝날 때 검증한 문서 스냅샷을 보관한다. 기본 100회, 실패한 변경은 기록하지 않는다. 드래그 중에는 같은 초안을 사용하고 손을 뗄 때 한 번 Commit한다. 매 프레임 직렬화하지 않는다.
- 잠긴 레이어에서 배치를 삭제하거나 변경하려면 먼저 잠금을 해제해야 한다. 잠금은 EditHistory 트랜잭션과 MakeIndependent에 적용한다. 공유 원본의 편집과 원시 DTO 직접 변경은 별개다. 빈 캔버스는 저장 및 실행 취소가 가능하다. 평가에는 유효한 리그와 완성된 클립이 필요하다.
- 이름, 선언, 접선 모드, 선택적 길이, 레이어 잠금 및 미리보기 상태는 원본에 저장한다. 알 수 없는 필드는 원본 로드에서 거부한다. 호스트 전용 선택·줌·스크롤 상태는 호스트가 보관한다.

## 곡선 도구

CurveDocument의 Keys는 ID로 선택하며 Build가 입력 순으로 정렬한다. 기울기는 값/초다. 드리븐 키에서는 값/컨트롤러 입력 단위다. FPS는 편집 프레임을 초로 변환할 때 사용한다.

| 기능 | 규칙 |
|---|---|
| Manual / Flat | 직접 지정한 기울기 / 0 |
| Linear | 각 핸들이 향하는 이웃과의 기울기 |
| Auto | 양쪽 이웃을 잇는 직선의 기울기. 양끝은 한쪽만 사용 |
| Clamped | 극점에서 수평으로 만들고 이웃의 값 범위 안으로 핸들을 제한 |
| Unify | 선택한 핸들의 계산된 기울기를 양쪽 수동 핸들에 복사한다. 길이는 독립 유지 |
| Linked / SetHandle | 연결 상태에서 편집하면 반대편 기울기도 갱신한다. Linked를 false로 두면 분리한다. |
| Transform | 여러 키의 입력과 값을 피벗 기준으로 확대·축소·이동한다. 기울기도 보정한다. 입력 순서 반전이나 키 충돌은 거부한다. |
| InsertPreserving | 기존 구간 내부를 분할한다. 가중 Cubic은 시간 좌표까지 분할한다. 주변 자동 접선은 기존 모양을 지키도록 수동으로 고정한다. |

삽입한 키의 값은 float 정밀도다. 분할 결과에 수직 핸들이 필요하거나 정규화한 가중치가 0~1을 벗어나면 기존 곡선을 변경하기 전에 거부한다. 이 규칙들은 KED가 정의한 동작이다.

## 합성과 제약

일반 Override 두 개의 가중치가 각각 0.5이고 값이 100, 200이면 기준 0에서 125다. 직접 전환하려면 한 TimelineLayer에 시간 순으로 두 배치를 넣고 Crossfade를 켠다. 겹친 구간의 중간값은 150이다. 이 결과에 레이어 가중치를 한 번 적용한다.

- 직접 전환은 두 배치의 매핑 후 채널 집합과 형식이 동일한 Override에 지원한다. 실수는 선형, 회전은 Slerp, 그림은 중간점에서 교체한다. 트랙 나열 순서가 달라도 목적지로 연결한다.
- 겹치는 배치의 기본 가중치는 1, 별도 WeightCurve는 생략한다. 해당 방향의 페이드는 생략하거나 겹친 길이와 같게 한다. 이때 페이드를 두 번 곱하지 않는다. 세 배치 중첩, 겹친 구간 내의 추가 페이드와 나가는 배치의 HoldEnd는 허용하지 않는다.
- Rig.CanKey와 DriverOf로 채널 편집 가능 여부와 연결된 규칙을 확인한다. Follow, DrivenKey, Sine 결과 채널에 직접 쓰는 v2 배치는 거부한다. Limit만 적용되는 입력 채널은 편집 가능하다.
- 전체 대상은 PoseBinding.Apply로 복구와 합성을 한 번에 처리한다. 다른 시스템도 같은 대상을 제어할 때는 단일 클립에 ApplyChannels를 쓰고 소유권을 넘길 때 RestoreChannels를 호출한다. 런타임의 소유권 이전과 장면 전환 정책은 호스트 책임이다.

## 검증 범위

[배치 및 합성](../tests/Ked.Animation.Core.Tests/PlacementTests.cs), [시간 경계](../tests/Ked.Animation.Core.Tests/BoundaryTests.cs), [프로젝트 재편집](../tests/Ked.Animation.Core.Tests/AuthoringTests.cs), [곡선 삽입](../tests/Ked.Animation.Core.Tests/CurveEditingTests.cs)을 각각 검사한다. [패키지 검사](../tests/Ked.Animation.PackageSmoke/Program.cs)는 생성한 NuGet 파일만 참조해 0~72프레임을 비교한다. Unity 좌표와 피벗 단위, 실제 이미지, 가림 상태, 셰이더, IL2CPP는 이후 Unity 연결 단계의 검증 항목이다.
