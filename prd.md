# 제품 요구사항 정의서 (PRD) - 에셋 자동 배치 유틸리티

## 1. 개요
본 문서는 `Asset_Placement` 씬(Scene) 내에 프로젝트 내 지정된 여러 에셋 패키지의 프리팹들을 자동으로 정렬하여 배치하기 위한 요구사항을 정의합니다. 
레벨 디자인 및 리소스 검수를 용이하게 하기 위해, 각 폴더별로 카테고리를 분리하여 일정한 간격의 Grid 형태로 배치합니다.

## 2. 목표 및 요구사항
- **대상 씬**: `Assets/Scene/Asset_Placement.unity`
- **대상 에셋 폴더 목록**:
  - `Assets/SimpleZombies`
  - `Assets/SimpleShopInteriors`
  - `Assets/SimplePeople3`
  - `Assets/SimplePeople2`
  - `Assets/SimplePeople`
  - `Assets/kenney_food-kit`
- **배치 방식**:
  - 각 폴더 하위의 모든 프리팹(`*.prefab`)을 탐색하여 로드합니다.
  - 프리팹을 배치할 때, 씬의 루트에 `Asset_Placement_Root` 게임 오브젝트를 생성하고, 그 하위에 각 폴더명에 따른 서브 그룹 오브젝트(예: `SimpleZombies_Group`)를 생성하여 하이라키(Hierarchy) 구조를 깔끔하게 유지합니다.
  - 각 서브 그룹 내부의 프리팹 인스턴스들은 10열 Grid 구조로 배치합니다.
    - X축 간격: 3m
    - Z축 간격: 3m
  - 서브 그룹 간에 오브젝트가 겹치지 않도록, 이전 그룹의 배치가 끝난 시점의 Z축 좌표 뒤에 안전 거리를 확보하고 다음 그룹의 배치를 시작합니다.
  - Unity의 프리팹 원본 연결이 유실되지 않도록 `PrefabUtility.InstantiatePrefab` API를 통해 인스턴스화합니다.
  - 배치 완료 후 씬을 변경 상태(Dirty)로 표시하고 저장합니다.
