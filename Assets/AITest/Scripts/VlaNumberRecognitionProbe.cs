using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using AI.Teleop;
using Gameplay;
using Scripts;
using Scripts.ServeMode;
using Scripts.VLA;
using UnityEngine;

namespace AITest
{
    /// <summary>
    /// 같은 화면에서 지시문의 고객 번호만 바꿔 X-VLA가 번호를 실제로 구분하는지 검사한다.
    /// 별도 VlaNumberRecognitionTest 씬에서만 사용하며 기존 롤아웃 평가에는 영향을 주지 않는다.
    /// </summary>
    [DefaultExecutionOrder(-9500)]
    [DisallowMultipleComponent]
    public sealed class VlaNumberRecognitionProbe : MonoBehaviour
    {
        private const int CaptureWidth = 512;
        private const int CaptureHeight = 288;
        private const int JpgQuality = 85;
        private const int DecisionTicks = 16;
        private const float DecisionThreshold = 0.02f;
        private const float PairSeparationThreshold = 0.04f;

        [SerializeField] private string _serverUrl = "ws://127.0.0.1:8766/infer";
        [SerializeField] private string _checkpointLabel = "X-VLA-FSM (xvla-base에서 신규 학습)";
        [SerializeField] private bool _autoStart = true;

        [Serializable]
        private sealed class ObsMessage
        {
            public string type = "obs";
            public int obs_id;
            public float capture_time;
            public string image_jpg_b64;
            public float[] state;
            public string instruction;
        }

        [Serializable]
        private sealed class ChunkMessage
        {
            public string type;
            public int obs_id;
            public float[] actions_flat;
            public int chunk_len;
            public int action_dim;
        }

        [Serializable]
        private sealed class SampleResult
        {
            public int pairIndex;
            public int layoutIndex;
            public string badgeMode;
            public int leftNumber;
            public int rightNumber;
            public int targetNumber;
            public string expectedSide;
            public string instruction;
            public float meanForward;
            public float meanStrafe;
            public float meanYaw;
            public float meanPitch;
            public float meanInteract;
            public float decisionScore;
            public bool ambiguous;
            public bool correct;
            public int decisionTicks;
        }

        [Serializable]
        private sealed class ModeSummary
        {
            public string badgeMode;
            public int total;
            public int correct;
            public int ambiguous;
            public float accuracy;
            public int pairedTotal;
            public int pairedSeparated;
            public float pairedSeparationRate;
            public float meanLeftTargetScore;
            public float meanRightTargetScore;
        }

        [Serializable]
        private sealed class ProbeReport
        {
            public string schema = "vla_number_recognition_probe_v1";
            public string generatedAtUtc;
            public string scene;
            public string checkpoint;
            public string serverUrl;
            public string instructionHint =
                "TASK_STAGE=CHECK_NUMBER VLM_RESULT=TARGET_UNCLEAR";
            public string method;
            public string verdict;
            public ModeSummary[] summaries;
            public SampleResult[] samples;
        }

        private ClientWebSocket _socket;
        private ObservationFrameCapture _frameCapture;
        private Camera _camera;
        private AI_Movement _movement;
        private TeleopFirstPersonCameraRig _cameraRig;
        private CustomerStatusUI _leftUi;
        private CustomerStatusUI _rightUi;
        private Customer _leftCustomer;
        private Customer _rightCustomer;
        private GameObject _leftInstance;
        private GameObject _rightInstance;
        private int _nextObsId = 1;
        private string _outputDirectory;
        private readonly List<SampleResult> _samples = new List<SampleResult>();

        private static readonly int[,] NumberPairs =
        {
            { 2, 7 },
            { 3, 12 },
            { 8, 15 },
            { 4, 10 },
        };

        private void Awake()
        {
            // 복제한 AIModelTest 씬의 기존 장시간 롤아웃 부트스트랩이 함께 실행되지 않게 한다.
            AITestBootstrap existingEvaluation = FindFirstObjectByType<AITestBootstrap>();
            if (existingEvaluation != null)
            {
                existingEvaluation.enabled = false;
            }

            // 원본 스포너가 테스트 도중 임의 고객을 추가하면 이미지 조건이 달라진다.
            CustomerSpawner[] spawners = FindObjectsByType<CustomerSpawner>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            for (int index = 0; index < spawners.Length; index++)
            {
                spawners[index].enabled = false;
            }
        }

        private IEnumerator Start()
        {
            if (!_autoStart)
            {
                yield break;
            }

            yield return RunProbe();
        }

        private IEnumerator RunProbe()
        {
            _outputDirectory = Path.GetFullPath(Path.Combine(
                Application.dataPath,
                "..",
                "Logs",
                "VlaNumberRecognition"));
            Directory.CreateDirectory(_outputDirectory);

            string setupError = SetupControlledScene();
            if (!string.IsNullOrEmpty(setupError))
            {
                Debug.LogError("[VlaNumberProbe] 설정 실패: " + setupError, this);
                yield break;
            }

            yield return null;
            yield return new WaitForEndOfFrame();

            _socket = new ClientWebSocket();
            _socket.Options.KeepAliveInterval = TimeSpan.FromSeconds(10);
            Task connectTask = _socket.ConnectAsync(new Uri(_serverUrl), CancellationToken.None);
            float connectDeadline = Time.realtimeSinceStartup + 60f;
            while (!connectTask.IsCompleted && Time.realtimeSinceStartup < connectDeadline)
            {
                yield return null;
            }
            if (!connectTask.IsCompleted || connectTask.IsFaulted || _socket.State != WebSocketState.Open)
            {
                string detail = connectTask.Exception != null
                    ? connectTask.Exception.GetBaseException().Message
                    : "연결 시간 초과";
                Debug.LogError("[VlaNumberProbe] 서버 연결 실패: " + detail, this);
                yield break;
            }

            _frameCapture = new ObservationFrameCapture(CaptureWidth, CaptureHeight);
            Debug.Log("[VlaNumberProbe] 번호 인식 분리 테스트 시작 — 힌트 없음, 같은 화면/다른 목표 지시문");

            for (int pairIndex = 0; pairIndex < NumberPairs.GetLength(0); pairIndex++)
            {
                int first = NumberPairs[pairIndex, 0];
                int second = NumberPairs[pairIndex, 1];
                for (int layoutIndex = 0; layoutIndex < 2; layoutIndex++)
                {
                    int leftNumber = layoutIndex == 0 ? first : second;
                    int rightNumber = layoutIndex == 0 ? second : first;
                    AssignNumber(_leftCustomer, _leftUi, leftNumber);
                    AssignNumber(_rightCustomer, _rightUi, rightNumber);

                    // CustomerStatusUI.Update가 새 번호 문자열을 실제 Text에 반영할 시간을 준다.
                    yield return null;
                    yield return new WaitForEndOfFrame();

                    byte[] enhancedImage = Capture(true);
                    byte[] normalImage = Capture(false);
                    if (pairIndex == 0 && layoutIndex == 0)
                    {
                        File.WriteAllBytes(Path.Combine(_outputDirectory, "sample_enhanced_badge.jpg"), enhancedImage);
                        File.WriteAllBytes(Path.Combine(_outputDirectory, "sample_normal_badge.jpg"), normalImage);
                    }

                    byte[][] images = { enhancedImage, normalImage };
                    string[] modes = { "enhanced_observation", "normal_player_view" };
                    for (int modeIndex = 0; modeIndex < modes.Length; modeIndex++)
                    {
                        for (int targetIndex = 0; targetIndex < 2; targetIndex++)
                        {
                            int targetNumber = targetIndex == 0 ? leftNumber : rightNumber;
                            string expectedSide = targetIndex == 0 ? "left" : "right";
                            string instruction = "serve customer " + targetNumber +
                                " TASK_STAGE=CHECK_NUMBER VLM_RESULT=TARGET_UNCLEAR";
                            ObsMessage request = new ObsMessage
                            {
                                obs_id = _nextObsId++,
                                capture_time = Time.realtimeSinceStartup,
                                image_jpg_b64 = Convert.ToBase64String(images[modeIndex]),
                                state = new[] { 0f, 0f, 0f, 1f, 0f },
                                instruction = instruction,
                            };

                            Task<string> queryTask = SendAndReceiveAsync(JsonUtility.ToJson(request), 30);
                            float queryDeadline = Time.realtimeSinceStartup + 35f;
                            while (!queryTask.IsCompleted && Time.realtimeSinceStartup < queryDeadline)
                            {
                                yield return null;
                            }
                            if (!queryTask.IsCompleted || queryTask.IsFaulted)
                            {
                                string detail = queryTask.Exception != null
                                    ? queryTask.Exception.GetBaseException().Message
                                    : "응답 시간 초과";
                                Debug.LogError("[VlaNumberProbe] 추론 실패: " + detail, this);
                                yield break;
                            }

                            ChunkMessage chunk = JsonUtility.FromJson<ChunkMessage>(queryTask.Result);
                            SampleResult result;
                            string parseError;
                            if (!TryMeasureChunk(
                                    chunk,
                                    pairIndex,
                                    layoutIndex,
                                    modes[modeIndex],
                                    leftNumber,
                                    rightNumber,
                                    targetNumber,
                                    expectedSide,
                                    instruction,
                                    out result,
                                    out parseError))
                            {
                                Debug.LogError("[VlaNumberProbe] 응답 규약 오류: " + parseError, this);
                                yield break;
                            }
                            _samples.Add(result);
                            Debug.Log(
                                "[VlaNumberProbe] " + modes[modeIndex] +
                                " 배치=" + leftNumber + "|" + rightNumber +
                                " 목표=" + targetNumber + "(" + expectedSide + ")" +
                                " score=" + result.decisionScore.ToString("F3") +
                                " correct=" + result.correct);
                        }
                    }
                }
            }

            ProbeReport report = BuildReport();
            string reportPath = Path.Combine(
                _outputDirectory,
                "vla_number_recognition_" + DateTime.UtcNow.ToString("yyyyMMdd_HHmmss") + ".json");
            File.WriteAllText(reportPath, JsonUtility.ToJson(report, true));
            Debug.Log("[VlaNumberProbe] 완료 — " + report.verdict + "\n리포트: " + reportPath);

            ObservationCameraRegistry.Release(_camera);
            yield return CloseSocketAsync();
        }

        private string SetupControlledScene()
        {
            ServeModeBootstrap bootstrap = FindFirstObjectByType<ServeModeBootstrap>();
            ServeModeRoleBindings roles = bootstrap != null
                ? bootstrap.GetComponent<ServeModeRoleBindings>()
                : null;
            if (bootstrap == null || roles == null || roles.TeleopWorkerRig == null || roles.TeleopCamera == null)
            {
                return "ServeMode 역할 또는 1인칭 카메라 참조가 없습니다.";
            }

            _movement = roles.TeleopWorkerRig;
            _camera = roles.TeleopCamera;
            _cameraRig = _camera.GetComponent<TeleopFirstPersonCameraRig>();
            if (_cameraRig == null)
            {
                return "TeleopFirstPersonCameraRig가 없습니다.";
            }

            ServeModeCharacterSwap characterSwap = bootstrap.GetComponent<ServeModeCharacterSwap>();
            ServeModeCookNpc cookNpc = bootstrap.GetComponent<ServeModeCookNpc>();
            if (characterSwap != null)
            {
                characterSwap.enabled = false;
            }
            if (cookNpc != null)
            {
                cookNpc.enabled = false;
            }
            if (roles.CookRig != null)
            {
                roles.CookRig.SetMoveInput(Vector2.zero);
                roles.CookRig.gameObject.SetActive(false);
            }

            _movement.DebugControlSuppressed = true;
            _movement.SetMoveInput(Vector2.zero);

            CustomerSpawner sourceSpawner = FindFirstObjectByType<CustomerSpawner>(FindObjectsInactive.Include);
            if (sourceSpawner == null)
            {
                return "고객 프리팹을 제공할 CustomerSpawner가 없습니다.";
            }
            GameObject[] prefabs = ServeModeReflection.GetField<GameObject[]>(sourceSpawner, "_customerPrefabs");
            if (prefabs == null || prefabs.Length == 0 || prefabs[0] == null)
            {
                return "고객 프리팹 배열이 비어 있습니다.";
            }

            Seat leftSeat;
            Seat rightSeat;
            if (!TryChooseSeatPair(out leftSeat, out rightSeat))
            {
                return "같은 방향을 보는 좌석 두 개를 찾지 못했습니다.";
            }

            Vector3 midpoint = (leftSeat.transform.position + rightSeat.transform.position) * 0.5f;
            Vector3 seatAxis = rightSeat.transform.position - leftSeat.transform.position;
            seatAxis.y = 0f;
            seatAxis.Normalize();
            Vector3 viewSide = Vector3.Cross(Vector3.up, seatAxis).normalized;
            Vector3 firstViewPosition = midpoint + viewSide * 5.5f;
            Vector3 secondViewPosition = midpoint - viewSide * 5.5f;
            int firstBlockedSightLines = CountBlockedBadgeSightLines(
                firstViewPosition,
                leftSeat,
                rightSeat);
            int secondBlockedSightLines = CountBlockedBadgeSightLines(
                secondViewPosition,
                leftSeat,
                rightSeat);
            Vector3 cameraPosition;
            if (firstBlockedSightLines != secondBlockedSightLines)
            {
                cameraPosition = firstBlockedSightLines < secondBlockedSightLines
                    ? firstViewPosition
                    : secondViewPosition;
            }
            else
            {
                cameraPosition = Vector3.SqrMagnitude(
                        _movement.transform.position - firstViewPosition) <=
                    Vector3.SqrMagnitude(_movement.transform.position - secondViewPosition)
                        ? firstViewPosition
                        : secondViewPosition;
            }

            Vector3 viewForward = (midpoint - cameraPosition).normalized;
            Vector3 viewRight = Vector3.Cross(Vector3.up, viewForward).normalized;
            float leftViewportOrder = Vector3.Dot(
                leftSeat.transform.position - midpoint,
                viewRight);
            float rightViewportOrder = Vector3.Dot(
                rightSeat.transform.position - midpoint,
                viewRight);
            if (leftViewportOrder > rightViewportOrder)
            {
                Seat swap = leftSeat;
                leftSeat = rightSeat;
                rightSeat = swap;
            }
            Vector3 lookDirection = midpoint + Vector3.up * 2.2f - cameraPosition;
            Quaternion workerRotation = Quaternion.LookRotation(
                new Vector3(lookDirection.x, 0f, lookDirection.z).normalized,
                Vector3.up);

            CharacterController controller = _movement.GetComponent<CharacterController>();
            bool controllerWasEnabled = controller != null && controller.enabled;
            if (controller != null)
            {
                controller.enabled = false;
            }
            _movement.transform.SetPositionAndRotation(cameraPosition, workerRotation);
            if (controller != null)
            {
                controller.enabled = controllerWasEnabled;
            }

            _cameraRig.SetPitchDegrees(0f);
            _cameraRig.SnapToAnchor();
            _camera.transform.rotation = Quaternion.LookRotation(lookDirection.normalized, Vector3.up);

            ServeModeObservationBodyMask bodyMask = _camera.GetComponent<ServeModeObservationBodyMask>();
            if (bodyMask == null)
            {
                bodyMask = _camera.gameObject.AddComponent<ServeModeObservationBodyMask>();
            }
            bodyMask.Initialize(_camera, _movement.GetComponentsInChildren<Renderer>(true));

            _leftInstance = CreateControlledCustomer(
                prefabs[0],
                "NumberProbe_LeftCustomer",
                leftSeat.transform.position,
                FaceCameraRotation(leftSeat.transform.position, cameraPosition),
                out _leftCustomer,
                out _leftUi);
            _rightInstance = CreateControlledCustomer(
                prefabs[0],
                "NumberProbe_RightCustomer",
                rightSeat.transform.position,
                FaceCameraRotation(rightSeat.transform.position, cameraPosition),
                out _rightCustomer,
                out _rightUi);
            if (_leftCustomer == null || _rightCustomer == null || _leftUi == null || _rightUi == null)
            {
                return "통제 고객 생성에 실패했습니다.";
            }

            if (!EnsureTrayHeld())
            {
                return "학습 상태와 같은 hand_occupied=1을 만들 ServingTray를 들지 못했습니다.";
            }

            Debug.Log(
                "[VlaNumberProbe] 통제 장면 준비 — 좌석=" + leftSeat.name + ", " + rightSeat.name +
                ", 카메라=" + _camera.transform.position.ToString("F2") +
                ", 시야차단 후보=" + firstBlockedSightLines + "/" + secondBlockedSightLines);
            return string.Empty;
        }

        private bool TryChooseSeatPair(out Seat leftSeat, out Seat rightSeat)
        {
            leftSeat = null;
            rightSeat = null;
            Seat[] seats = FindObjectsByType<Seat>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            float bestScore = float.MaxValue;
            for (int first = 0; first < seats.Length; first++)
            {
                for (int second = first + 1; second < seats.Length; second++)
                {
                    float distance = Vector3.Distance(seats[first].transform.position, seats[second].transform.position);
                    float heightDifference = Mathf.Abs(
                        seats[first].transform.position.y - seats[second].transform.position.y);
                    if (heightDifference > 0.5f || distance < 1.2f || distance > 4.5f)
                    {
                        continue;
                    }

                    Vector3 delta = seats[second].transform.position - seats[first].transform.position;
                    float score = Mathf.Abs(distance - 2.8f) + Mathf.Abs(delta.y) * 2f;
                    if (score < bestScore)
                    {
                        bestScore = score;
                        leftSeat = seats[first];
                        rightSeat = seats[second];
                    }
                }
            }

            if (leftSeat == null || rightSeat == null)
            {
                return false;
            }

            return true;
        }

        private int CountBlockedBadgeSightLines(
            Vector3 candidateCameraPosition,
            Seat firstSeat,
            Seat secondSeat)
        {
            int blocked = 0;
            float cameraHeight = _camera != null && _movement != null
                ? _camera.transform.position.y - _movement.transform.position.y
                : 2.35f;
            cameraHeight = Mathf.Max(1.5f, cameraHeight);
            Vector3 rayOrigin = candidateCameraPosition + Vector3.up * cameraHeight;
            Seat[] seats = { firstSeat, secondSeat };
            for (int index = 0; index < seats.Length; index++)
            {
                // 착석 후 실제 OrderBadge 중심은 좌석 기준 약 +3.43m였다. 고객 생성 전에도
                // 같은 점으로 레이캐스트해 메뉴 간판/벽/가구가 번호표를 가리는 후보를 배제한다.
                Vector3 target = seats[index].transform.position + Vector3.up * 3.43f;
                Vector3 direction = target - rayOrigin;
                if (Physics.Raycast(
                        rayOrigin,
                        direction.normalized,
                        direction.magnitude - 0.05f,
                        ~0,
                        QueryTriggerInteraction.Ignore))
                {
                    blocked++;
                }
            }
            return blocked;
        }

        private static Quaternion FaceCameraRotation(Vector3 customerPosition, Vector3 cameraPosition)
        {
            Vector3 direction = cameraPosition - customerPosition;
            direction.y = 0f;
            return direction.sqrMagnitude > 0.001f
                ? Quaternion.LookRotation(direction.normalized, Vector3.up)
                : Quaternion.identity;
        }

        private GameObject CreateControlledCustomer(
            GameObject prefab,
            string objectName,
            Vector3 position,
            Quaternion rotation,
            out Customer customer,
            out CustomerStatusUI statusUi)
        {
            GameObject instance = Instantiate(prefab, position, rotation, transform);
            instance.name = objectName;
            customer = instance.GetComponent<Customer>();
            if (customer == null)
            {
                customer = instance.AddComponent<Customer>();
            }
            if (instance.GetComponent<CustomerAnimator>() == null)
            {
                instance.AddComponent<CustomerAnimator>();
            }
            statusUi = instance.GetComponent<CustomerStatusUI>();
            if (statusUi == null)
            {
                statusUi = instance.AddComponent<CustomerStatusUI>();
            }

            ServeModeReflection.SetAutoProperty(customer, "State", CustomerState.WaitingForFood);
            ServeModeReflection.SetField(customer, "_stateTimer", float.MaxValue);
            customer.enabled = false;
            return instance;
        }

        private static void AssignNumber(Customer customer, CustomerStatusUI ui, int number)
        {
            Order order = new Order(new List<Data.MenuItemData>(), customer, number);
            ServeModeReflection.SetAutoProperty(customer, "CurrentOrder", order);
            ServeModeReflection.SetAutoProperty(customer, "State", CustomerState.WaitingForFood);
            ServeModeReflection.SetField(customer, "_stateTimer", float.MaxValue);
            ServeModeReflection.SetField(ui, "_numberAssigned", false);
        }

        private bool EnsureTrayHeld()
        {
            if (_movement.IsHoldingItem)
            {
                return true;
            }

            ServingTray[] trays = FindObjectsByType<ServingTray>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            for (int index = 0; index < trays.Length; index++)
            {
                PickupableItem pickup = trays[index].GetComponent<PickupableItem>();
                if (pickup != null && _movement.TryReceiveItem(pickup))
                {
                    // 이 검사는 트레이 획득 능력이 아니라 번호 판독만 분리한다. 1인칭 손 위치의
                    // 트레이가 두 번호표를 모두 가리지 않도록 렌더만 숨기되 hand_occupied 상태는 유지한다.
                    Renderer[] trayRenderers = pickup.GetComponentsInChildren<Renderer>(true);
                    for (int rendererIndex = 0; rendererIndex < trayRenderers.Length; rendererIndex++)
                    {
                        trayRenderers[rendererIndex].enabled = false;
                    }
                    return true;
                }
            }
            return false;
        }

        private byte[] Capture(bool enhancedObservationBadge)
        {
            if (enhancedObservationBadge)
            {
                ObservationCameraRegistry.Register(_camera);
            }
            else
            {
                ObservationCameraRegistry.Release(_camera);
            }

            // World-space Canvas는 onPreCull에서 배율을 바꾼 직후 첫 수동 Render에 이전 배치가
            // 남을 수 있다. 전환 직후 한 번 예열하고 두 번째 렌더만 사용해 모드 라벨 역전을 막는다.
            _frameCapture.CaptureJpg(_camera, JpgQuality);
            return _frameCapture.CaptureJpg(_camera, JpgQuality);
        }

        private async Task<string> SendAndReceiveAsync(string json, int timeoutSeconds)
        {
            using (CancellationTokenSource timeout = new CancellationTokenSource(
                       TimeSpan.FromSeconds(timeoutSeconds)))
            {
                byte[] payload = Encoding.UTF8.GetBytes(json);
                await _socket.SendAsync(
                    new ArraySegment<byte>(payload),
                    WebSocketMessageType.Text,
                    true,
                    timeout.Token);

                byte[] buffer = new byte[16384];
                using (MemoryStream message = new MemoryStream())
                {
                    WebSocketReceiveResult result;
                    do
                    {
                        result = await _socket.ReceiveAsync(new ArraySegment<byte>(buffer), timeout.Token);
                        if (result.MessageType == WebSocketMessageType.Close)
                        {
                            throw new WebSocketException("서버가 연결을 종료했습니다.");
                        }
                        message.Write(buffer, 0, result.Count);
                    }
                    while (!result.EndOfMessage);
                    return Encoding.UTF8.GetString(message.ToArray());
                }
            }
        }

        private static bool TryMeasureChunk(
            ChunkMessage chunk,
            int pairIndex,
            int layoutIndex,
            string badgeMode,
            int leftNumber,
            int rightNumber,
            int targetNumber,
            string expectedSide,
            string instruction,
            out SampleResult result,
            out string error)
        {
            result = null;
            error = string.Empty;
            if (chunk == null || chunk.type != "chunk" || chunk.action_dim != 5 ||
                chunk.chunk_len <= 0 || chunk.actions_flat == null ||
                chunk.actions_flat.Length != chunk.chunk_len * chunk.action_dim)
            {
                error = "type/chunk_len/action_dim/actions_flat 불일치";
                return false;
            }

            int ticks = Mathf.Min(DecisionTicks, chunk.chunk_len);
            float forward = 0f;
            float strafe = 0f;
            float yaw = 0f;
            float pitch = 0f;
            float interact = 0f;
            for (int tick = 0; tick < ticks; tick++)
            {
                int offset = tick * 5;
                forward += chunk.actions_flat[offset];
                strafe += chunk.actions_flat[offset + 1];
                yaw += chunk.actions_flat[offset + 2];
                pitch += chunk.actions_flat[offset + 3];
                interact += chunk.actions_flat[offset + 4];
            }
            forward /= ticks;
            strafe /= ticks;
            yaw /= ticks;
            pitch /= ticks;
            interact /= ticks;

            float score = yaw + strafe * 0.35f;
            bool ambiguous = Mathf.Abs(score) < DecisionThreshold;
            bool correct = !ambiguous &&
                           (expectedSide == "left" ? score < 0f : score > 0f);
            result = new SampleResult
            {
                pairIndex = pairIndex,
                layoutIndex = layoutIndex,
                badgeMode = badgeMode,
                leftNumber = leftNumber,
                rightNumber = rightNumber,
                targetNumber = targetNumber,
                expectedSide = expectedSide,
                instruction = instruction,
                meanForward = forward,
                meanStrafe = strafe,
                meanYaw = yaw,
                meanPitch = pitch,
                meanInteract = interact,
                decisionScore = score,
                ambiguous = ambiguous,
                correct = correct,
                decisionTicks = ticks,
            };
            return true;
        }

        private ProbeReport BuildReport()
        {
            ModeSummary enhanced = Summarize("enhanced_observation");
            ModeSummary normal = Summarize("normal_player_view");
            string verdict;
            if (normal.accuracy >= 0.8f && normal.pairedSeparationRate >= 0.8f)
            {
                verdict = "일반 플레이 번호표에서도 번호 구분이 확인됨";
            }
            else if (enhanced.accuracy >= 0.8f && enhanced.pairedSeparationRate >= 0.8f)
            {
                verdict = "확대된 AI 관측 번호표에서만 구분됨 — 일반 화면 번호 인식은 확인되지 않음";
            }
            else
            {
                verdict = "힌트 없는 번호 구분이 확인되지 않음";
            }

            return new ProbeReport
            {
                generatedAtUtc = DateTime.UtcNow.ToString("o"),
                scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().path,
                checkpoint = _checkpointLabel,
                serverUrl = _serverUrl,
                method = "같은 JPEG에 왼쪽/오른쪽 번호 지시문을 각각 입력하고, 첫 16틱 yaw+0.35*strafe의 방향과 지시문 변경에 따른 좌우 분리를 측정. 번호 위치를 좌우 교환함.",
                verdict = verdict,
                summaries = new[] { enhanced, normal },
                samples = _samples.ToArray(),
            };
        }

        private ModeSummary Summarize(string badgeMode)
        {
            ModeSummary summary = new ModeSummary { badgeMode = badgeMode };
            float leftScoreSum = 0f;
            float rightScoreSum = 0f;
            int leftCount = 0;
            int rightCount = 0;

            for (int index = 0; index < _samples.Count; index++)
            {
                SampleResult sample = _samples[index];
                if (sample.badgeMode != badgeMode)
                {
                    continue;
                }
                summary.total++;
                if (sample.correct)
                {
                    summary.correct++;
                }
                if (sample.ambiguous)
                {
                    summary.ambiguous++;
                }
                if (sample.expectedSide == "left")
                {
                    leftScoreSum += sample.decisionScore;
                    leftCount++;
                }
                else
                {
                    rightScoreSum += sample.decisionScore;
                    rightCount++;
                }
            }

            for (int pairIndex = 0; pairIndex < NumberPairs.GetLength(0); pairIndex++)
            {
                for (int layoutIndex = 0; layoutIndex < 2; layoutIndex++)
                {
                    SampleResult left = FindSample(badgeMode, pairIndex, layoutIndex, "left");
                    SampleResult right = FindSample(badgeMode, pairIndex, layoutIndex, "right");
                    if (left == null || right == null)
                    {
                        continue;
                    }
                    summary.pairedTotal++;
                    if (right.decisionScore - left.decisionScore >= PairSeparationThreshold)
                    {
                        summary.pairedSeparated++;
                    }
                }
            }

            summary.accuracy = summary.total > 0 ? (float)summary.correct / summary.total : 0f;
            summary.pairedSeparationRate = summary.pairedTotal > 0
                ? (float)summary.pairedSeparated / summary.pairedTotal
                : 0f;
            summary.meanLeftTargetScore = leftCount > 0 ? leftScoreSum / leftCount : 0f;
            summary.meanRightTargetScore = rightCount > 0 ? rightScoreSum / rightCount : 0f;
            return summary;
        }

        private SampleResult FindSample(string badgeMode, int pairIndex, int layoutIndex, string expectedSide)
        {
            for (int index = 0; index < _samples.Count; index++)
            {
                SampleResult sample = _samples[index];
                if (sample.badgeMode == badgeMode && sample.pairIndex == pairIndex &&
                    sample.layoutIndex == layoutIndex && sample.expectedSide == expectedSide)
                {
                    return sample;
                }
            }
            return null;
        }

        private IEnumerator CloseSocketAsync()
        {
            if (_socket == null || _socket.State != WebSocketState.Open)
            {
                yield break;
            }
            Task closeTask = _socket.CloseAsync(
                WebSocketCloseStatus.NormalClosure,
                "probe complete",
                CancellationToken.None);
            float deadline = Time.realtimeSinceStartup + 3f;
            while (!closeTask.IsCompleted && Time.realtimeSinceStartup < deadline)
            {
                yield return null;
            }
        }

        private void OnDestroy()
        {
            ObservationCameraRegistry.Release(_camera);
            if (_frameCapture != null)
            {
                _frameCapture.Dispose();
                _frameCapture = null;
            }
            if (_socket != null)
            {
                _socket.Dispose();
                _socket = null;
            }
            if (_leftInstance != null)
            {
                Destroy(_leftInstance);
            }
            if (_rightInstance != null)
            {
                Destroy(_rightInstance);
            }
        }
    }
}
