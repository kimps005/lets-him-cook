using UnityEngine;

/// <summary>
/// 도로 위 차량/오토바이를 자신의 전방 방향으로 계속 주행시키는 컴포넌트.
/// 도로 끝(X 범위)을 벗어나면 반대편 끝으로 되돌아가 무한 루프로 순환한다.
/// 플레이어와 충돌(트리거)하면 진행 방향 + 위쪽으로 날려보낸다.
/// </summary>
public class VehiclePatrol : MonoBehaviour
{
    [Header("주행 설정")]
    [SerializeField] private float _speed = 8f;          // 주행 속도 (m/s)
    [SerializeField] private float _minX = -60f;         // 도로 왼쪽 끝
    [SerializeField] private float _maxX = 82f;          // 도로 오른쪽 끝

    [Header("충돌 넉백 설정")]
    [SerializeField] private float _knockbackForce = 35f; // 수평 넉백 세기 (병맛 과장 연출)
    [SerializeField] private float _knockbackUpForce = 20f; // 수직(위) 넉백 세기 (경계벽 12m를 넘지 않는 선)

    private Vector3 _dir; // 주행 방향 (Awake에서 캐싱)

    private void Awake()
    {
        // 모델의 시각적 앞면이 transform.forward와 반대이므로 -forward로 주행
        _dir = -transform.forward;

        // 자식으로 놓인 탑승자(SimplePeople 캐릭터)에게 착석 포즈를 런타임 부착한다
        // (프리팹 원본 무수정 규약 — CustomerSpawner의 런타임 AddComponent 패턴과 동일)
        foreach (Transform child in transform)
        {
            if (child.Find("Hips_jnt") != null)
            {
                child.gameObject.AddComponent<Scripts.VehicleRiderPose>();
            }
        }
    }

    private void Update()
    {
        transform.position += _dir * (_speed * Time.deltaTime);

        // 도로 끝에 도달하면 반대쪽 끝으로 순간이동하여 루프
        if (_dir.x > 0f && transform.position.x > _maxX)
        {
            transform.position = new Vector3(_minX, transform.position.y, transform.position.z);
        }
        else if (_dir.x < 0f && transform.position.x < _minX)
        {
            transform.position = new Vector3(_maxX, transform.position.y, transform.position.z);
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        // 플레이어만 넉백 대상
        if (!other.CompareTag("Player")) return;

        Vector3 knock = _dir * _knockbackForce + Vector3.up * _knockbackUpForce;
        Rigidbody rb = other.attachedRigidbody;

        if (rb != null && !rb.isKinematic)
        {
            // 물리 기반 플레이어: 임펄스로 즉시 날림
            rb.AddForce(knock, ForceMode.Impulse);
        }
        else
        {
            // CharacterController 기반 플레이어 대비:
            // 플레이어 이동 스크립트에서 ApplyKnockback(Vector3)를 구현하면 자동 연동된다.
            other.SendMessage("ApplyKnockback", knock, SendMessageOptions.DontRequireReceiver);
        }
    }
}
