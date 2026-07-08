# Prompts Log & Changelog

## 📌 1단계: 에셋 자동 배치 유틸리티 실행

### 사용자의 지시 프롬프트 원문
> Asset_Placement 씬에 @[c:\mainproject\Assets\SimpleZombies] @[c:\mainproject\Assets\SimpleShopInteriors] @[c:\mainproject\Assets\SimplePeople3] @[c:\mainproject\Assets\SimplePeople2] @[c:\mainproject\Assets\SimplePeople] @[c:\mainproject\Assets\kenney_food-kit.meta] 여기 있는 프리펩들을 각자 일정한 간격을 띄어서 전부 배치해줘

### 에이전트의 기술적 해결책 및 아키텍처 의사결정(ADR) 요약
- **해결 방안**: Unity Editor 상에서 인메모리 컴파일을 수행하는 `execute_code` 도구를 이용하여 C# 스크립트를 동적 실행합니다.
- **의사결정**:
  - 프리팹 원본 연결(Prefab Connection) 유지를 위해 `PrefabUtility.InstantiatePrefab` API를 채택했습니다.
  - 대량의 프리팹 배치를 구조화하기 위해 루트 오브젝트(`Asset_Placement_Root`) 하위에 폴더별 서브 그룹(`[FolderName]_Group`)을 생성합니다.
  - 가시성 확보 및 겹침 방지를 위해 **10열 Grid** 방식(X축 3.0f, Z축 3.0f 간격)으로 정렬하고, 그룹 간에는 이전 그룹의 배치 종료 Z축 기준에 여유 공간(10.0f)을 더해 누적 오프셋을 적용합니다.
  - 배치 완료 후 `EditorSceneManager`를 통해 씬을 변경 상태(Dirty)로 마크하고 즉시 저장하도록 설계하였습니다.

### 🕒 2026-07-08 10:35 - 에셋 자동 배치 유틸리티 실행 및 씬 갱신
- **변경 목적**: `Asset_Placement` 씬에 지정된 폴더들의 모든 프리팹 및 모델 에셋들을 일정 간격으로 정렬 배치
- **수정/추가된 파일**: [Asset_Placement.unity](file:///c:/mainproject/Assets/Scene/Asset_Placement.unity) (수정), [prd.md](file:///c:/mainproject/prd.md) (신규), [prompts.md](file:///c:/mainproject/prompts.md) (신규)
- **세부 변경점**:
  - `execute_code` 도구를 사용해 Unity Editor C# 인메모리 컴파일 스크립트 실행
  - `Asset_Placement_Root` 게임 오브젝트 생성 및 폴더별 6개 서브 그룹(`SimpleZombies_Group`, `SimpleShopInteriors_Group`, `SimplePeople3_Group`, `SimplePeople2_Group`, `SimplePeople_Group`, `kenney_food-kit_Group`) 생성
  - 각 그룹 내의 프리팹/모델 에셋들을 **20열 Grid**(X축 간격 3m, Z축 간격 3m)로 정렬 배치
  - `kenney_food-kit`은 프리팹이 없고 3D 모델 파일(`.fbx`)만 존재하므로, `t:Model` 필터를 사용하고 중복 로드를 방지하기 위해 `FBX format` 경로의 모델만 필터링하여 배치하도록 처리
  - 프리팹 원본 링크를 유지하기 위해 `PrefabUtility.InstantiatePrefab` 활용
  - 배치 작업 완료 후 `EditorSceneManager`를 통해 씬을 MarkDirty 시키고 저장 완료

