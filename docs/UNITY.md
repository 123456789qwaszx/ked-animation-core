# KED Animation Unity 0.4.1

Unity 6000.3.16f1, URP 17.3, UGUI 2.0을 사용한 연출 재생 프로젝트다. 코어는 .NET Standard 2.1을 유지한다. 데모만 Input System 1.19.0을 사용한다.

## Motion Studio에서 내보낸 파일

KedMotionSource는 .motion.json의 ked-motion/1, /2, /3 묶음을 읽는다. 1600 × 900 기준 Canvas 아래 새 빈 RectTransform에 컴포넌트를 추가한다. Motion 필드에는 .motion.json을 넣고 /1·/2에서 와이프를 사용하는 경우 Wipe Shader에 패키지의 KedWipe.shader를 지정한다. 자동으로 함께 붙는 KedAnimationPlayer의 Animation Json은 비워 둔다. 이 컴포넌트는 별도 슬롯 지정 없이 번들에 포함된 PNG로 텍스처와 스프라이트를 만든다.

동적으로 바꾸려면 `source.Load(json, wipeShader, play: true)`를 호출한다. 교체 성공 후 이전 번들의 리소스를 해제한다. 실패 시 이전 플레이어와 그림을 유지한다. 호스트가 스프라이트를 직접 관리하는 기존 경로에는 KedAnimationPlayer.Load를 사용한다. 두 형식의 JSON을 구분한다. 소스가 없는 실행 프로젝트의 코드 경로에는 저작 라이브러리가 필요 없다.

### 하위 합성과 구간 효과

Studio 0.9.0-preview.3의 `Relay.motion.json`은 ked-motion/3이다. 0.4.1에서는 격리를 지정하지 않은 빈 표시 그룹의 효과가 모두 꺼진 구간에 자식 레이어가 배경과 직접 합성된다. 가산광과 반투명 경계의 차이를 피하려면 Studio와 같은 커밋의 어댑터를 사용한다. 코어 API와 번들 형식은 유지한다.

Play Mode에서 18f, 46f, 58f, 74f, 106f, 다시 18f로 이동한다. 두 컷인, 첫 합성 종료, 가림 중 교체, 두 번째 합성, 마지막 배경, 첫 상태 복원의 순서다. 30fps에서 시각은 프레임 번호를 30으로 나눠 구한다. 이벤트는 처음부터 재생할 때 impact 4회와 screen.swap 1회가 발생한다. 시크는 이벤트를 보내지 않는다.

### 부분 합성 장면

`Composite.motion.json`은 Studio 0.6.0의 ked-motion/3 예제다. 이 형식은 PNG를 읽은 뒤 Studio와 같은 C# 코드로 1600 × 900 화면을 합성한다. 와이프도 이 경로에서 계산하므로 셰이더를 연결할 필요가 없다. 호스트의 Canvas 기준 크기를 일치시킨다. GetNode는 리그의 변환과 크기를 담은 RectTransform을 돌려준다. 표시 결과는 별도의 RawImage 한 장이다. 개별 노드의 Image나 Material을 바꾸는 코드는 이 형식에서 사용할 수 없다.

`UnityVisuals.Composition`으로 직접 공급할 경우 Layout, 읽기 가능한 전체 크기 스프라이트, 빈 Materials를 사용한다. 패킹된 아틀라스나 잘라 낸 서브 스프라이트는 거부한다. 알파 선곱 sRGB 바이트로 합성한 뒤 기본 UGUI용으로 선곱을 풀어 업로드한다. Linear 프로젝트의 최종 배경 혼합, 텍스처 업로드와 CPU 비용은 대상 기기에서 따로 측정한다.

**실기 확인** · Studio ZIP의 파일을 `Assets/Composite.motion.json`으로 복사해 Play Mode의 `CompositeExportKeepsTheRimAndRestoresPixelsAfterSeek`를 직접 실행한다. 14f의 금빛 테두리, 바깥 투명 영역, 48f의 B만 남는 상태, 90f의 빈 화면, 다시 14f의 픽셀 복원을 확인한다. 별도로 Game 뷰에서 위쪽 청록색 A와 아래쪽 붉은 B의 상하 방향 및 테두리를 Studio 참고 화면과 대조한다. 참조 DLL 빌드에는 Play Mode 실행이 포함되지 않는다.

### 독립 표시 관계

Studio의 GoldenHour-Rig.motion.json으로 검증한다. ked-motion/2의 layout 배열은 모든 노드의 node, group, clip ID를 한 번씩 담는다. group과 clip의 빈 문자열은 각각 장면 최상위와 클리핑 없음이다. 코어가 변환을 평가한 뒤 Studio와 같은 SceneLayout이 그리기 순서, 그룹 불투명도와 사각 마스크 교집합을 계산한다. 그룹·클리핑의 순환과 알 수 없는 ID는 거부한다.

각 표시 항목은 자체 RectMask2D 아래에 변환 조상의 로컬 TRS를 재현한다. 깊은 계층일수록 RectTransform 수가 늘어난다. GetNode(id)는 표시 노드를 돌려준다. 원본 부모를 찾을 때는 Unity의 transform.parent 대신 리그 데이터를, 월드 행렬을 읽을 때는 player.Frame[id].World를 사용한다. 기존 ked-motion/1은 원래 Unity 계층을 유지한다.

## 1. 장면 실행

저장소 루트를 Unity Hub에서 열어 `Assets/Scenes/KedAnimationDemo.unity`를 선택하고 Play를 누른다. 기존 SampleScene은 두 번째 빌드 장면으로 보존했다. 첫 장면에는 데모를 생성하는 오브젝트 하나가 있으며 Play 중에 Canvas, 카메라, 그림과 재생기가 만들어진다.

| 조작 | 확인할 동작 |
|---|---|
| PAUSE / PLAY | 현재 포즈에서 정지하고 그 위치부터 이어 재생한다. |
| RESTART | 재생 방향에 따라 처음 또는 끝에서 시작한다. |
| REVERSE / FORWARD | 현재 위치에서 방향을 변경한다. |
| 타임라인 드래그 | 이동한 시각의 이미지와 포즈를 즉시 적용한다. 시크 자체는 마커를 발행하지 않는다. |
| HOLD AT COVER | 활성화하고 정방향으로 2.85초를 지나면 화면을 덮은 상태에서 멈춘다. PLAY를 누르면 남은 전환을 이어간다. |

데모는 6초 단위로 다시 시작한다. 0초의 티켓은 배율 0에서 등장한다. 0.5초에 윙크, 0.8초에 웃는 표정이 보인다. 컷인은 0.42초와 3.12초에 시작한다. 2.85초에 covered, 3.15초에 release가 발생한다. 배경은 이 구간에서 밤에서 새벽으로 바뀐다. 원본은 `Assets/KedAnimation/Demo/Resources/KedRuntimeExample.json`이다. 배경도 이산 키로 지정해 4초로 바로 시크해도 새벽이 보인다. 마커는 장면 로딩 같은 부수 효과에만 사용한다.

## 2. 설치 방식

- 저장소에서는 `Packages/manifest.json`의 로컬 코어와 `Packages/com.ked.animation.unity`의 어댑터를 사용한다. .NET SDK 출력은 Unity 패키지 밖의 artifacts로 분리된다.
- GitHub Actions의 Unity 산출물은 독립 프로젝트에 추가할 수 있는 폴더 묶음이다. 새 Unity 프로젝트에 두 Packages 하위 폴더와 `Assets/KedAnimation/link.xml`을 넣는다. 이 방식에서는 코어 DLL을 중복으로 넣지 않는다.
- 예제까지 열 때는 산출물에 있는 Assets 전체를 사용하고 Input System, Unity Test Framework, UGUI를 설치한다. 저장소에서 바로 실행하는 경우에는 이미 프로젝트에 지정되어 있다.
- 런타임만 사용할 때 Demo와 Tests 폴더는 필요 없다. 사용하려는 셰이더는 씬이나 머티리얼에 명시적으로 참조한다. 예제 씬의 wipeShader 필드가 그 역할을 한다.
- 저작 도구의 편집 원본은 외부 .NET 10에서 `AnimationJson.Serialize(document.Compile())`로 내보낸다. Unity의 입력은 실행용 ked-animation/1 또는 ked-animation/2 JSON이다. Unity 프로젝트에서 Ked.Animation.Authoring은 참조하지 않는다.

## 3. 게임 코드에서 사용

Canvas 아래 빈 RectTransform에 KedAnimationPlayer를 추가한다. 인스펙터의 Animation Json과 Visuals를 채우면 Awake에서 읽는다. 코드에서 로드하려면 Animation Json을 비워 둔다. 다음 예에서 player, exportedJson, resources는 호스트가 준비하는 참조다.

```csharp
using Ked.Animation.Core;
using Ked.Animation.Unity;

player.Automatic = false;
player.Speed = 1;
player.PauseAt = "covered";
player.MarkerCrossed += OnMarker;
player.Load(exportedJson.text, resources, play: true);

// 외부 시계로 구동할 때 한 프레임에 한 번 호출한다.
player.Tick(deltaSeconds);
```

- Automatic이 켜져 있으면 Unity의 Update가 Tick을 호출한다. Unscaled는 기본값이 true다. 수동 모드에서는 외부의 양수 경과 초를 넘긴다. 역재생은 Speed의 부호로 정한다.
- Load는 새 화면을 비활성 상태에서 구성하고 첫 평가에 성공한 후 교체한다. 여러 대상에서 같은 AnimationAsset과 리소스를 공유해도 시계, 결과 버퍼와 재질은 독립적이다.
- 기본 길이는 배치 종료 시각의 최댓값이다. 빈 타임라인이나 절차적 리그의 재생 길이는 Load의 duration 인수로 지정할 수 있다. 타임라인의 마지막 포즈를 유지하며 자동 반복은 호스트에서 Restart로 제어한다.
- Seek는 재생 여부를 유지한다. Pause 후 Seek하면 정지 미리보기가 된다. Play는 위치를 유지하고, Stop은 0초로 복귀한다. Restart는 재생 방향의 시작 지점에서 다시 시작한다.
- Seek와 수동 Tick은 선택적으로 컨트롤러 Pose를 받는다. 그 시각에만 유효하므로 실시간 컨트롤을 유지하려면 매번 같은 입력을 제공한다.
- PauseAt은 호스트 정방향에만 적용된다. 한 번의 Tick이 covered와 release를 모두 지나도 covered에서 시계를 멈추고 같은 시각의 알림까지만 발행한다. 남은 경과 시간은 버린다. 마커를 처리할 때 이미 가려진 포즈가 적용되어 있다. 실제 장면 교체와 로딩 완료 후 Play는 호스트가 담당한다.
- 콜백 중 새 자산을 로드하거나 시크하면 이전 구간의 남은 알림을 버린다. 콜백 안에서 재귀 Tick은 금지한다. 재생기 사용을 마치면 직접 등록한 이벤트를 해제하고 Unload를 호출한다. 호스트가 소유한 Sprite, Material 원본, 다른 자식은 제거하지 않는다.

## 4. 채널 규칙

모든 채널의 기준값을 rest에 선언한다. 중앙 앵커와 중앙 피벗의 RectTransform을 부모부터 만든다. 단위는 Canvas 기준 좌표이며 X는 오른쪽, Y는 위쪽이다. 좌표축을 뒤집지 않는다.

| 채널 | 적용 |
|---|---|
| position, pivot, scale, rotation의 x/y/z, orientation | 코어의 로컬 행렬에 들어 있는 피벗 보정 이동, 로컬 Quaternion과 원래 축별 크기를 사용한다. 피벗은 중심 기준 거리다. 0 크기와 미러링에서도 행렬을 재분해하지 않는다. |
| opacity | 부모의 불투명도를 포함한 WorldOpacity를 Image에 한 번 적용한다. |
| sprite | 채널이 있으면 Image를 생성한다. 값은 SpriteSlot의 ID다. 빈 문자열은 숨김, $solid는 단색, 채널 생략은 그룹이다. |
| size.x / size.y | Canvas 크기다. 생략하면 Sprite의 rect 크기를 따른다. 단색과 마스크 그룹은 크기를 직접 지정한다. |
| color.r / g / b / a | Image의 색과 알파다. 기본값은 각 1이다. 알파는 WorldOpacity와 곱한다. |
| drawOrder | 형제끼리 작은 값부터 그린다. 동률은 리그의 노드 순서를 유지한다. 서로 다른 부모를 넘는 정렬은 부모 그룹에서 제어한다. |
| mask | 0.5 이상이면 ked-motion/1은 자식을, ked-motion/2는 해당 클리핑 원본을 연결한 대상을 자른다. 화면 축에 맞춘 직사각형 마스크로 사용한다. |
| shader.wipe 등 | MaterialSlot의 Node, Material 원본, Floats의 채널명과 셰이더 프로퍼티명을 연결한다. 예제는 shader.wipe를 _Wipe에 연결한다. |

SpriteSlot은 이미지 키에 쓰인 모든 ID를 포함해야 한다. 런타임은 스프라이트 ID를 파일 경로나 Resources 경로로 직접 해석하지 않는다. 모션 외부의 이미지 로드, 관리와 해제는 호스트 책임이다. 실제 렌더링에 필요한 셰이더 채널 매핑은 Visuals에서 지정한다. 데모는 별도 그림 파일 없이 시작할 수 있도록 DemoArt에서 텍스처를 생성한다.

## 5. 검증과 제한

- .NET 회귀 테스트에서 데모 6초를 24·60fps로 평가하고 실제 노드의 로컬 TRS를 합성한 월드 좌표와 직접 시크 결과를 비교한다. 전환 대기, 이어 재생, 역재생, 0 배율 및 음수 배율도 검사한다.
- GitHub Actions의 Unity adapter 작업은 SHA-256으로 검증한 동일 Unity 버전의 KED Player 배포 파일에서 관리 어셈블리만 추출해 컴파일 참조로 사용한다. 배포 플레이어는 실행하지 않으며 참조 DLL은 결과물에 포함하지 않는다. stage_unity.py가 씬 참조와 패키지 메타데이터를 검사한다.
- Unity Editor의 Window → General → Test Runner → PlayMode에서 KedPlayerTests를 실행할 수 있다. 계층, 이미지, 마스크, 마커, 재질 격리, 자산 교체 실패, 외부 자식 보존, 정렬과 좌표를 확인한다.
- 실제 렌더링 확인에는 Unity Editor가 필요하다. 16:9, 21:9, 4:3에서 가림 구간의 누출과 마스크 경계, 재생기 반복 생성 및 해제, IL2CPP 빌드에서 JSON 메타데이터 보존과 셰이더 포함 여부를 점검한다. 현재 데모의 가림 기준은 미리보기 패널 전체다. 화면 비율에 따른 게임 전체 화면 덮임은 호스트의 Canvas 및 크기 정책에 달려 있다.

## 6. Studio 0.7.0의 화면 교체

해당 예제는 어댑터 0.4.0부터 지원한다. Studio ZIP의 `Sequence.motion.json`은 세 컷인과 전환을 포함한 4초 장면이다. `Screen-Wipe24.motion.json`과 `Screen-Flash24.motion.json`은 각 0.8초다. 가림 전환 단독 파일은 ked-motion/2이므로 KedMotionSource의 Wipe Shader에 KedWipe.shader를 지정한다. 전체 시퀀스와 플래시는 ked-motion/3의 합성 경로를 쓴다.

- 실제 장면 교체가 필요하면 재생 전에 `player.PauseAt = "screen.swap"`을 지정한다. MarkerCrossed에서 `!hit.Reverse && hit.Marker.Name == "screen.swap"`일 때만 교체를 요청한다. 호스트가 준비를 마치면 `player.Play()`로 이어 간다. 예제는 12f에서 가려진 채로 대기한다.
- `player.Seek(seconds)`는 알림을 발행하지 않는다. 가림 전환에서 `player.Frame.Pose[new ChannelId("screen.stage", "screen.side")].Number`가 0이면 A, 1이면 B다. 외부 장면을 쓰는 호스트는 이 값을 읽어 상태를 맞춘다. 내장 PNG는 sprite 트랙이 복원한다.
- Unity 프로젝트의 Assets 바로 아래에 전체 시퀀스와 가림 전환 단독 파일을 복사한다. 이 브랜치의 Test Runner에서 PlayMode의 `ScreenSwapPausesUnderCoverAndSeeksWithoutRepeatingTheCommand` 두 케이스를 개별 실행한다. 일반 테스트에서 건너뛰는 명시적 검사다. 20f → 11f → 12f에서 B → A → B, 추가 교체 0건을 기대한다. 실제 화면 경계와 색은 별도로 확인한다.

## 7. Studio 0.8.0-rc.1 제작 검증

[제작 예제 5종](STUDIO-M06.md)의 검증용 프로젝트에 있는 KedAnimationDemo 씬을 연다. Editor에서 Assets/Production/Popup.motion.json이 발견되면 제작 검증 화면이 열린다. 일반 프로젝트와 플레이어 빌드에서는 기존 데모가 열린다.

- **ORIGINAL / EDIT**는 진행률을 유지하고 버전을 교체한다. **REFERENCE**는 지정한 프레임으로, **STEP +1**은 다음 정수 프레임으로 이동한다. **SURPRISE**는 부모를 추가로 이동시킬 수 있다. **WIPE**는 교체 마커 대기 상태와 순방향 통과 횟수를 보여 준다.
- **CAPTURE**는 Game 뷰를 순차적으로 찍어 Application.persistentDataPath 아래 KED-M06의 새 폴더에 저장한다. Game 뷰를 계속 표시하고 완료되면 Console의 경로를 연다. 원래 연출과 시각으로 돌아오며 일시 정지한다.
- **PlayMode**에서 ProductionSceneRestoresTheReferenceFrame과 GoldenHourRestoresTheFaceAndOnlyNotifiesOnPlayback의 Explicit 항목을 개별 실행한다. UI가 그려진 결과는 실제 캡처와 따로 비교한다.
