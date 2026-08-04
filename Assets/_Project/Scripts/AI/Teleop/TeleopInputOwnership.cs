using System;
using System.Collections.Generic;
using Scripts;
using Scripts.Camera;
using Scripts.ServeMode;
using UnityEngine;

namespace AI.Teleop
{
    /// <summary>상태 유지 Update를 끄지 않고 private KeyCode 필드만 차단할 추가 대상.</summary>
    [Serializable]
    public struct TeleopPrivateKeyBinding
    {
        public MonoBehaviour target;
        public string fieldName;
    }

    /// <summary>
    /// 녹화 중 키보드·마우스 입력 소유권을 TeleopWorkerRig 하나로 제한한다.
    /// 모든 원래 상태를 스냅샷하며 Restore는 여러 번 호출해도 같은 결과를 낸다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class TeleopInputOwnership : MonoBehaviour
    {
        [Header("차단할 플레이어 입력")]
        [SerializeField] private Player_Movement _playerMovement;
        [SerializeField] private Player_ItemPickup _playerItemPickup;
        [SerializeField] private CameraRig _playerCameraRig;
        [SerializeField] private CharacterController _playerCharacterController;

        [Header("TeleopWorkerRig")]
        [SerializeField] private AI_Movement _teleopMovement;

        [Header("ServeMode의 추가 입력 경로")]
        [SerializeField] private MonoBehaviour[] _additionalInputBehavioursToDisable = Array.Empty<MonoBehaviour>();
        [SerializeField] private TeleopPrivateKeyBinding[] _additionalPrivateKeyBindings =
            Array.Empty<TeleopPrivateKeyBinding>();

        private readonly List<BehaviourState> _behaviourStates = new List<BehaviourState>();
        private readonly List<PrivateKeyState> _privateKeyStates = new List<PrivateKeyState>();
        private bool _teleopDebugSuppressedBefore;
        private bool _playerCharacterControllerEnabledBefore;

        /// <summary>현재 텔레옵이 입력 소유권을 보유하는지 여부.</summary>
        public bool IsOwned { get; private set; }

        /// <summary>런타임에 보호 대상과 TeleopWorkerRig를 명시적으로 연결한다.</summary>
        public void Initialize(
            Player_Movement playerMovement,
            Player_ItemPickup playerItemPickup,
            CameraRig playerCameraRig,
            AI_Movement teleopMovement,
            MonoBehaviour[] additionalInputBehaviours = null,
            TeleopPrivateKeyBinding[] additionalPrivateKeyBindings = null)
        {
            _playerMovement = playerMovement;
            _playerItemPickup = playerItemPickup;
            _playerCameraRig = playerCameraRig;
            _playerCharacterController = playerMovement != null
                ? playerMovement.GetComponent<CharacterController>()
                : null;
            _teleopMovement = teleopMovement;
            _additionalInputBehavioursToDisable =
                additionalInputBehaviours ?? Array.Empty<MonoBehaviour>();
            _additionalPrivateKeyBindings =
                additionalPrivateKeyBindings ?? Array.Empty<TeleopPrivateKeyBinding>();
        }

        /// <summary>
        /// 원래 입력 상태를 저장한 뒤 플레이어 입력을 차단하고 트레이 계열의 키만 None으로 바꾼다.
        /// 이미 소유 중이면 아무것도 다시 스냅샷하지 않는다.
        /// </summary>
        public bool TryAcquire(out string error)
        {
            if (IsOwned)
            {
                error = null;
                return true;
            }

            if (_playerMovement == null || _playerItemPickup == null ||
                _playerCameraRig == null || _playerCharacterController == null ||
                _teleopMovement == null)
            {
                error = "플레이어 입력/충돌체 또는 TeleopWorkerRig AI_Movement 참조가 없습니다.";
                return false;
            }

            try
            {
                BuildSnapshots();
            }
            catch (Exception exception)
            {
                ClearSnapshots();
                error = "입력 상태 스냅샷 실패: " + exception.Message;
                return false;
            }

            IsOwned = true;
            try
            {
                EnforceBehaviourSuppression();

                for (int index = 0; index < _privateKeyStates.Count; index++)
                {
                    PrivateKeyState state = _privateKeyStates[index];
                    if (state.target != null)
                    {
                        ServeModeReflection.SetField(state.target, state.fieldName, KeyCode.None);
                    }
                }

                _teleopMovement.DebugControlSuppressed = true;
                error = null;
                return true;
            }
            catch (Exception exception)
            {
                Restore();
                error = "입력 소유권 전환 실패: " + exception.Message;
                return false;
            }
        }

        private void LateUpdate()
        {
            if (IsOwned)
            {
                // 외부 UI나 상태 전환 코드가 enabled를 다시 켜더라도 소유권 불변조건을 매 프레임 복구한다.
                // 캐시된 Behaviour만 순회하므로 GetComponent/Find/리플렉션 비용은 발생하지 않는다.
                EnforceBehaviourSuppression();
            }
        }

        private void EnforceBehaviourSuppression()
        {
            for (int index = 0; index < _behaviourStates.Count; index++)
            {
                Behaviour behaviour = _behaviourStates[index].behaviour;
                if (behaviour != null && behaviour.enabled)
                {
                    behaviour.enabled = false;
                }
            }

            // 녹화 시작점에서 Player와 TeleopWorkerRig가 같은 위치를 사용하므로
            // 비활성 Player 캡슐이 Worker 이동을 막지 않게 충돌체도 함께 억제한다.
            if (_playerCharacterController != null &&
                _playerCharacterController.enabled)
            {
                _playerCharacterController.enabled = false;
            }

            if (_teleopMovement != null)
            {
                _teleopMovement.DebugControlSuppressed = true;
            }
        }

        /// <summary>스냅샷한 모든 enabled, KeyCode, AI 디버그 입력 상태를 멱등 복원한다.</summary>
        public void Restore()
        {
            if (!IsOwned)
            {
                return;
            }

            // 복원 중 enabled 변경이 이 컴포넌트의 OnDisable을 재호출해도 재진입하지 않게 먼저 해제한다.
            IsOwned = false;

            for (int index = _privateKeyStates.Count - 1; index >= 0; index--)
            {
                PrivateKeyState state = _privateKeyStates[index];
                if (state.target != null)
                {
                    try
                    {
                        ServeModeReflection.SetField(state.target, state.fieldName, state.key);
                    }
                    catch (Exception exception)
                    {
                        // 한 대상의 복원 실패가 나머지 입력 상태 복원을 막지 않게 예외를 격리한다.
                        Debug.LogError(
                            $"[TeleopInputOwnership] {state.target.name}.{state.fieldName} 복원 실패: {exception.Message}",
                            state.target);
                    }
                }
            }

            if (_playerCharacterController != null)
            {
                _playerCharacterController.enabled =
                    _playerCharacterControllerEnabledBefore;
            }

            for (int index = _behaviourStates.Count - 1; index >= 0; index--)
            {
                BehaviourState state = _behaviourStates[index];
                if (state.behaviour != null)
                {
                    state.behaviour.enabled = state.enabled;
                }
            }

            if (_teleopMovement != null)
            {
                _teleopMovement.DebugControlSuppressed = _teleopDebugSuppressedBefore;
            }

            ClearSnapshots();
        }

        private void OnDisable()
        {
            Restore();
        }

        private void OnDestroy()
        {
            Restore();
        }

        private void BuildSnapshots()
        {
            ClearSnapshots();
            _playerCharacterControllerEnabledBefore =
                _playerCharacterController != null &&
                _playerCharacterController.enabled;
            AddBehaviourSnapshot(_playerMovement);
            AddBehaviourSnapshot(_playerItemPickup);
            AddBehaviourSnapshot(_playerCameraRig);

            for (int index = 0; index < _additionalInputBehavioursToDisable.Length; index++)
            {
                AddBehaviourSnapshot(_additionalInputBehavioursToDisable[index]);
            }

            ServingTray[] trays = FindObjectsByType<ServingTray>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            for (int index = 0; index < trays.Length; index++)
            {
                AddPrivateKeySnapshot(trays[index], "_interactKey");
            }

            TrayStation[] stations = FindObjectsByType<TrayStation>(
                FindObjectsInactive.Include,
                FindObjectsSortMode.None);
            for (int index = 0; index < stations.Length; index++)
            {
                AddPrivateKeySnapshot(stations[index], "_interactKey");
            }

            for (int index = 0; index < _additionalPrivateKeyBindings.Length; index++)
            {
                TeleopPrivateKeyBinding binding = _additionalPrivateKeyBindings[index];
                if (binding.target != null && !string.IsNullOrWhiteSpace(binding.fieldName))
                {
                    AddPrivateKeySnapshot(binding.target, binding.fieldName);
                }
            }

            _teleopDebugSuppressedBefore = _teleopMovement.DebugControlSuppressed;
        }

        private void AddBehaviourSnapshot(Behaviour behaviour)
        {
            if (behaviour == null)
            {
                return;
            }

            for (int index = 0; index < _behaviourStates.Count; index++)
            {
                if (_behaviourStates[index].behaviour == behaviour)
                {
                    return;
                }
            }

            _behaviourStates.Add(new BehaviourState
            {
                behaviour = behaviour,
                enabled = behaviour.enabled
            });
        }

        private void AddPrivateKeySnapshot(MonoBehaviour target, string fieldName)
        {
            if (target == null)
            {
                return;
            }

            for (int index = 0; index < _privateKeyStates.Count; index++)
            {
                PrivateKeyState existing = _privateKeyStates[index];
                if (existing.target == target && existing.fieldName == fieldName)
                {
                    return;
                }
            }

            _privateKeyStates.Add(new PrivateKeyState
            {
                target = target,
                fieldName = fieldName,
                key = ServeModeReflection.GetField<KeyCode>(target, fieldName)
            });
        }

        private void ClearSnapshots()
        {
            _behaviourStates.Clear();
            _privateKeyStates.Clear();
        }

        private struct BehaviourState
        {
            public Behaviour behaviour;
            public bool enabled;
        }

        private struct PrivateKeyState
        {
            public MonoBehaviour target;
            public string fieldName;
            public KeyCode key;
        }
    }
}
