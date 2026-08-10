using System.Collections;
using System.Collections.Generic;
using Gameplay;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Scripts
{
    /// <summary>
    /// 내 집(노란 집) 현관 상호작용 스크립트.
    /// 마감 후 플레이어가 현관 근처에서 상호작용 키(F)를 누르면 화면이 검게 페이드아웃되고,
    /// 암전 위에 오늘의 영업 정산서(온 손님·성공/실패 주문·매출)를 주문서 느낌으로 띄운다.
    /// 정산서는 영수증이 인쇄되듯 위에서부터 한 줄씩 차례로 나타나고, 매출 숫자는 0부터
    /// 다라락 올라간다. 그 동안 취침 처리로 다음날 아침(08:00)으로 넘어가며 내 슬롯에
    /// 자동 저장되고(우상단 "저장 중..." 표시), F 또는 마우스 좌클릭으로 정산서를 닫으면
    /// 페이드인과 함께 플레이어가 현관 앞 출구 지점에서 아침을 맞는다.
    /// </summary>
    public class Home_Entrance : MonoBehaviour
    {
        [Header("참조")]
        [SerializeField] private Transform _player;
        [SerializeField] private CanvasGroup _fadeCanvasGroup;
        [SerializeField] private Transform _exitPoint;

        [Header("내 방 (비워두면 기존처럼 현관 앞에서 아침을 맞는다)")]
        [Tooltip("정산서를 닫은 뒤 플레이어가 서 있을 방 안 지점")]
        [SerializeField] private Transform _roomSpawnPoint;
        [Tooltip("이 지점 근처에서 F를 누르면 방을 나가 가게 앞으로 돌아간다")]
        [SerializeField] private Transform _roomDoor;

        [Header("상호작용 설정")]
        [SerializeField] private KeyCode _interactKey = KeyCode.F;
        [SerializeField] private float _interactDistance = 3f;

        [Header("연출 설정")]
        [SerializeField] private float _fadeDuration = 0.4f;

        [Tooltip("마지막 날(TimeManager.FINAL_DAY) 영업을 마치면 돌아갈 씬 이름")]
        [SerializeField] private string _mainMenuSceneName = "MainMenu";

        private const float PANEL_WIDTH = 560f;            // 정산서(영수증) 패널 폭
        private const float PANEL_BOTTOM_PAD = 34f;        // 마지막 줄 아래 여백 (패널 높이는 줄 수에 맞춰 자동 계산)
        private const float REVEAL_INTERVAL = 0.8f;        // 한 줄씩 나타나는 간격(초)

        // 정산서 줄 높이/간격 — 커서가 위에서부터 이 값들을 누적해 각 줄의 y를 정한다
        private const float ROW_HEIGHT = 44f;
        private const float TEXT_HEIGHT = 34f;
        private const float TITLE_HEIGHT = 48f;
        private const float DOTS_HEIGHT = 28f;

        // 고정 지출 — 매출과 무관하게 매일 빠져나간다 (잔액이 모자라면 마이너스가 된다)
        private const float WAGE_PER_CUSTOMER = 2f; // 직원 일급: 서빙 1건당 $2
        private const float DAILY_RENT = 10f;       // 일세 $10

        // 셔터 연출 치수. 낙하 시간은 효과음의 충격 지점(파형 실측 0.99초)에 맞춰 고정한다 —
        // 코루틴 시작과 동시에 클립을 재생하면 착지 순간에 "쾅"이 정확히 겹친다.
        private const string SHUTTER_SFX_PATH = "Audio/ShutterClose";
        private const float SHUTTER_FALL_SECONDS = 0.99f;
        private const float SHUTTER_BOUNCE_SECONDS = 0.16f; // 착지 반동에 걸리는 시간
        private const float SHUTTER_BOUNCE_PIXELS = 28f;    // 반동으로 위로 튀는 높이
        private const float SHUTTER_RISE_SECONDS = 0.45f;   // 아침에 셔터가 걷혀 올라가는 시간

        // 정산서 항목이 한 줄씩 인쇄될 때 울리는 "띵" 소리.
        // 원본 클립의 기본 주파수가 2823Hz(약 F7)로 너무 높아 5반음 내린다 — 2^(-5/12) ≈ 0.749.
        // pitch는 리샘플링이라 음정과 길이가 함께 변한다: 원본 꼬리 0.36초가 0.48초로 늘어난다.
        // 이 값이 REVEAL_INTERVAL을 넘으면 앞 소리가 다음 줄 소리에 물리므로 함께 봐야 한다.
        private const string DING_SFX_PATH = "Audio/SummaryDing";
        private const float DING_PITCH = 0.749f;

        // 매출 카운트업 효과음 — 원본 클립에서 상승감이 가장 좋은 10~15초 구간만 잘라 쓴다.
        // 숫자가 올라가는 시간을 이 구간 길이와 같게 묶어, 소리가 끊기거나 남지 않게 한다.
        private const string COUNTUP_SFX_PATH = "Audio/RevenueCountUp";

        // 정산 도장(경고/폐업)이 착지할 때 나는 도장 찍는 소리
        private const string STAMP_SFX_PATH = "Audio/StampPress";
        private const float COUNTUP_SFX_START = 10f;
        private const float COUNTUP_SFX_END = 12.5f;
        private const float REVENUE_COUNT_SECONDS = COUNTUP_SFX_END - COUNTUP_SFX_START;

        private const float MIDNIGHT_ROBBERY_RATIO = 0.15f; // 노숙 중 도둑맞는 보유 현금 비율

        private CharacterController _controller;
        private Player_Movement _movement;
        private Scripts.Camera.CameraRig _cameraRig; // 쓰러짐 연출 동안 시점 제어(LateUpdate 덮어쓰기)를 잠시 끈다
        private bool _isTransitioning;
        private bool _isInRoom; // 방 안에서 아침을 맞은 상태 — 문으로 나갈 때까지 시계가 멈춰 있다

        /// <summary>
        /// 플레이어가 지금 내 방 안에 있는지 여부.
        /// 같은 Tab 키를 방에서는 가구 주문 창(RoomShopUI), 가게에서는 레시피 북(RecipeBookUI)이
        /// 나눠 쓰기 위한 판정 기준이다.
        /// </summary>
        public bool IsInRoom => _isInRoom;

        /// <summary>현재 콜라이더가 집 안쪽 출입문인지 판정한다.</summary>
        public bool IsRoomDoor(Collider target)
        {
            if (target == null || _roomDoor == null || _roomDoor.parent == null)
            {
                return false;
            }

            Transform door = _roomDoor.parent.Find("Door");
            return door != null && target.transform == door;
        }
        private Canvas _summaryCanvas;
        private Canvas _exitConfirmCanvas; // "집 밖으로 나가시겠습니까?" 확인 팝업
        private Text _savingText;
        private Font _font;

        private RectTransform _shutterRect;  // FadeCanvas 아래 전체화면 검정 패널 — 셔터판으로 재사용
        private AudioSource _shutterAudio;
        private AudioSource _dingAudio;      // 피치가 달라 셔터와 소스를 분리한다 (한 소스에 피치를 갈아끼우면 상태가 취약해진다)
        private AudioSource _countUpAudio;   // 매출 카운트업 동안만 재생하는 상승음
        private AudioSource _stampAudio;     // 정산 도장 착지음
        private float _stolenAmount;         // 정산서에 표시할 도난 금액 (노숙한 날만 0보다 크다)
        private float _wageAmount;           // 오늘 지급한 직원 일급
        private float _rentAmount;           // 오늘 낸 일세

        // 한 줄씩 나타낼 정산서 요소들 (위에서부터 순서대로)과 매출 카운트업 대상
        private readonly List<GameObject> _revealItems = new List<GameObject>();
        // 그중 나타날 때 "띵" 소리를 낼 항목 (손님 수·성공·실패 집계 줄)
        private readonly List<GameObject> _dingItems = new List<GameObject>();
        private GameObject _revenueRow;
        private Text _revenueValueText;
        private float _revenueTarget;

        private void Start()
        {
            if (_player != null)
            {
                _controller = _player.GetComponent<CharacterController>();
                _movement = _player.GetComponent<Player_Movement>();
            }

            _cameraRig = FindFirstObjectByType<Scripts.Camera.CameraRig>();

            // 셔터 연출은 씬의 검정 페이드 패널(FadeCanvas/FadeImage)을 그대로 셔터판으로 쓴다.
            // 인스펙터 필드를 새로 만들면 이 스크립트가 놓인 씬을 전부 다시 배선해야 해서 자동 해석한다.
            if (_fadeCanvasGroup != null)
            {
                Image fadeImage = _fadeCanvasGroup.GetComponentInChildren<Image>(true);
                if (fadeImage != null)
                {
                    _shutterRect = fadeImage.rectTransform;
                }
                else
                {
                    Debug.LogWarning("[Home_Entrance] FadeCanvas 아래 Image를 찾지 못해 셔터 대신 즉시 암전으로 대체합니다.", this);
                }
            }

            _shutterAudio = CreateSfxSource(SHUTTER_SFX_PATH, 1f);
            _dingAudio = CreateSfxSource(DING_SFX_PATH, DING_PITCH);
            _countUpAudio = CreateSfxSource(COUNTUP_SFX_PATH, 1f);
            _stampAudio = CreateSfxSource(STAMP_SFX_PATH, 1f);

            // 자정(24:00)까지 귀가하지 않으면 길가에서 쓰러지는 강제 취침 연출로 이어진다
            if (Gameplay.TimeManager.Instance != null)
            {
                Gameplay.TimeManager.Instance.MidnightReached += HandleMidnightReached;
                Gameplay.TimeManager.Instance.HomeMorningReached += HandleHomeMorningReached;
            }
        }

        private void OnDestroy()
        {
            if (Gameplay.TimeManager.Instance != null)
            {
                Gameplay.TimeManager.Instance.MidnightReached -= HandleMidnightReached;
                Gameplay.TimeManager.Instance.HomeMorningReached -= HandleHomeMorningReached;
            }
        }

        /// <summary>자정 도달: 정산(귀가) 연출이 진행 중이 아니면 노숙 쓰러짐 시퀀스를 시작한다.</summary>
        private void HandleMidnightReached()
        {
            if (_isTransitioning || _player == null || _fadeCanvasGroup == null || _exitPoint == null)
            {
                return;
            }

            StartCoroutine(CollapseRoutine());
        }

        /// <summary>집 안에서 시간이 다음 날 08:00에 도달하면 정산·저장을 진행하고 방에서 아침을 맞는다.</summary>
        private void HandleHomeMorningReached()
        {
            if (_isTransitioning || !_isInRoom)
            {
                return;
            }

            StartCoroutine(EnterHomeRoutine());
        }

        private void Update()
        {
            // 확인 팝업이 떠 있으면 예/아니오 외의 입력은 받지 않는다
            if (_exitConfirmCanvas != null)
            {
                UpdateExitConfirm();
                return;
            }

            // 연출 중이거나 필수 참조가 없으면 입력을 받지 않는다.
            if (_isTransitioning || _player == null || _fadeCanvasGroup == null || _exitPoint == null)
            {
                return;
            }

            // 레시피 북이 펼쳐진 동안, 그리고 같은 프레임의 F를 앉기/일어나기가 소비한 경우에는
            // F 상호작용을 받지 않는다
            if (!Input.GetKeyDown(KeyBindings.ResolveInteract(_interactKey)) || Gameplay.RecipeBookUI.IsBookOpen
                || Player_Sitting.ConsumedThisFrame)
            {
                return;
            }

            // 방 안에 있는 동안은 현관이 아니라 방문(門)만 반응한다.
            // 거리만 보면 문을 등지고 있어도 나가지므로, 화면 중앙 레이가 실제로 문에 닿았는지까지 본다
            // (재료통·선반과 동일한 조준 규약). 확인 팝업을 띄운 뒤 예를 골라야 실제로 나간다.
            if (_isInRoom)
            {
                if (!IsAimingAtRoomDoor())
                {
                    return;
                }

                // 잘 수 있는 밤(마감 + 잔여 주문 없음)에는 문이 열리지 않는다 — 침대에 누워야 하루가 넘어간다.
                // 주문이 남아 아직 잘 수 없는 마감 시간대는 그대로 통과시킨다: 여기서까지 막으면
                // 자지도 나가지도 못한 채 자정 노숙까지 갇힌다.
                if (Gameplay.TimeManager.Instance != null && Gameplay.TimeManager.Instance.CanSleep
                    && !Gameplay.TimeManager.Instance.IsHomeOvernight)
                {
                    Gameplay.ScreenToast.Show("밤에는 밖에 나갈 수 없습니다 — 침대에서 자세요");
                    return;
                }

                ShowExitConfirm();
                return;
            }

            // 현관 지점(자기 자신)과 플레이어 사이 거리로 상호작용 가능 여부를 판정한다.
            if (Vector3.Distance(_player.position, transform.position) > _interactDistance)
            {
                return;
            }

            // 처리 중인 주문이 남아 있으면 아예 집에 들어갈 수 없다 — 손님을 세워둔 채
            // 퇴근하거나 방을 구경하러 가는 우회로를 막는다. 주문은 손님 인내심이 다하면
            // 스스로 취소되므로(Customer) 여기서 막아도 영구히 갇히지 않는다.
            int waitingOrders = OrderManager.Instance != null ? OrderManager.Instance.ActiveOrderCount : 0;
            if (waitingOrders > 0)
            {
                Gameplay.ScreenToast.Show($"손님이 기다리고 있어요 — 남은 주문 {waitingOrders}건");
                return;
            }

            // 침대 보유 여부와 무관하게 방으로 들어간다. 마감 후에는 방 안에서 야간 시계가
            // 다음 날 08:00까지 흐르며, 그 전에 나오면 암전 중 즉시 다음 날로 정산한다.
            bool canSleep = Gameplay.TimeManager.Instance == null || Gameplay.TimeManager.Instance.CanSleep;
            if (_roomSpawnPoint != null)
            {
                StartCoroutine(VisitRoomRoutine());
                return;
            }

            if (!canSleep)
            {
                Debug.Log("[Home_Entrance] 방 지점이 없어 낮 방문이 불가합니다");
                return;
            }

            StartCoroutine(EnterHomeRoutine());
        }

        /// <summary>
        /// 침대에 누워 하루를 마친다 — 현관 귀가와 같은 취침 시퀀스(셔터 암전 → 정산 →
        /// 아침 8시 페이드인)를 시작한다. Player_Sitting이 침대 눕기에서 호출한다.
        /// 취침 불가(마감 전)이거나 전환 연출 중이면 시작하지 않고 false를 반환한다.
        /// </summary>
        public bool TrySleepFromBed()
        {
            if (_isTransitioning || _player == null || _fadeCanvasGroup == null)
            {
                return false;
            }
            if (Gameplay.TimeManager.Instance != null && !Gameplay.TimeManager.Instance.CanSleep)
            {
                return false;
            }

            StartCoroutine(EnterHomeRoutine());
            return true;
        }

        /// <summary>
        /// 집 출입 연출 전체 시퀀스:
        /// 페이드아웃 → 암전 중 플레이어 재배치 → 정산서 인쇄 연출 + 취침(자동 저장) →
        /// F/좌클릭 대기 → 정산서 제거 → 페이드인(아침).
        /// </summary>
        private IEnumerator EnterHomeRoutine()
        {
            _isTransitioning = true;

            // 암전 중 플레이어가 움직이지 못하도록 이동 스크립트를 잠시 끈다.
            if (_movement != null)
            {
                _movement.enabled = false;
            }

            yield return ShutterDownRoutine();
            yield return SleepAndSummaryRoutine(false, false);
        }

        /// <summary>
        /// 방 입장 시퀀스: 취침 없이 방으로 들어간다 (짧은 암전 → 방 안 이동 → 밝아짐).
        /// 마감(18시) 전 낮 방문이면 방에 있는 동안 시계와 매장을 함께 멈춘다 —
        /// 방을 구경하는 사이에 영업시간이 통째로 날아가지 않게 하기 위함이다.
        /// 마감 후 퇴근 방문이면 시계를 멈추지 않는다: 밤 시간은 계속 흘러야 하며
        /// (침대에서 자야 다음날 08:00), 그대로 두면 "집에 들어오자마자 시간이 얼어버리는" 문제가 된다.
        /// </summary>
        private IEnumerator VisitRoomRoutine()
        {
            _isTransitioning = true;

            if (_movement != null)
            {
                _movement.enabled = false;
            }

            bool isAfterClosing = Gameplay.TimeManager.Instance != null
                                  && Gameplay.TimeManager.Instance.Phase == Gameplay.DayPhase.Closed;

            if (!isAfterClosing)
            {
                if (Gameplay.TimeManager.Instance != null)
                {
                    Gameplay.TimeManager.Instance.SetClockPaused(true);
                }

                // 낮 방문 한정: 시계만 멈추면 손님 인내심·쥐 도주는 실시간으로 계속 흘러
                // "방에 들어갔다 나왔더니 다 망해 있는" 불합리가 생기므로 매장도 함께 얼린다
                SetStoreActorsFrozen(true);
            }

            yield return FadeRoutine(0f, 1f);
            TeleportPlayer(_roomSpawnPoint);
            _isInRoom = true;

            // 마감 후 귀가하면 침대 보유 여부와 무관하게 18:00 이후 시간이 다음 날 08:00까지 흐른다.
            if (isAfterClosing && Gameplay.TimeManager.Instance != null)
            {
                Gameplay.TimeManager.Instance.BeginHomeOvernight();
            }
            yield return FadeRoutine(1f, 0f);

            if (_movement != null)
            {
                _movement.enabled = true;
            }

            _isTransitioning = false;
        }

        /// <summary>
        /// 매장 진행 정지/재개 — 손님·쥐의 FSM(Update)과 스포너를 함께 끈다.
        /// 방문 시작(VisitRoomRoutine)과 방 퇴장(LeaveRoomRoutine)이 짝으로 호출한다.
        /// (드문 이벤트라 Find 계열 호출 허용 — 매 프레임 경로 아님)
        /// </summary>
        private void SetStoreActorsFrozen(bool frozen)
        {
            foreach (Gameplay.Customer customer in Gameplay.Customer.Active)
            {
                if (customer != null)
                {
                    customer.enabled = !frozen;
                }
            }

            foreach (Gameplay.Rat rat in Gameplay.Rat.Active)
            {
                if (rat != null)
                {
                    rat.enabled = !frozen;
                }
            }

            var customerSpawner = FindFirstObjectByType<Gameplay.CustomerSpawner>();
            if (customerSpawner != null)
            {
                customerSpawner.enabled = !frozen;
            }

            var ratSpawner = FindFirstObjectByType<Gameplay.RatSpawner>();
            if (ratSpawner != null)
            {
                ratSpawner.enabled = !frozen;
            }
        }

        /// <summary>
        /// 화면 중앙 레이가 방문(門)에 닿았는지 판정한다.
        /// 문 오브젝트는 RoomDoorPoint의 형제 "Door" — 콜라이더를 맞혀야 나가기가 뜬다.
        /// </summary>
        private bool IsAimingAtRoomDoor()
        {
            if (_roomDoor == null || UnityEngine.Camera.main == null)
            {
                return false;
            }

            Transform doorMesh = _roomDoor.parent != null ? _roomDoor.parent.Find("Door") : null;
            if (doorMesh == null)
            {
                return false;
            }

            Ray aimRay = UnityEngine.Camera.main.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            return Physics.Raycast(aimRay, out RaycastHit hit, _interactDistance * 2f, ~0, QueryTriggerInteraction.Ignore)
                && hit.collider.transform == doorMesh;
        }

        /// <summary>
        /// "집 밖으로 나가시겠습니까?" 확인 팝업을 띄운다.
        /// 실수로 하루를 시작해 버리는 일이 없도록 예를 눌러야만 나간다.
        /// 키보드(Y = 예, N/Esc = 아니오)와 마우스 클릭을 모두 받으며, 열려 있는 동안에는
        /// 커서를 풀고 이동/시점 조작을 잠근다 (재료 신청 UI와 동일 규약).
        /// </summary>
        private void ShowExitConfirm()
        {
            if (_exitConfirmCanvas != null)
            {
                return;
            }

            EnsureEventSystem();

            if (_font == null)
            {
                _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }

            var canvasGo = new GameObject("ExitConfirmCanvas");
            canvasGo.transform.SetParent(transform, false);
            _exitConfirmCanvas = canvasGo.AddComponent<Canvas>();
            _exitConfirmCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _exitConfirmCanvas.sortingOrder = 900;

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>(); // 버튼 클릭 판정에 필요

            var canvasRect = _exitConfirmCanvas.transform as RectTransform;
            RectTransform box = CreateRect("Box", canvasRect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560f, 240f));
            box.gameObject.AddComponent<Image>().color = new Color(0.12f, 0.13f, 0.16f, 0.96f);

            CreateText(box, "집 밖으로 나가시겠습니까?", 32, FontStyle.Bold, new Color(0.94f, 0.94f, 0.96f),
                new Vector2(0f, -72f), new Vector2(500f, 44f), TextAnchor.MiddleCenter);

            // 마우스로도 고를 수 있도록 실제 버튼을 둔다 — 키보드(Y/N)는 그대로 병행 지원한다
            CreateConfirmButton(box, "예 (Y)", new Vector2(-110f, -160f), new Color(0.24f, 0.46f, 0.30f), ConfirmExit);
            CreateConfirmButton(box, "아니오 (N)", new Vector2(110f, -160f), new Color(0.34f, 0.24f, 0.26f), CloseExitConfirm);

            SetPlayerControlLocked(true);
        }

        /// <summary>확인 팝업의 버튼 하나(색 박스 + 가운데 글자 + 클릭 처리)를 만든다.</summary>
        private void CreateConfirmButton(RectTransform parent, string label, Vector2 position, Color color, UnityEngine.Events.UnityAction onClick)
        {
            RectTransform buttonRect = CreateRect("Button_" + label, parent, new Vector2(0.5f, 1f), position, new Vector2(180f, 56f));
            Image background = buttonRect.gameObject.AddComponent<Image>();
            background.color = color;

            Button button = buttonRect.gameObject.AddComponent<Button>();
            button.targetGraphic = background; // 런타임 생성 버튼은 타겟을 직접 지정해야 hover 틴트가 동작한다
            button.onClick.AddListener(onClick);

            // CreateText는 부모 상단 앵커 기준이라, 버튼 높이의 절반만큼 내려야 글자가 정중앙에 온다
            CreateText(buttonRect, label, 26, FontStyle.Bold, new Color(0.96f, 0.96f, 0.98f),
                new Vector2(0f, -28f), new Vector2(180f, 40f), TextAnchor.MiddleCenter);
        }

        /// <summary>확인 팝업이 떠 있는 동안의 입력 처리 — 키보드 예/아니오만 받는다 (클릭은 버튼이 처리).</summary>
        private void UpdateExitConfirm()
        {
            if (Input.GetKeyDown(KeyCode.Y))
            {
                ConfirmExit();
            }
            else if (Input.GetKeyDown(KeyCode.N) || Input.GetKeyDown(KeyCode.Escape))
            {
                CloseExitConfirm();
            }
        }

        /// <summary>"예" 선택 — 팝업을 닫고 방을 나가는 연출을 시작한다. (버튼/Y 키 공용 진입점)</summary>
        private void ConfirmExit()
        {
            CloseExitConfirm();
            if (Gameplay.TimeManager.Instance != null && Gameplay.TimeManager.Instance.IsHomeOvernight)
            {
                StartCoroutine(FinishNightAndExitRoutine());
            }
            else
            {
                StartCoroutine(LeaveRoomRoutine());
            }
        }

        private void CloseExitConfirm()
        {
            if (_exitConfirmCanvas == null)
            {
                return;
            }

            Destroy(_exitConfirmCanvas.gameObject);
            _exitConfirmCanvas = null;
            SetPlayerControlLocked(false);
        }

        /// <summary>uGUI 버튼 클릭에 필요한 EventSystem이 씬에 없으면 만든다 (재료 신청 UI와 동일 규약).</summary>
        private static void EnsureEventSystem()
        {
            if (FindFirstObjectByType<EventSystem>() == null)
            {
                var eventSystemGo = new GameObject("EventSystem");
                eventSystemGo.AddComponent<EventSystem>();
                eventSystemGo.AddComponent<StandaloneInputModule>();
            }
        }

        /// <summary>확인 팝업이 떠 있는 동안 커서를 풀고 이동/시점 조작을 잠근다.</summary>
        private void SetPlayerControlLocked(bool locked)
        {
            Cursor.lockState = locked ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = locked;

            if (_movement != null)
            {
                _movement.enabled = !locked;
            }
            KeyBindings.GameplayInputLocked = locked;
        }

        /// <summary>08:00 이전에 집을 나가면 암전 중 정산·저장하고 다음 날 아침 현관 앞으로 이동한다.</summary>
        private IEnumerator FinishNightAndExitRoutine()
        {
            _isTransitioning = true;
            if (_movement != null)
            {
                _movement.enabled = false;
            }

            yield return ShutterDownRoutine();
            yield return SleepAndSummaryRoutine(false, true);
        }

        /// <summary>
        /// 방을 나가는 시퀀스: 짧은 암전 → 가게 앞(출구 지점)으로 이동 → 밝아지며 시계 재개.
        /// 셔터 "쾅" 연출은 하루 마감의 신호라 방 안팎 이동에는 어울리지 않아 단순 페이드를 쓴다.
        /// </summary>
        private IEnumerator LeaveRoomRoutine()
        {
            _isTransitioning = true;

            if (_movement != null)
            {
                _movement.enabled = false;
            }

            yield return FadeRoutine(0f, 1f);
            TeleportPlayer(_exitPoint);
            _isInRoom = false;
            yield return FadeRoutine(1f, 0f);

            // 집 밖으로 나온 이 시점부터 다시 시간이 흐른다 — 얼려둔 매장도 함께 재개
            if (Gameplay.TimeManager.Instance != null)
            {
                Gameplay.TimeManager.Instance.SetClockPaused(false);
            }
            SetStoreActorsFrozen(false);

            if (_movement != null)
            {
                _movement.enabled = true;
            }

            _isTransitioning = false;
        }

        /// <summary>화면 암전 알파를 from에서 to로 부드럽게 옮긴다 (짧은 장소 이동용).</summary>
        private IEnumerator FadeRoutine(float from, float to)
        {
            float elapsed = 0f;
            while (elapsed < _fadeDuration)
            {
                elapsed += Time.deltaTime;
                _fadeCanvasGroup.alpha = Mathf.Lerp(from, to, elapsed / _fadeDuration);
                yield return null;
            }
            _fadeCanvasGroup.alpha = to;
        }

        /// <summary>
        /// 플레이어를 지정 지점으로 순간이동시킨다 (수평 방향도 그 지점을 따라간다).
        /// CharacterController는 내부에 위치를 캐싱하므로 껐다 켜야 이동이 정상 반영된다.
        /// </summary>
        private void TeleportPlayer(Transform target)
        {
            if (target == null)
            {
                return;
            }

            if (_controller != null)
            {
                _controller.enabled = false;
            }

            _player.SetPositionAndRotation(target.position, Quaternion.Euler(0f, target.eulerAngles.y, 0f));

            if (_controller != null)
            {
                _controller.enabled = true;
            }
        }

        /// <summary>연출용 효과음 AudioSource를 런타임에 붙인다. 클립을 못 찾으면 null을 반환한다.</summary>
        private AudioSource CreateSfxSource(string resourcePath, float pitch)
        {
            var clip = Resources.Load<AudioClip>(resourcePath);
            if (clip == null)
            {
                Debug.LogWarning($"[Home_Entrance] 효과음({resourcePath})을 찾지 못했습니다.", this);
                return null;
            }

            var source = gameObject.AddComponent<AudioSource>();
            source.clip = clip;
            source.playOnAwake = false;
            source.pitch = pitch;
            // 3D로 두면 현관 오브젝트와 플레이어 사이 거리로 감쇠가 걸린다 —
            // 이 연출은 플레이어를 출구 지점으로 텔레포트시키므로 볼륨이 들쭉날쭉해진다
            source.spatialBlend = 0f;
            return source;
        }

        /// <summary>
        /// 자정 귀가 실패 시퀀스: 그 자리에서 쓰러지는 연출(카메라 기울기 + 페이드아웃) 뒤,
        /// 남은 주문을 실패 처리하고 정규 귀가와 같은 정산서 시퀀스로 이어진다.
        /// </summary>
        private IEnumerator CollapseRoutine()
        {
            _isTransitioning = true;

            if (_movement != null)
            {
                _movement.enabled = false;
            }

            yield return CollapseFadeRoutine();
            yield return SleepAndSummaryRoutine(true, true);
        }

        /// <summary>
        /// 암전 이후의 공통 시퀀스: 플레이어 재배치 → (강제 취침이면 잔여 주문 취소) →
        /// 정산서 인쇄 연출 + 취침(자동 저장) → F/좌클릭 대기 → 페이드인(아침).
        /// </summary>
        private IEnumerator SleepAndSummaryRoutine(bool forcedByMidnight, bool wakeOutside)
        {
            // 정산서를 닫고 집 밖으로 나올 때까지 시계를 멈춘다 — 플레이어가 F를 누르지 않는
            // 동안 혼자 시각이 흘러 아침을 넘기고 영업이 시작되던 버그를 막는다.
            if (Gameplay.TimeManager.Instance != null)
            {
                Gameplay.TimeManager.Instance.SetClockPaused(true);
            }

            // 집에 들어가 잔 경우에만, 화면이 검은 동안 플레이어를 현관 출구 지점으로 옮기고
            // 집에서 나온 방향(출구의 정면)을 보게 한다.
            // 노숙(자정 쓰러짐)은 길에서 그대로 아침을 맞아야 하므로 쓰러진 자리와 방향을 유지한다 —
            // 여기서 옮기면 길에서 기절했는데 집 앞에서 깨어나는 모순이 생긴다.
            if (!forcedByMidnight)
            {
                // 내 방이 배선돼 있으면 방 안에서, 없으면 기존처럼 현관 앞에서 아침을 맞는다.
                _isInRoom = !wakeOutside && _roomSpawnPoint != null;
                TeleportPlayer(_isInRoom ? _roomSpawnPoint : _exitPoint);
            }

            // 자정 강제 취침: 처리하지 못한 주문을 실패로 확정한다 — 정산서 조립 전에
            // 취소해야 오늘의 "실패한 주문" 집계에 포함된다 (취침 후 취소되면 다음날 통계가 오염된다)
            if (forcedByMidnight && OrderManager.Instance != null)
            {
                var unfinishedOrders = new List<Order>(OrderManager.Instance.ActiveOrders);
                foreach (Order unfinished in unfinishedOrders)
                {
                    unfinished.Cancel();
                }
            }

            // 노숙한 날은 잠든 사이 보유 현금의 15%를 도둑맞는다. 정산서 조립 "전"에 차감해야
            // 정산서가 도난액을 인쇄할 수 있고, 이어지는 자동 저장에도 반영된다.
            // 방 안에서 자정을 맞은 경우는 길이 아니라 제 집이므로 도난은 없다 (그대로 잠들 뿐).
            _stolenAmount = 0f;
            if (forcedByMidnight && !_isInRoom)
            {
                // Mathf.Round는 .5에서 짝수로 반올림(banker's rounding)하므로 사사오입을 직접 계산한다
                // (잔액 $5의 15%인 0.75는 $1, $4의 15%인 0.6은 $1로 올림)
                _stolenAmount = Mathf.Floor(MoneyManager.Balance * MIDNIGHT_ROBBERY_RATIO + 0.5f);
                // 도난액은 잔액의 15%를 반올림한 값이라 잔액을 넘을 수 없다 — TrySpend는 실패하지 않는다
                MoneyManager.TrySpend(_stolenAmount);
            }

            // 고정 지출: 직원 일급과 일세. 잔액이 모자라도 반드시 나가는 항목이므로
            // ForceSpend로 마이너스 잔액을 허용한다 (선택 지출인 재료 신청과 다른 규약).
            // 일급은 "서빙 1건당 $2"지만 AI 직원이 아직 연결되지 않아 오늘 온 손님 수로 대신 센다.
            _wageAmount = DailyStats.CustomerCount * WAGE_PER_CUSTOMER;
            _rentAmount = DAILY_RENT;
            MoneyManager.ForceSpend(_wageAmount);
            MoneyManager.ForceSpend(_rentAmount);

            // 정산서는 취침 처리(SleepToNextDay)가 오늘 통계를 리셋하기 "전"에 조립해야 한다.
            BuildSummaryCanvas();

            // 마지막 날 밤이면 다음날로 넘기지 않는다 — 넘기면 존재하지 않는 11일차가 세이브에 남는다.
            // 정산서는 위에서 이미 조립됐으므로, 오늘 실적을 보여준 뒤 메인메뉴로 돌아간다.
            bool isFinalNight = Gameplay.TimeManager.Instance != null
                                && Gameplay.TimeManager.Instance.IsFinalDay;

            // 취침 처리 — 다음날 아침(08:00)으로 넘어가며, 내 슬롯 자동 저장까지 함께 수행된다.
            // (정규 귀가는 CanSleep일 때만 진입하고, 자정 쓰러짐은 force로 잔여 주문 검사를 건너뛴다)
            if (Gameplay.TimeManager.Instance != null && !isFinalNight)
            {
                Gameplay.TimeManager.Instance.SleepToNextDay(forcedByMidnight);
            }

            // 영수증 인쇄 연출: 위에서부터 한 줄씩 나타나고 매출은 카운트업된다.
            // 그 동안 우상단에는 "저장 중..." 이 유지된다 (PlayerPrefs 저장 자체는 동기라 이미 끝난 상태).
            yield return RevealSummaryRoutine();

            // 파산 판정 — 정산(일급·일세 차감) 후 잔액이 음수면: 첫날은 경고 도장,
            // 이틀 연속이면 폐업 도장 후 메인메뉴. 경고 상태는 슬롯 세이브에 함께 저장되며
            // 흑자로 회복하면 해제된다. (세이브 파일에 담아야 클라우드 동기화·새 게임 초기화에 함께 딸려간다)
            bool isBankruptcyEnding = false;
            int bankruptcySlot = SaveManager.CurrentSlot;
            if (isFinalNight)
            {
                SaveManager.MarkCleared(bankruptcySlot);
                yield return StampRoutine("CLEAR!", "10일간의 장사를 무사히 마쳤습니다",
                    stampColorOverride: new Color(0.08f, 0.55f, 0.28f));
            }
            else if (MoneyManager.Balance < 0f)
            {
                if (!SaveManager.GetBankruptcyWarned(bankruptcySlot))
                {
                    SaveManager.SetBankruptcyWarned(bankruptcySlot, true);
                    yield return StampRoutine("WARNING!", "잔액 마이너스 — 내일도 적자면 폐업합니다");
                }
                else
                {
                    isBankruptcyEnding = true;
                    SaveManager.SetBankruptcyWarned(bankruptcySlot, false); // 재도전이 경고 상태를 물려받지 않게
                    yield return StampRoutine("CLOSING\nDOWN", "이틀 연속 적자 — 은행이 가게를 회수했습니다",
                        new Vector2(430f, 250f), 68);
                }
            }
            else
            {
                SaveManager.SetBankruptcyWarned(bankruptcySlot, false); // 흑자 — 경고 해제
            }

            if (_savingText != null)
            {
                if (isFinalNight)
                {
                    _savingText.text = "CLEAR! 저장 완료";
                }
                else
                {
                    int slot = SaveManager.CurrentSlot;
                    _savingText.text = slot >= 0 ? $"슬롯 {slot + 1} 저장 완료" : "저장 실패 — 빈 슬롯 없음";
                }
            }

            // F 또는 마우스 좌클릭으로 정산서를 닫을 때까지 대기한다.
            while (!Input.GetKeyDown(KeyBindings.ResolveInteract(_interactKey)) && !Input.GetMouseButtonDown(0))
            {
                yield return null;
            }

            // 파산 확정: 그 슬롯의 세이브를 지우고(폐업 = 이 판은 끝), 정산서가 어둠에 잠기고
            // GAME OVER가 떠오른 뒤 메인메뉴로 돌아간다. 삭제하지 않으면 마이너스 잔액인 채로
            // 이어하기가 되어 다음날 곧바로 다시 폐업 판정을 받는 상태가 된다.
            if (isBankruptcyEnding)
            {
                SaveManager.DeleteSave(bankruptcySlot);
                yield return GameOverRoutine();
                yield break;
            }

            // 마지막 날은 셔터를 올리지 않고 그대로 메인메뉴로 돌아간다.
            // (결과 화면은 아직 없으므로 정산서를 마지막 화면으로 삼는다)
            if (isFinalNight)
            {
                global::UI.ScreenFader.FadeToScene(_mainMenuSceneName);
                yield break;
            }

            if (_summaryCanvas != null)
            {
                Destroy(_summaryCanvas.gameObject);
            }

            yield return ShutterUpRoutine();

            // 방에서 깨어났다면 시계는 방문을 열고 나갈 때(LeaveRoomRoutine) 다시 흐른다.
            // 노숙한 날은 길에서 바로 아침이므로 여기서 곧장 재개한다.
            if (!_isInRoom && Gameplay.TimeManager.Instance != null)
            {
                Gameplay.TimeManager.Instance.SetClockPaused(false);
            }

            if (_movement != null)
            {
                _movement.enabled = true;
            }

            _isTransitioning = false;
        }

        // ─────────────────────── 셔터 여닫기 연출 ───────────────────────

        /// <summary>
        /// 셔터 내리기: 검정 패널이 화면 위에서 가속 낙하해 바닥을 치고, 위로 살짝 반동한 뒤 안착한다.
        /// 낙하 시간이 효과음의 충격 지점(0.99초)과 같아서 착지 순간에 "쾅"이 겹친다.
        /// </summary>
        private IEnumerator ShutterDownRoutine()
        {
            _fadeCanvasGroup.alpha = 1f;

            if (_shutterRect == null)
            {
                yield break; // 셔터판을 못 찾은 경우: 위 알파만으로 즉시 암전
            }

            float travel = GetShutterTravel();
            SetShutterOffset(travel); // 낙하 시작 전에 화면 위로 완전히 치워 둔다

            if (_shutterAudio != null)
            {
                _shutterAudio.Play();
            }

            // 낙하: 진행도를 제곱해 중력처럼 뒤로 갈수록 빨라지는 낙하감을 준다
            float elapsed = 0f;
            while (elapsed < SHUTTER_FALL_SECONDS)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / SHUTTER_FALL_SECONDS);
                SetShutterOffset(Mathf.Lerp(travel, 0f, progress * progress));
                yield return null;
            }

            // 착지 반동("쿠쿵"): 화면을 다 덮은 뒤 아래로 더 내려가도 검정 위 검정이라 보이지 않는다.
            // 반대로 위로 튕기면 하단에 게임 화면이 얇게 드러나며 부딪힌 충격이 실제로 눈에 보인다.
            elapsed = 0f;
            while (elapsed < SHUTTER_BOUNCE_SECONDS)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / SHUTTER_BOUNCE_SECONDS);
                SetShutterOffset(Mathf.Sin(progress * Mathf.PI) * SHUTTER_BOUNCE_PIXELS);
                yield return null;
            }

            SetShutterOffset(0f);
        }

        /// <summary>셔터 올리기(아침): 반동 없이 위로 걷혀 올라간 뒤 위치·알파를 원복한다.</summary>
        private IEnumerator ShutterUpRoutine()
        {
            if (_shutterRect == null)
            {
                _fadeCanvasGroup.alpha = 0f;
                yield break;
            }

            float travel = GetShutterTravel();
            float elapsed = 0f;

            while (elapsed < SHUTTER_RISE_SECONDS)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / SHUTTER_RISE_SECONDS);
                // easeOut — 처음엔 시원하게 걷히고 끝에서 감속한다 (아침이라 반동은 주지 않는다)
                SetShutterOffset(Mathf.Lerp(0f, travel, 1f - (1f - progress) * (1f - progress)));
                yield return null;
            }

            // 다른 암전 경로(노숙 쓰러짐 페이드 등)가 영향받지 않도록 위치·알파를 원상복구한다
            SetShutterOffset(0f);
            _fadeCanvasGroup.alpha = 0f;
        }

        /// <summary>셔터가 화면을 완전히 벗어나기까지의 이동량 — 캔버스 단위 화면 높이.</summary>
        private float GetShutterTravel()
        {
            // CanvasScaler 설정에 의존하지 않도록 캔버스 rect에서 직접 읽는다
            var canvasRect = _fadeCanvasGroup.transform as RectTransform;
            return canvasRect != null ? canvasRect.rect.height : 1080f;
        }

        /// <summary>셔터판을 세로로만 이동시킨다 (+가 위, 0이 화면을 정확히 덮는 위치).</summary>
        private void SetShutterOffset(float y)
        {
            _shutterRect.anchoredPosition = new Vector2(_shutterRect.anchoredPosition.x, y);
        }

        /// <summary>
        /// 노숙 쓰러짐 연출: 카메라가 옆으로 기울어지며(롤 회전) 화면이 어두워진다.
        /// CameraRig가 매 프레임(LateUpdate) 카메라 포즈를 덮어쓰므로 연출 동안만 꺼두고,
        /// 암전이 끝나면 자세·시점 제어를 원상복구한다 (아침은 정상 시점으로 페이드인).
        /// </summary>
        private IEnumerator CollapseFadeRoutine()
        {
            if (_cameraRig != null)
            {
                _cameraRig.enabled = false;
            }

            Transform cameraTransform = null;
            Quaternion uprightRotation = Quaternion.identity;
            if (UnityEngine.Camera.main != null)
            {
                cameraTransform = UnityEngine.Camera.main.transform;
                uprightRotation = cameraTransform.localRotation;
            }

            float duration = Mathf.Max(_fadeDuration, 0.8f); // 쓰러지는 모습이 보이도록 최소 시간을 확보한다
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / duration);

                if (cameraTransform != null)
                {
                    // 진행도를 제곱해 뒤로 갈수록 빨라지는 낙하감(힘이 풀리는 느낌)을 준다
                    cameraTransform.localRotation = uprightRotation * Quaternion.Euler(0f, 0f, 75f * progress * progress);
                }
                _fadeCanvasGroup.alpha = progress;
                yield return null;
            }

            _fadeCanvasGroup.alpha = 1f;

            if (cameraTransform != null)
            {
                cameraTransform.localRotation = uprightRotation;
            }
            if (_cameraRig != null)
            {
                _cameraRig.enabled = true;
            }
        }

        // ─────────────────────── 정산서 UI 조립 (코드 조립 — 프로젝트 UI 공통 규약) ───────────────────────

        /// <summary>
        /// 암전 위에 표시할 오늘의 영업 정산서(주문서 느낌의 영수증 패널)와
        /// 우상단 "저장 중..." 표시를 조립한다. 통계는 DailyStats에서 읽는다.
        /// 정산서 각 줄은 숨긴 채로 만들어 두고, RevealSummaryRoutine이 한 줄씩 켠다.
        /// </summary>
        private void BuildSummaryCanvas()
        {
            if (_font == null)
            {
                _font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }

            var canvasGo = new GameObject("DaySummaryCanvas");
            canvasGo.transform.SetParent(transform, false);
            _summaryCanvas = canvasGo.AddComponent<Canvas>();
            _summaryCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _summaryCanvas.sortingOrder = 1000; // 암전 오버레이(FadeCanvas, 999)보다 위

            var scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // 영수증 종이 패널 (미색) — 종이는 먼저 보이고, 내용이 위에서부터 인쇄된다.
            // 높이는 줄을 다 쌓은 뒤 커서 위치로 확정한다 (도난/일급/일세로 줄 수가 달라지므로).
            var canvasRect = _summaryCanvas.transform as RectTransform;
            RectTransform panel = CreateRect("Receipt", canvasRect, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(PANEL_WIDTH, 0f));
            panel.gameObject.AddComponent<Image>().color = new Color(0.96f, 0.93f, 0.85f, 0.98f);

            Color ink = new Color(0.18f, 0.15f, 0.12f);      // 영수증 잉크색
            Color faint = new Color(0.5f, 0.45f, 0.4f);      // 옅은 보조색
            Color expense = new Color(0.62f, 0.16f, 0.12f);  // 차감 줄(도난·일급·일세) — 붉은 잉크
            const string dots = "····························································";

            _revealItems.Clear();
            _dingItems.Clear();
            int day = Gameplay.TimeManager.Instance != null ? Gameplay.TimeManager.Instance.Day : 1;

            // 커서: 패널 위쪽 끝에서 아래로 누적한 거리. 줄을 추가할 때마다 TakeRow가 밀어 내린다.
            float cursor = 0f;

            AddRevealItem(CreateText(panel, "LET's HIM COOK!", 26, FontStyle.Bold, faint,
                new Vector2(0f, TakeRow(ref cursor, 30f, TEXT_HEIGHT)), new Vector2(PANEL_WIDTH - 100f, TEXT_HEIGHT), TextAnchor.MiddleCenter));

            // 제목이 찍히는 순간 "띵" — 정산서가 떴다는 신호
            AddRevealItem(CreateText(panel, $"{day}일차 영업 정산서", 38, FontStyle.Bold, ink,
                new Vector2(0f, TakeRow(ref cursor, 12f, TITLE_HEIGHT)), new Vector2(PANEL_WIDTH - 100f, TITLE_HEIGHT), TextAnchor.MiddleCenter), true);

            AddRevealItem(CreateText(panel, dots, 22, FontStyle.Normal, faint,
                new Vector2(0f, TakeRow(ref cursor, 10f, DOTS_HEIGHT)), new Vector2(PANEL_WIDTH - 80f, DOTS_HEIGHT), TextAnchor.MiddleCenter));

            // 집계 세 줄도 "띵"을 낸다. 차감 줄들은 손해 보는 항목이라 경쾌한 알림음이 톤에 맞지 않는다.
            AddRevealItem(CreateStatRow(panel, "오늘 온 손님", $"{DailyStats.CustomerCount}명", TakeRow(ref cursor, 22f, ROW_HEIGHT), ink, false), true);
            AddRevealItem(CreateStatRow(panel, "성공한 주문", $"{DailyStats.CompletedOrderCount}건", TakeRow(ref cursor, 12f, ROW_HEIGHT), ink, false), true);
            AddRevealItem(CreateStatRow(panel, "실패한 주문", $"{DailyStats.FailedOrderCount}건", TakeRow(ref cursor, 12f, ROW_HEIGHT), ink, false), true);

            AddRevealItem(CreateText(panel, dots, 22, FontStyle.Normal, faint,
                new Vector2(0f, TakeRow(ref cursor, 16f, DOTS_HEIGHT)), new Vector2(PANEL_WIDTH - 80f, DOTS_HEIGHT), TextAnchor.MiddleCenter));

            // 회계 열의 첫 줄 — 어제에서 이월된 잔액. 이 줄이 없으면 "매출 - 일급 - 일세"와
            // 맨 아래 잔액(지갑 총액)이 맞지 않아 계산이 틀린 것처럼 보인다.
            AddRevealItem(CreateStatRow(panel, "시작 잔액", $"${DailyStats.StartBalance:0.##}",
                TakeRow(ref cursor, 22f, ROW_HEIGHT), ink, false));

            // 매출 줄: 0에서 시작해 RevealSummaryRoutine이 실제 값까지 다라락 올린다
            _revenueTarget = DailyStats.Revenue;
            RectTransform revenueRow = CreateStatRow(panel, "오늘 매출", "$0", TakeRow(ref cursor, 10f, ROW_HEIGHT), ink, true);
            _revenueRow = revenueRow.gameObject;
            _revenueValueText = revenueRow.Find("Value").GetComponent<Text>();
            AddRevealItem(revenueRow);

            // 낮 동안 쓴 돈(재료 신청·가구 구매)은 지갑에서 이미 빠져나갔지만 정산서에는 항목이 없어,
            // 열의 합이 맞지 않는 원인이었다. 개별 지출을 따로 집계하는 대신 회계 항등식으로 역산한다:
            //   시작 잔액 + 매출 - 구매 - 도난 - 일급 - 일세 = 현재 잔액
            // 이렇게 하면 새로운 지출 경로가 생겨도 집계 코드를 손대지 않아도 열이 항상 맞는다.
            float purchaseAmount = DailyStats.StartBalance + DailyStats.Revenue
                                   - _stolenAmount - _wageAmount - _rentAmount - MoneyManager.Balance;
            if (purchaseAmount > 0.005f)
            {
                AddRevealItem(CreateStatRow(panel, "재료·물품 구매", $"-${purchaseAmount:0.##}",
                    TakeRow(ref cursor, 10f, ROW_HEIGHT), expense, false));
            }

            // 매출 아래로 차감 항목을 붉은 잉크로 인쇄한다 —
            // 돈이 이유 없이 줄어든 것처럼 보이지 않도록 플레이어에게 사유를 알린다
            if (_stolenAmount > 0f)
            {
                AddRevealItem(CreateStatRow(panel, "도난", $"-${_stolenAmount:0.##}", TakeRow(ref cursor, 10f, ROW_HEIGHT), expense, false));
            }
            AddRevealItem(CreateStatRow(panel, "직원 일급", $"-${_wageAmount:0.##}", TakeRow(ref cursor, 10f, ROW_HEIGHT), expense, false));
            AddRevealItem(CreateStatRow(panel, "일세", $"-${_rentAmount:0.##}", TakeRow(ref cursor, 10f, ROW_HEIGHT), expense, false));

            AddRevealItem(CreateText(panel, dots, 22, FontStyle.Normal, faint,
                new Vector2(0f, TakeRow(ref cursor, 16f, DOTS_HEIGHT)), new Vector2(PANEL_WIDTH - 80f, DOTS_HEIGHT), TextAnchor.MiddleCenter));

            // 차감까지 반영된 최종 잔액 — 마이너스면 붉은 잉크로 경고한다
            AddRevealItem(CreateStatRow(panel, "잔액", $"${MoneyManager.Balance:0.##}",
                TakeRow(ref cursor, 10f, ROW_HEIGHT), MoneyManager.Balance < 0f ? expense : ink, true));

            AddRevealItem(CreateText(panel, "이어서 하려면 [F] 를 누르세요", 22, FontStyle.Normal, faint,
                new Vector2(0f, TakeRow(ref cursor, 30f, 32f)), new Vector2(PANEL_WIDTH - 80f, 32f), TextAnchor.MiddleCenter));

            // 줄을 다 쌓았으니 종이 높이를 확정한다 (줄들은 패널 위쪽 앵커라 위치가 유지된다)
            panel.sizeDelta = new Vector2(PANEL_WIDTH, cursor + PANEL_BOTTOM_PAD);

            // 우상단 저장 표시 (패널 밖, 화면 코너) — 인쇄 연출과 무관하게 즉시 보인다
            RectTransform savingRect = CreateRect("SavingText", canvasRect, new Vector2(1f, 1f), new Vector2(-40f, -40f), new Vector2(360f, 30f));
            savingRect.pivot = new Vector2(1f, 1f);
            _savingText = savingRect.gameObject.AddComponent<Text>();
            _savingText.font = _font;
            _savingText.text = "저장 중...";
            _savingText.fontSize = 22;
            _savingText.fontStyle = FontStyle.Bold;
            _savingText.color = new Color(1f, 0.95f, 0.8f);
            _savingText.alignment = TextAnchor.UpperRight;
        }

        /// <summary>
        /// 커서를 gap만큼 내린 뒤 높이 height인 줄을 차지하고, 그 줄의 중심 y(패널 위쪽 기준 음수)를 돌려준다.
        /// 조건부 줄(도난·일급·일세)이 늘어도 아래 줄들이 자동으로 밀리게 하는 레이아웃 규약이다.
        /// </summary>
        private static float TakeRow(ref float cursor, float gap, float height)
        {
            cursor += gap;
            float centerY = -(cursor + height * 0.5f);
            cursor += height;
            return centerY;
        }

        /// <summary>
        /// 정산서 요소를 숨긴 채 인쇄(한 줄씩 표시) 대기열에 넣는다.
        /// ding이 true면 그 줄이 나타나는 순간 "띵" 소리가 함께 울린다.
        /// </summary>
        private void AddRevealItem(Component element, bool ding = false)
        {
            element.gameObject.SetActive(false);
            _revealItems.Add(element.gameObject);

            if (ding)
            {
                _dingItems.Add(element.gameObject);
            }
        }

        /// <summary>
        /// 영수증 인쇄 연출: 요소들을 위에서부터 한 줄씩 차례로 켜고,
        /// 매출 줄이 나타나면 숫자를 0부터 오늘 매출까지 올린다.
        /// </summary>
        private IEnumerator RevealSummaryRoutine()
        {
            foreach (GameObject item in _revealItems)
            {
                if (item == null)
                {
                    yield break; // 정산서가 이미 닫혔다
                }

                item.SetActive(true);

                // 집계 줄이 찍히는 순간에 맞춰 "띵"을 울린다
                if (_dingAudio != null && _dingItems.Contains(item))
                {
                    _dingAudio.Play();
                }

                if (item == _revenueRow)
                {
                    yield return CountUpRevenueRoutine();
                }

                yield return new WaitForSeconds(REVEAL_INTERVAL);
            }
        }

        /// <summary>매출 숫자를 0에서 오늘 매출까지 일정 시간에 걸쳐 올린다.</summary>
        private IEnumerator CountUpRevenueRoutine()
        {
            // 매출 줄이 켜진 직후 프레임은 UI 재조립/폰트 아틀라스 생성으로 길어질 수 있어
            // 한 프레임 쉬고 시작한다 — 시작하자마자 값이 중간까지 점프해 보이는 문제 방지
            yield return null;

            // 상승음을 10초 지점부터 재생한다 — 카운트업 시간이 구간 길이(2.5초)와 같게 묶여 있어
            // 숫자가 다 오르는 순간 소리도 함께 끝난다
            if (_countUpAudio != null)
            {
                _countUpAudio.time = COUNTUP_SFX_START;
                _countUpAudio.Play();
            }

            // 카운트업 시간은 당일 매출과 무관하게 상승음 구간 길이(2.5초)로 고정한다 —
            // 소리는 끝에서 끊기므로 카운트업 길이가 곧 소리 길이가 된다.
            float countSeconds = REVENUE_COUNT_SECONDS;

            float elapsed = 0f;
            while (elapsed < countSeconds)
            {
                // 프레임 스파이크가 있어도 표시 값이 크게 건너뛰지 않도록 프레임당 진행량을 제한한다
                elapsed += Mathf.Min(Time.deltaTime, 1f / 30f);
                if (_revenueValueText == null)
                {
                    StopCountUpAudio(); // 정산서가 이미 닫혔다 — 소리가 남지 않게 끊는다
                    yield break;
                }

                float value = Mathf.Lerp(0f, _revenueTarget, elapsed / countSeconds);
                _revenueValueText.text = $"${value:0.##}";
                yield return null;
            }

            _revenueValueText.text = $"${_revenueTarget:0.##}"; // 보간 오차 없이 정확한 값으로 마무리

            // 숫자가 다 올랐다는 마무리 신호: 상승음을 끊고 "띵"을 울린다
            StopCountUpAudio();
            if (_dingAudio != null)
            {
                _dingAudio.Play();
            }
        }

        /// <summary>매출 상승음을 즉시 끊는다 (구간 끝 도달, 또는 정산서가 먼저 닫힌 경우).</summary>
        private void StopCountUpAudio()
        {
            if (_countUpAudio != null)
            {
                _countUpAudio.Stop();
            }
        }

        /// <summary>
        /// 정산 항목 한 줄: 왼쪽 라벨 · 오른쪽 값 (emphasize면 매출처럼 굵고 크게).
        /// 라벨/값 텍스트를 함께 담는 행 컨테이너를 만들어 반환한다 — 인쇄 연출이 행 단위로 켠다.
        /// </summary>
        private RectTransform CreateStatRow(RectTransform panel, string label, string value, float y, Color ink, bool emphasize)
        {
            Vector2 rowSize = new Vector2(PANEL_WIDTH - 100f, 44f);
            RectTransform row = CreateRect("Row_" + label, panel, new Vector2(0.5f, 1f), new Vector2(0f, y), rowSize);

            int size = emphasize ? 34 : 28;
            FontStyle style = emphasize ? FontStyle.Bold : FontStyle.Normal;
            Vector2 center = new Vector2(0f, -rowSize.y * 0.5f); // 행 컨테이너 중앙
            CreateText(row, label, size, style, ink, center, rowSize, TextAnchor.MiddleLeft);
            Text valueText = CreateText(row, value, size, style, ink, center, rowSize, TextAnchor.MiddleRight);
            valueText.name = "Value"; // 매출 카운트업이 행에서 값 텍스트를 찾는 기준
            return row;
        }

        /// <summary>상단 중앙 앵커 기준으로 텍스트 한 줄을 만든다.</summary>
        private Text CreateText(RectTransform parent, string content, int size, FontStyle style, Color color,
            Vector2 position, Vector2 rectSize, TextAnchor alignment)
        {
            RectTransform rect = CreateRect("Text", parent, new Vector2(0.5f, 1f), position, rectSize);
            Text text = rect.gameObject.AddComponent<Text>();
            text.font = _font;
            text.text = content;
            text.fontSize = size;
            text.fontStyle = style;
            text.color = color;
            text.alignment = alignment;
            return text;
        }

        /// <summary>
        /// 정산서 위에 고무도장이 쾅 찍히는 연출 — 기본은 붉은색이며 CLEAR는 초록색을 주입한다.
        /// 크게 나타났다가 순식간에 축소되며
        /// 착지하고, 착지 순간 셔터 충격음을 짧게 재생한다. 도장 아래에 사유 한 줄을 남긴다.
        /// </summary>
        private IEnumerator StampRoutine(string title, string subtitle, Vector2? stampSizeOverride = null,
            int titleFontSize = 62, Color? stampColorOverride = null)
        {
            if (_summaryCanvas == null)
            {
                yield break;
            }

            var canvasRect = _summaryCanvas.GetComponent<RectTransform>();
            Color stampColor = stampColorOverride ?? new Color(0.78f, 0.08f, 0.06f);
            Vector2 stampSize = stampSizeOverride ?? new Vector2(430f, 140f);

            // 도장판: 붉은 테두리 + 종이색 속판 + 붉은 굵은 글자, 살짝 기울여 고무도장 느낌
            RectTransform stamp = CreateRect("SettlementStamp", canvasRect,
                new Vector2(0.5f, 0.5f), new Vector2(24f, -30f), stampSize);
            stamp.localRotation = Quaternion.Euler(0f, 0f, 12f);
            stamp.gameObject.AddComponent<Image>().color = stampColor;
            RectTransform inner = CreateRect("Inner", stamp,
                new Vector2(0.5f, 0.5f), Vector2.zero, stampSize - new Vector2(24f, 24f));
            inner.gameObject.AddComponent<Image>().color = new Color(0.96f, 0.93f, 0.85f, 1f);
            // CreateText는 부모 "상단" 앵커 기준이라, 속판 높이의 절반만큼 내려야 글자가 박스 정중앙에 온다
            // (기존 -8은 글자가 박스 위로 삐져나가던 원인)
            float innerHeight = stampSize.y - 24f;
            CreateText(inner, title, titleFontSize, FontStyle.Bold, stampColor,
                new Vector2(0f, -innerHeight * 0.5f), stampSize - new Vector2(30f, 40f), TextAnchor.MiddleCenter);

            // 사유 한 줄 — 도장 아래 수평 표기 (도장 높이에 맞춰 내려간다)
            RectTransform subtitleRect = CreateRect("StampSubtitle", canvasRect,
                new Vector2(0.5f, 0.5f), new Vector2(0f, -(30f + stampSize.y * 0.5f + 58f)), new Vector2(680f, 32f));
            Text subtitleText = subtitleRect.gameObject.AddComponent<Text>();
            subtitleText.font = _font;
            subtitleText.text = subtitle;
            subtitleText.fontSize = 22;
            subtitleText.fontStyle = FontStyle.Bold;
            subtitleText.color = stampColor;
            subtitleText.alignment = TextAnchor.MiddleCenter;

            // 내려찍힘: 큰 상태에서 가속하며 축소 착지
            const float slamSeconds = 0.12f;
            float elapsed = 0f;
            while (elapsed < slamSeconds)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / slamSeconds);
                stamp.localScale = Vector3.one * Mathf.Lerp(2.4f, 1f, t * t);
                yield return null;
            }
            stamp.localScale = Vector3.one;

            // 착지 순간 도장 찍는 소리
            if (_stampAudio != null)
            {
                _stampAudio.Play();
            }

            // 착지 반동: 살짝 부풀었다 제자리
            const float reboundSeconds = 0.1f;
            elapsed = 0f;
            while (elapsed < reboundSeconds)
            {
                elapsed += Time.deltaTime;
                stamp.localScale = Vector3.one * (1f + 0.08f * Mathf.Sin(Mathf.Clamp01(elapsed / reboundSeconds) * Mathf.PI));
                yield return null;
            }
            stamp.localScale = Vector3.one;

            yield return new WaitForSeconds(0.7f); // 도장 여운 — 다음 진행(저장 문구/F 대기) 전 잠깐 멈춤
        }

        /// <summary>
        /// 파산 엔딩: 정산서가 어둠에 잠기고(정산서 캔버스는 암전보다 위라 알파를 함께 내린다)
        /// GAME OVER가 서서히 떠오른 뒤 메인메뉴로 돌아간다.
        /// </summary>
        private IEnumerator GameOverRoutine()
        {
            CanvasGroup receiptGroup = _summaryCanvas != null
                ? _summaryCanvas.gameObject.AddComponent<CanvasGroup>()
                : null;

            const float darkenSeconds = 1.2f;
            float elapsed = 0f;
            while (elapsed < darkenSeconds)
            {
                elapsed += Time.deltaTime;
                float t = Mathf.Clamp01(elapsed / darkenSeconds);
                if (receiptGroup != null)
                {
                    receiptGroup.alpha = 1f - t;
                }
                _fadeCanvasGroup.alpha = t;
                yield return null;
            }

            if (_summaryCanvas != null)
            {
                Destroy(_summaryCanvas.gameObject);
            }

            // 검은 화면 위 GAME OVER — 서서히 떠오른다
            var canvasGo = new GameObject("GameOverCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 2000; // 암전(999)·정산서(1000)보다 위
            CanvasGroup group = canvasGo.AddComponent<CanvasGroup>();
            group.alpha = 0f;

            var gameOverCanvasRect = canvasGo.GetComponent<RectTransform>();
            RectTransform textRect = CreateRect("GameOverText", gameOverCanvasRect,
                new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, 150f));
            Text gameOverText = textRect.gameObject.AddComponent<Text>();
            gameOverText.font = _font;
            gameOverText.text = "GAME OVER";
            gameOverText.fontSize = 96;
            gameOverText.fontStyle = FontStyle.Bold;
            gameOverText.color = new Color(0.85f, 0.12f, 0.1f);
            gameOverText.alignment = TextAnchor.MiddleCenter;

            const float riseSeconds = 1f;
            elapsed = 0f;
            while (elapsed < riseSeconds)
            {
                elapsed += Time.deltaTime;
                group.alpha = Mathf.Clamp01(elapsed / riseSeconds);
                yield return null;
            }

            yield return new WaitForSeconds(1.6f);
            global::UI.ScreenFader.FadeToScene(_mainMenuSceneName);
        }

        private static RectTransform CreateRect(string rectName, RectTransform parent, Vector2 anchor, Vector2 anchoredPosition, Vector2 size)
        {
            var go = new GameObject(rectName);
            var rect = go.AddComponent<RectTransform>();
            rect.SetParent(parent, false);
            rect.anchorMin = anchor;
            rect.anchorMax = anchor;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = size;
            return rect;
        }
    }
}
