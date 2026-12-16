# KED Animation Core 0.3.0

독립적인 C# 애니메이션 평가 라이브러리. 클립 한 벌을 여러 대상에 재사용하고, 타임라인에서 임의 시각으로 이동해도 같은 입력에 같은 포즈를 얻도록 설계했다. Unity 프로젝트의 `Assets` 밖에 두었다.

- **런타임** — .NET Standard 2.1, C# 8, 외부 NuGet 의존성 없음. 호스트가 시간과 실제 대상 쓰기를 담당한다.
- **저작 라이브러리** — .NET 10용 Ked.Animation.Authoring은 편집 문서, 공유 모션과 복제, Undo/Redo, 곡선 편집을 제공한다. 코어에서 저작 라이브러리를 참조하지 않는다.
- **편집 모델** — 축별 키와 독립 접선, 이산 속성, Quaternion, 사용자 속성, 비파괴 레이어와 마스크를 지원한다.
- **리그** — 부모와 자식, 피벗, 3D 변환, 불투명도, 드리븐 키, 스칼라 제약, 절차적 사인파를 지원한다.
- **저장 형식** — [편집 원본](samples/effects.project.json)은 `ked-animation-project/1`, 배포용 타임라인은 `ked-animation/2`를 사용한다. [기존 실행 예제](samples/effects.json)의 `ked-animation/1`도 지원한다.

[저작 및 변환 가이드](docs/AUTHORING.md) · [구현 계획과 도구 경계](docs/PLAN.md) · [평가 및 파일 계약](docs/CONTRACT.md) · [자동 검증](tests/Ked.Animation.Core.Tests)

## Motion Studio에서 편집

[개발 순서와 마일스톤](docs/STUDIO-MILESTONES.md) · [M01 재검사](docs/STUDIO-M01.md) · [M02 공유 컷인](docs/STUDIO-M02.md) · [기능별 검수표](docs/STUDIO-ACCEPTANCE.md)

[Motion Studio 0.9.0-preview.3](docs/STUDIO.md)은 팝업, 컷인 창, 이모지와 전환을 만드는 독립 편집기다. 저장소 루트에서 `dotnet run --project src/Ked.Animation.Studio`로 실행하거나 GitHub Actions의 Motion Studio 작업에서 Windows x64 ZIP을 받는다. [연쇄 반격](docs/STUDIO-M07.3.md)에서 두 컷을 한 합성으로 공유하고 배치별 효과와 타이밍을 비교한다. [별빛 반동](docs/STUDIO-M07.2.md)에서는 강조 속성 하나로 별의 크기와 여우의 섬광을 제어하고 원본 위에서 회전 보정을 비교한다. [별빛 점프](docs/STUDIO-M07.1.md)에서는 궤적을 고정해 가속 전후를 비교하고 피커로 선택한 두 별만 착지 포즈로 바꾼다. 기본 예제의 여우 이모지에서 전체 포즈를 24프레임에서 29프레임으로 옮기고 윙크 길이는 따로 조절할 수 있다. 30프레임을 보면서 24프레임의 접선을 수정하고 드래그 중에도 결과를 확인할 수 있다.

- [캔버스 도구](docs/STUDIO-M06.5.md)에서 Q 선택, W 이동, E 회전, R 배율, D 피벗을 쓸 수 있다. 겹친 그림은 우클릭으로 고르고 **선택 고정**으로 보호한다. 기본 **자유** 조작도 유지한다.
- **제작 예제**에서 팝업·이모지·반격 컷인·사선 전환·피격 효과를 연다. ZIP의 Production에 편집본, 수정본, 실행용 JSON과 기준 그림을 담았다. [M06 제작 검증](docs/STUDIO-M06.md)에서 원본과 수정본의 차이, 응답 시간과 Unity 확인 절차를 볼 수 있다.
- **컷인 예제 → 편집 예제**에서 48f·90f·72f의 세 배치를 편집한다. **화면 트랙**에서 24f 전환을 단독으로 출력하거나 전체 장면에 포함할 수 있다. [M05 검증 기록](docs/STUDIO-M05.md)에 트림, 반복, 교체와 시크의 경계 조건을 정리했다.
- **컷인 예제 → 합성 예제 열기**에서 초상화와 눈, 가산광을 사선 PNG로 자르고 테두리를 따로 그린다. [M04 검증 기록](docs/STUDIO-M04.md)에 그룹 알파와 임시 버퍼, Unity 확인 절차를 정리했다.
- **착지 예제**에서 원화를 교체하며 눈 위치를 맞추고 표정·섬광을 유지한 채 착지만 2프레임 늦춘다. [M03 검증 기록](docs/STUDIO-M03.md)에서 재현 조건을 확인할 수 있다.
- **컷인 예제**에서 일반 반격 48f와 보스 반격 90f의 공통 키를 한 번에 고친다. 한쪽의 그림, 위치, 시작과 길이를 따로 바꿀 수 있다.
- **리그 예제**에서 [변환 부모, 표시 그룹과 클리핑 원본](docs/STUDIO-RELATIONS.md)을 따로 바꾼다. 여우 반동 세트를 불러와 여러 채널에 중간 포즈를 기록할 수 있다.
- 편집 파일은 PNG와 편집 문서, 관계, 컨트롤 표시와 선택 세트를 포함한 .kedmotion이다.
- Unity 내보내기는 실행 타임라인과 PNG를 .motion.json 한 파일에 담는다. 어댑터 0.4.1의 KedMotionSource에 연결한다. 기존 KedAnimationPlayer의 Animation Json에는 코어 전용 JSON을 사용한다.

## Unity에서 실행

Unity 6000.3.16f1로 저장소 루트를 연 다음 [KedAnimationDemo.unity](Assets/Scenes/KedAnimationDemo.unity)를 열고 Play를 누른다. 6초 동안 티켓 팝업, 이모지 교체, 사각 마스크 컷인, 셰이더 전환을 확인할 수 있다. HOLD AT COVER를 켜면 2.85초에서 멈추며 PLAY로 재개한다.

[Unity 설치 및 조작 가이드](docs/UNITY.md) · [재생 컴포넌트](Packages/com.ked.animation.unity/Runtime/KedAnimationPlayer.cs) · [데모 실행 데이터](Assets/KedAnimation/Demo/Resources/KedRuntimeExample.json) · [Play Mode 테스트](Assets/KedAnimation/Tests/KedPlayerTests.cs)

저장소는 코어 C# 소스를 로컬 Unity 패키지로 공유한다. CI의 Unity adapter 산출물에는 두 패키지와 예제 장면이 들어 있다. 다른 프로젝트로 옮길 때는 패키지와 코어 DLL을 중복해서 넣지 않는다.

## .NET 빌드

.NET 10 SDK가 설치된 환경에서 저장소 루트를 기준으로 실행한다.

```sh
dotnet restore Ked.Animation.slnx
dotnet test Ked.Animation.slnx --configuration Release --no-restore
dotnet pack src/Ked.Animation.Core --configuration Release --no-build --output artifacts
dotnet pack src/Ked.Animation.Authoring --configuration Release --no-build --output artifacts
dotnet restore tests/Ked.Animation.PackageSmoke --source ./artifacts
dotnet run --project tests/Ked.Animation.PackageSmoke --configuration Release --no-restore -- samples/effects.project.json
```

독립 .NET 재생 환경은 `Ked.Animation.Core.0.3.0.nupkg`만 필요하다. .NET 10 저작 도구는 두 패키지를 같은 로컬 원본에 두고 `Ked.Animation.Authoring.0.3.0.nupkg`을 참조한다. 마지막 두 줄은 소스 참조 없이 패키지를 설치해 미리보기와 재로딩한 배포 데이터를 73프레임 동안 대조한다.

## 원본 하나를 두 그림에 배치하기

```csharp
using System;
using System.IO;
using Ked.Animation.Authoring;
using Ked.Animation.Core;

var document = AnimationDocument.Load(File.ReadAllText("samples/effects.project.json"));
var preview = document.Compile(preview: true);
var result = preview.Rig.CreateFrame();
preview.Evaluate(0.12, result);
Console.WriteLine(result.Pose[new ChannelId("popup", "scale.x")].Number); // 1.08
Console.WriteLine(result.Pose[new ChannelId("cut", "scale.x")].Number);   // 약 1.88

var editableJson = document.Save();
var runtimeJson = AnimationJson.Serialize(document.Compile());
```

팝업과 컷인은 같은 PopIn을 참조한다. 컷인만 별도로 편집하려면 `document.MakeIndependent("b")`로 그 배치의 복사본을 만든다. 변경 후 다시 컴파일하면 새 미리보기가 나온다. 기존 프레임은 기존 리그 전용이므로 새 리그에서는 CreateFrame을 다시 호출한다.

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

기존 CharacterRig 도구는 Unity가 정한 계층과 컨트롤러 위의 모션 편집을 유지한다. 별도 연출 도구는 그림·그룹·피벗을 편집해 팝업, 컷인 외곽, 이모지, 전환을 만든다. Unity 어댑터는 UGUI 계층 생성과 렌더링을 담당한다. 기존 대본, 이미지 로드와 장면 교체는 호스트가 맡는다. 기존 이모지 자산 이전과 런처 연동은 후속 작업이다.
