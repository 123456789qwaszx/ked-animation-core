# KED Animation Core

독립적인 C# 애니메이션 평가 라이브러리. 클립 한 벌을 여러 대상에 재사용하고, 타임라인에서 임의 시각으로 이동해도 같은 입력에 같은 포즈를 얻도록 설계했다. Unity 프로젝트의 `Assets` 밖에 두었다.

- **런타임** — .NET Standard 2.1, C# 8, 외부 NuGet 의존성 없음. 호스트가 시간과 실제 대상 쓰기를 담당한다.
- **편집 모델** — 축별 키와 독립 접선, 이산 속성, Quaternion, 사용자 속성, 비파괴 레이어와 마스크를 지원한다.
- **리그** — 부모와 자식, 피벗, 3D 변환, 불투명도, 드리븐 키, 스칼라 제약, 절차적 사인파를 지원한다.
- **교환 형식** — `ked-animation/1`. [예제](samples/effects.json)에서 팝업, 이모지, 전환 클립을 조합한다.

[구현 계획과 도구 경계](docs/PLAN.md) · [평가 및 파일 계약](docs/CONTRACT.md) · [자동 검증](tests/Ked.Animation.Core.Tests)

## 빌드

.NET 10 SDK가 설치된 환경에서 저장소 루트를 기준으로 실행한다.

```sh
dotnet restore Ked.Animation.slnx
dotnet test Ked.Animation.slnx --configuration Release --no-restore
dotnet pack src/Ked.Animation.Core --configuration Release --no-build --output artifacts
```

생성된 `Ked.Animation.Core.0.1.0.nupkg`을 로컬 패키지 원본에서 참조하거나 `src/Ked.Animation.Core/Ked.Animation.Core.csproj`를 직접 참조할 수 있다.

## 타임라인 미리보기

```csharp
using System;
using System.Collections.Generic;
using System.IO;
using Ked.Animation.Core;

var asset = AnimationJson.Deserialize(File.ReadAllText("samples/effects.json"));
var frame = asset.Rig.CreateFrame();
var hits = new List<MarkerHit>();

asset.Evaluate(0.12, frame);
Console.WriteLine(frame.Pose[new ChannelId("root", "scale.x")].Number); // 1.08

// 재생 구간을 통과했을 때만 호스트가 마커를 수집한다.
asset.CollectMarkers(1.0, 1.7, hits);
foreach (var hit in hits)
    Console.WriteLine($"{hit.Marker.Name} @ {hit.Time}"); // covered @ 1.4, release @ 1.6
hits.Clear();

// 시크와 역순 평가에는 이전 포즈나 마커 기록이 필요 없다.
asset.Evaluate(0.8, frame);
Console.WriteLine(frame.Pose[new ChannelId("image", "sprite")].Token); // 웃음
```

## 클립을 다른 대상에 사용하기

```csharp
float scale = 2, angle = 20;
var binding = new PoseBinding()
    .Bind(new ChannelId("root", "scale.x"), scale, v => scale = v.Number)
    .Bind(new ChannelId("root", "rotation.z"), angle, v => angle = v.Number);
var player = new Playback(asset["PopIn"]);
player.Seek(0.12);
binding.Apply(player); // scale ≈ 2.16, angle = 22
binding.Restore();     // scale = 2, angle = 20
```

`Playback`과 `PoseBinding`은 대상별로 보관한다. 위 예시는 클립의 두 트랙만 사용한다. 부모 변환과 드리븐 채널까지 필요하면 `Rig.Evaluate`의 결과인 `RigFrame`을 사용한다. 단순 시크는 이벤트를 호출하지 않는다.

## 적용 범위

기존 CharacterRig 도구는 Unity가 정한 계층과 컨트롤러 위의 모션 편집을 유지한다. 별도 연출 도구는 그림·그룹·피벗을 편집해 팝업, 컷인 외곽, 이모지, 전환을 만든다. 기존 대본, 이미지 로더, 렌더러, 화면 전환의 실제 장면 교체는 해당 호스트에 남는다. 이 저장소에는 두 도구와 Unity 어댑터가 포함되지 않는다.
