# 인물 동작과 클립 연결

마을과 피난민 야영지는 [Actions.asset](../Assets/Workerborn/Data/Characters/Actions.asset)을 공유한다. 새로 제작한 동작의 원본은 [Models/Actions](../Assets/Workerborn/Models/Actions)에 있다. 기존 이동과 채집 동작은 캐릭터와 작업별 설정에서 확인할 수 있다.

## Unity에서 확인하는 법

1. Project 창에서 아래 표의 설정 파일을 선택한다. Inspector에서 해당 클립을 클릭하면 참조한 FBX를 찾을 수 있다.
2. FBX 왼쪽의 삼각형을 열고 클립을 선택한다. Preview에 P09 캐릭터를 놓고 재생하거나 시간을 옮긴다. 업기와 내려주기는 두 클립을 같은 진행률로 비교한다.
3. FBX의 원본 키를 Unity에서 편집하려면 하위 클립을 선택하고 복제해 독립적인 `.anim`을 만든다. 편집한 클립을 설정의 해당 칸에 넣는다. 장작과 쓰러진 통나무는 `FirewoodChopping.asset`에서 클립과 타격 시점을 함께 관리한다.
4. 게임에서는 `WorkerAnimation`이 캐릭터의 `Animator`에 PlayableGraph를 연결한다. Animator의 Controller 칸은 비어 있다. 모든 캐릭터 클립은 같은 `AnimationClipPlayable`로 재생된다.

## 프로젝트가 보유한 작업 원본

[Kevin Iglesias의 애니메이션 폴더](../Assets/Kevin%20Iglesias/Human%20Animations/Animations) 아래 `Male/Work`와 `Female/Work`에 각각 FBX 파일 72개가 있다. 두 폴더의 구성이 같으며 좌우 손과 시작·반복·종료를 별도 파일로 센 수치다. 아래 표의 파일 수는 성별 한쪽 기준이다.

| 작업 | 개수 | 원본 내용 |
| --- | ---: | --- |
| 운반 | 3 | 물건을 집어 들기, 든 채 대기, 내려놓기 |
| 벌목 | 4 | 공통 시작과 종료, 쓰러진 나무 내려찍기와 서 있는 나무 옆면 치기 |
| 밭 갈기 | 3 | 쟁기질 시작, 반복, 종료 |
| 낚시 | 9 | 던지기, 대기 시작·반복·종료, 물고기와 힘겨루기, 건져 올리기 두 종류 |
| 채집 | 3 | 세 가지 채집 동작 |
| 망치질 | 24 | 모루, 바닥, 탁자, 벽 각각 왼손과 오른손으로 시작·반복·종료 |
| 채광 | 8 | 시작과 종료, 지면과 벽을 향한 양손과 한손 작업 |
| 파종 | 4 | 두 가지 파종 동작을 왼손과 오른손으로 수행 |
| 가죽 벗기기 | 12 | 지면과 작업대 각각 왼손과 오른손으로 시작·반복·종료 |
| 물 주기 | 2 | 왼손과 오른손 물뿌리개 |

`Misc`의 마시기와 `Work`의 물 주기는 각각 컵을 입으로 가져가는 동작과 물뿌리개를 쓰는 동작이다. 눈이나 국물을 뜨는 동작은 따로 제작했다. 가죽 벗기기 역시 재단·바느질과 구별했다.

## 기존 원본을 사용하는 동작

| 동작 | 원본 클립 | 연결 위치 |
| --- | --- | --- |
| 대기, 걷기, 달리기 | `Warrior@nIdle1`, `Warrior@nWalk_F`, `Warrior@nRun_F` | `Data/Characters/Player_Default.asset` 및 각 인물 |
| 서서 방향 전환, 점프 | `Turn01_Left/Right`, `Jump01` | 두 마을 설정 |
| 실신, 눕기, 일어나기 | `Knockdown01 - Fall`, `SleepGround01 - Down/Up` | 두 마을 설정 |
| 바닥과 의자에 앉기 | `SitGround01`, `SitMedium01`의 시작·반복·종료 | 두 마을 설정 |
| 식사, 손 흔들기, 끄덕임, 대화, 채집 성공과 실패 | `Eat01_R`, `HandWave01`, `HeadNod01`, `Talk01`, `Cheer01`, `HeadShake01` | 두 마을 설정 |
| 맨손 공격 | `AttackPunch01`, `02` 각 왼손·오른손 4종 | `Actions.asset`의 Punches |
| 서 있는 소나무와 자작나무 벌목 | `TreeChopping02 - Loop` | `Characters/Work/TreeChopping.asset` |
| 쓰러진 나무와 밑동 쪼개기, 장작 패기 | `TreeChopping01 - Loop` | `Characters/Work/FirewoodChopping.asset`과 이를 참조하는 `TimberAssets.asset`의 Splitting |
| 낚시 | `FishingThrow01`, `Fishing01 - Loop`, `FishingPullOut01` | `Characters/Work/Fishing.asset` |
| 감자, 달걀, 버섯 채집 | `Gathering01` | `Characters/Work/Gathering.asset` |
| 통나무 들기, 던지기 | `Carry01_Idle01`, `ThrowBigRock01` | `TimberAssets.asset` |
| 마시기, 씨 뿌리기, 물 주기 | `Drink01_R`, `Seeding01_R`, `Watering01_R` | `Actions.asset` |
| 대장간 단조, 경첩, 창고 쐐기, 물독 고정핀 | `HammeringAnvil`, `HammeringTable`, `HammeringWall`, `HammeringGround` 각각의 오른손 반복 클립 | `Actions.asset` |
| 지면과 벽 채광 | `Mining01 - Loop Ground/Wall` | `Actions.asset` |

두 도끼 동작은 대상에 따라 고른다. 서 있는 나무는 옆면을 베는 21프레임, 쓰러진 나무와 장작은 위에서 내리찍는 25프레임에 타격을 판정한다. 두 클립 모두 0~52프레임이며 `Loop Impact`는 각각 21/52와 25/52다. 마른 장작 더미를 채집할 때는 공통 `TreeChopping - Begin`과 `TreeChopping - Stop` 사이에 01을 재생한다. 멀티플레이에서도 같은 작업 설정과 공격자의 진행률을 사용한다.

나무나 몬스터를 일반 공격하면 첫 타격은 주먹 4종 중 하나를 고른다. 그다음부터는 캐릭터별로 직전 주먹 동작을 제외한 3종에서 같은 확률로 고른다. 공격 대상을 바꿔도 직전 동작을 기억한다. 멀티플레이에서는 공격자가 선택한 번호를 함께 전송한다. 빈 칸과 중복 클립은 건너뛰고, 후보가 하나면 그 동작을 사용한다. 후보가 없으면 기존 Basic Attack과 원격 캐릭터의 Strike 설정을 사용한다. 단검, 기승 공격, 벌목, 장작 쪼개기는 전용 동작을 유지한다.

망치질은 왼손과 오른손의 시작·반복·종료 원본을 모두 보유한다. 현재 작업대는 오른손 반복 클립을 사용한다. 캐릭터 설정에 있는 공통 Work 슬롯은 `Warrior@Attack1`이다. 전용 동작이 지정된 채집·공방 작업은 해당 클립을 선택한다. 장터와 마을의 주민은 작업 장소에 맞는 클립이 없으면 대기한다.

건설의 경우 물독 고정핀과 막사 자재 준비에는 바닥 망치질을, 창고 받침 쐐기에는 벽 망치질을 쓴다. 건물 전체를 세우거나 가구를 배치하는 전용 원본은 없다. 솥 돌보기와 나뭇가지 모으기에는 각각 젓기와 채집 클립의 상체를 앉은 자세와 함께 쓴다.

## 전용 원본이 없어서 제작한 동작

자체 제작한 클립 21개는 모두 `Actions.asset`에서 참조한다.

| 동작 | 클립 | 게임에서 확인할 부분 |
| --- | --- | --- |
| 사냥 단검 | `DaggerThrust` | 단검 장착 중에만 선택된다. 종전에는 맨손 공격 위에 자세를 덮어썼다. |
| 업기, 내려주기 | `LiftCarrier`, `LiftPassenger` | 두 배우가 1.55초 동안 함께 올라간다. 내려줄 때 1.30초에 걸쳐 같은 동작을 거꾸로 읽는다. 도중에 취소하면 현재 진행률에서 되돌아간다. |
| 실신한 사람 업기, 내려주기 | `LiftCarrierLimp`, `LiftPassengerLimp` | 3초간 무릎을 낮춰 등과 팔을 받치고, 상체를 먼저 일으켜 어깨 아래로 몸을 돌린 뒤 허벅지를 받쳐 일어난다. 내려줄 때는 2.7초에 걸쳐 순서를 거슬러 원래 쓰러진 자세로 돌아간다. |
| 불씨 부채질 | `FanEmbers` | 앉은 하체를 유지한다. 약 0.33초에 한 번 손목을 돌리고 연타 시 다음 한 획까지 예약한다. |
| 앉아서 보살피기 | `TendLeft`, `TendRight` | 가까운 쪽 손을 한 번 고른다. 사람의 어깨 위치가 달라지면 재생 그래프에서 손 접촉을 맞춘다. |
| 방향 가리키기 | `Point` | 손가락과 팔의 기본 형태는 클립에 있고 목표 방향만 조정한다. |
| 용기 들기, 눈 퍼담기, 솥에 담그기, 붓기 | `VesselHold`, `ScoopSnow`, `VesselDip`, `VesselPour` | 준비와 회수 시간을 수량 계산과 공유한다. 도중에 취소해도 현재 높이에서 되돌아온다. |
| 방적, 직조, 재단과 바느질, 세탁 | `SpinThread`, `Weave`, `Stitch`, `WashCloth` | 직조는 북의 위치를 따라간다. 재단과 바느질은 한 클립을 공유하며 바늘구멍을 이을 때 한 땀씩 당긴다. |
| 제련, 가열, 거푸집에 쇳물 붓기 | `WorkBellows`, `TipCrucible` | 풀무를 누르는 깊이와 도가니를 기울이는 각도를 미니게임에서 읽는다. |
| 날 갈기, 솥 젓기 | `Hone`, `StirPot` | 연마는 숫돌의 진행률을 읽고 솥 젓기는 작업 시간에 맞춰 반복된다. |

작업별 연결은 [CharacterActionClips.AtStation](../Assets/Workerborn/Runtime/Characters/CharacterActionClips.cs)에서 확인한다. 염색 선택, 집게로 쇠 뒤집기, 담금질 등은 미니게임에만 표현된다. 가방 안에서 두 물건의 내용물을 옮기는 동작도 UI에서 처리하며 월드의 솥·바닥과 상호작용할 때 손에 용기가 보인다. 전용 동작을 배정하지 않은 단계에서는 작업 창이 캐릭터 자세를 바꾸지 않는다.

## 걷기와 지면 반응

[발바닥 접촉](../Assets/Workerborn/Runtime/Characters/CharacterDeformation.Footing.cs)은 포즈가 결정된 뒤 좌우 신발의 뒤꿈치와 앞꿈치에서 읽는다. 처음 닿는 순간은 물을 튀기는 시점이다. 눈과 진흙은 발이 움직이는 동안 매 프레임 현재 위치에 닿는 만큼만 눌린다. 발을 뗀 자리에 남은 깊이는 월드 좌표에 고정되고 서서히 회복된다.

| 표면 | 반응과 확인 방법 |
| --- | --- |
| 눈과 진흙 | 플레이어 주변 8m × 8m에 압력과 두께를 기록한다. 쌓인 눈 42cm 중 발밑에 약 6cm가 다져져 남는다. 정강이가 헤친 자리를 따라 좁은 골이 생기며 불 가까이에서 눈이 녹을수록 발이 덜 빠진다. 진흙은 최대 0.9cm까지 눌린다. 뒤꿈치에서 앞꿈치로 체중이 넘어갈 때 들려 있는 쪽이 같이 패이지 않는지 확인한다. |
| 풀 | 발이 지나는 방향으로 잎이 눕고 차츰 일어난다. 뿌리는 움직이지 않는다. 같은 길을 반대로 달려 잎이 휘는 방향과 그림자를 비교한다. |
| 물 | 물에 발이 닿을 때, 잠긴 발을 움직일 때, 찌를 던지고 걷어 올릴 때 만들어진 파동이 겹쳐 퍼진다. 연못은 굴절과 밝기, 해협과 얕은 물은 수면 법선과 반사광을 확인한다. |

풀과 물은 24m × 24m의 [공유 맵](../Assets/Workerborn/Runtime/World/SurfaceFields.cs)을 사용한다. 지도 좌표와 셰이더의 연결은 [SurfaceFlow.hlsl](../Assets/Workerborn/Resources/SurfaceFlow.hlsl)에 있다. BK와 Flat Kit 패키지를 갱신할 때 잔디와 연못 셰이더의 이 파일 참조를 확인한다. 지형 충돌과 길찾기는 원래 높이를 유지한다.

대화 중에는 안내자와 자동으로 따라가는 일행 모두 켜진 불의 화상 반경에 각자의 충돌 반지름만큼 여유를 둔다. 불 가까이에서 출발하면 바깥쪽으로 빠져나갈 수 있다. 누군가 길에 불을 피워도 일행이 우회한 후 기존 목적지로 복귀하는지, 플레이어가 직접 조작할 때는 선택한 방향대로 가는지 확인한다.

## 재생과 검수 기준

- 작업 속도는 게임 진행률을 사용한다. 원본 키 사이에 추가 가감속을 걸지 않는다. 도구를 바꿔도 장비가 팔다리나 골반을 다시 움직이지 않는다.
- 업기 전환이 끝나면 업는 쪽에는 상체만 남긴다. 혼자 걸을 때와 업고 걸을 때 모두 발과 골반은 이동 클립을 따른다. 착지 미리보기는 저장한 자세로 형상을 복사한 직후 현재 자세를 복원한다.
- 실신한 사람의 골반은 30프레임까지 제자리에 둔다. 43프레임에는 상체만 일어난다. 업는 사람의 방향 전환과 두 사람의 이동은 `MotionKeys`에 맞춰 게임에서 적용하므로 두 FBX를 원점에 겹쳐 보면 접점 위치가 달라진다.
- 업고 걷는 동안 두 사람의 애니메이션과 체형, 눈에 빠지는 깊이를 먼저 반영한다. `CharacterDeformation.Carry`에서 양손은 상대 허벅지 아래에, 양팔꿈치는 상대 쇄골을 따라 움직이는 어깨 위에 맞춘다. 팔 길이를 넘기는 경우 도달할 수 있는 곳까지만 회전시킨다. 머리와 손목, 종아리는 계속 흔들린다.
- 시선과 일반 작업 중 손발 접촉은 재생 그래프에서 처리한다. 줄, 찌, 낚싯대의 휨, 용기 안의 수량과 물줄기는 소품 표현이다.
- 단검의 손잡이 이동은 FBX의 `hand_R/Weapon_Target_Hand_R`에 기록돼 있다. 별도 장비가 붙는 소켓이므로 FBX 편집 시 유지한다.
- 자체 제작 FBX의 Rig는 `Humanoid`와 `Copy From Other Avatar`를 사용한다. 원본은 `P09_Body`의 아바타다. 각 `.fbx.meta`에 원본 참조와 함께 `humanDescription`의 인체 본 매핑과 기준 자세가 저장돼야 한다. 두 목록이 비어 있으면 Unity에서 `No human bone found` 오류가 발생한다.
- `Tests/validate_action_clips.py`는 Blender와 PyYAML을 사용해 P09 매핑과 FBX 본 계층, 원본 도끼 클립의 날 방향과 타격 시점, 자체 제작한 동작의 반복 경계, 업기 자세와 손목 이동을 확인한다. Unity 리타기팅 이후의 모습은 EditMode의 `CharacterAuthoringTests`와 PlayMode의 `VillageFlowTests`, `ContentWorldTests`에서 추가로 확인한다.

이전 v5 검수 화면은 당시의 코드 기반 동작을 기록한 자료다. 현재 클립과 비교하려면 이 문서의 연결 위치를 기준으로 삼는다.
